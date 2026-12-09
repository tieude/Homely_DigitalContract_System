"""Contracts & Digital Signature CA integration router (Thirdparty_crs on port 5050).

Nhóm 1 — Quản lý hợp đồng tổng thể (Admin & User):
  GET    /api/contracts/summary                  -> 4 KPI + danh sách phân trang
  GET    /api/contracts                          -> Danh sách hợp đồng (lọc status, room_id, search)
  GET    /api/contracts/{contract_id}            -> Chi tiết hợp đồng + lịch sử ký + yêu cầu chỉnh sửa
  POST   /api/contracts                          -> Tạo hợp đồng mới (Draft)
  PUT    /api/contracts/{contract_id}            -> Sửa hợp đồng nháp
  DELETE /api/contracts/{contract_id}            -> Xóa hợp đồng nháp
  POST   /api/contracts/{contract_id}/send-to-resident -> Gửi hợp đồng cho cư dân ký
  POST   /api/contracts/{contract_id}/request-otp      -> Gửi OTP ký số qua CA (5050)
  POST   /api/contracts/{contract_id}/admin-sign       -> Admin ký số qua CA (5050)
  POST   /api/contracts/{contract_id}/revoke           -> Thu hồi về Draft
  POST   /api/contracts/{contract_id}/user-sign        -> Cư dân ký số qua CA (5050)
  POST   /api/contracts/{contract_id}/user-reject      -> Cư dân từ chối ký
  POST   /api/contracts/{contract_id}/renew            -> Gia hạn hợp đồng
  POST   /api/contracts/{contract_id}/liquidate        -> Thanh lý / Hủy hợp đồng (đồng bộ phòng)
  GET    /api/contracts/{contract_id}/export-json      -> Xuất chứng từ JSON
  GET    /api/contracts/{contract_id}/export-pdf       -> Xuất/tải file PDF hợp đồng

Nhóm 2 — Xác thực chứng từ & Proxy CA (5050):
  POST   /api/contracts/{contract_id}/verify-1click    -> Xác thực 1-click với CA (5050)
  POST   /api/contracts/verify-offline                 -> Giám định file/JSON envelope với CA (5050)
  POST   /api/contracts/verify-lookup                  -> Tra cứu/xác thực theo mã HĐ, hash hoặc chữ ký
  GET    /api/ca/cert-status/{cccd}                    -> Kiểm tra trạng thái chứng thư CA
  POST   /api/ca/send-reg-otp                          -> Gửi OTP đăng ký chứng thư CA
  POST   /api/ca/register-cert                         -> Đăng ký chứng thư CA mới
"""
from datetime import date, datetime, timedelta, timezone
from email.message import EmailMessage
import hashlib
from io import BytesIO
import json
import math
import secrets
import smtplib
from typing import Any

from fastapi import APIRouter, Body, Depends, HTTPException, Query
from fastapi.responses import StreamingResponse
import httpx
from pydantic import BaseModel, Field
import pyodbc
from reportlab.lib import colors
from reportlab.lib.pagesizes import A4
from reportlab.lib.styles import ParagraphStyle, getSampleStyleSheet
from reportlab.platypus import HRFlowable, Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle

from core.config import settings
from core.database import execute, get_db, query_all, query_one
from core.security import get_current_user, hash_token, require_admin

router = APIRouter(prefix="/api", tags=["Contracts"])


# ============================================================================
# Schemas
# ============================================================================
class CreateContractRequest(BaseModel):
    title: str = Field(min_length=3, max_length=255)
    room_id: int
    resident_id: int
    start_date: str
    end_date: str
    lease_months: int = Field(default=6, ge=6, le=24)
    monthly_price: float = Field(ge=0)
    deposit_amount: float = Field(ge=0)
    payment_cycle_months: int = Field(default=1, ge=1)
    terms_content: str = Field(min_length=5)
    contract_type: str = Field(default="LEASE", max_length=20)
    request_id: int | None = None


class UpdateContractRequest(BaseModel):
    title: str | None = None
    room_id: int | None = None
    resident_id: int | None = None
    start_date: str | None = None
    end_date: str | None = None
    monthly_price: float | None = None
    deposit_amount: float | None = None
    payment_cycle_months: int | None = None
    terms_content: str | None = None


class SignContractRequest(BaseModel):
    otp: str = Field(min_length=4, max_length=12)
    cccd: str | None = None
    pin: str = Field(default="123456", max_length=20)


class RejectSignRequest(BaseModel):
    reason: str = Field(min_length=3, max_length=1000)


class RenewContractRequest(BaseModel):
    new_end_date: str
    new_monthly_price: float | None = Field(default=None, ge=0)
    notes: str | None = Field(default=None, max_length=500)


class EarlyTerminationConfirmRequest(BaseModel):
    otp_code: str = Field(min_length=6, max_length=6)
    reason: str | None = Field(default=None, max_length=500)


class VerifyLookupRequest(BaseModel):
    contract_code: str | None = None
    contract_hash: str | None = None
    signature: str | None = None
    cert_serial: str | None = None


class RegisterCertProxyRequest(BaseModel):
    cccd: str
    full_name: str
    email: str
    phone: str | None = None
    role: str = "Resident"
    otp: str
    pin: str = "123456"


class ContractRequestCreate(BaseModel):
    contract_id: int | None = None
    room_id: int | None = None
    request_type: str = "TaoHopDong"
    expected_start_date: str | None = None
    lease_months: int | None = None
    request_notes: str = Field(min_length=3, max_length=2000)


class ContractRequestReply(BaseModel):
    message: str = Field(min_length=1, max_length=2000)


class ContractRequestDecision(BaseModel):
    admin_response: str | None = Field(default=None, max_length=2000)
    updated_terms_content: str | None = None


class ResolveContractRequest(BaseModel):
    status: str
    admin_response: str


# ============================================================================
# Helpers
# ============================================================================
def _log_audit(conn: pyodbc.Connection, user_id: int | None, action: str, contract_id: int | None, details: dict | None = None) -> None:
    det_json = json.dumps(details, ensure_ascii=False) if details else None
    execute(
        conn,
        "INSERT INTO dbo.AuditLogs (user_id, action, entity_type, entity_id, details) VALUES (?, ?, N'CONTRACT', ?, ?)",
        (user_id, action, contract_id, det_json),
        commit=True,
    )


def _log_signature(
    conn: pyodbc.Connection,
    contract_id: int,
    user_id: int | None,
    signer_role: str,
    signer_name: str | None,
    signer_email: str | None,
    cert_serial: str | None,
    ca_issuer: str | None,
    action: str,
    contract_hash: str | None,
    is_valid: bool | None = None,
    details: str | None = None,
) -> None:
    execute(
        conn,
        """
        INSERT INTO dbo.ContractSignatureLogs (
            contract_id, user_id, signer_role, signer_name, signer_email,
            cert_serial, ca_issuer, action, contract_hash, is_valid, details
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
        """,
        (contract_id, user_id, signer_role, signer_name, signer_email, cert_serial, ca_issuer, action, contract_hash, is_valid, details),
        commit=True,
    )


def _canonical_contract_dict(raw: dict) -> dict:
    return {
        "contract_code": str(raw.get("contract_code") or "").strip(),
        "room_code": str(raw.get("room_code") or "").strip(),
        "monthly_price": int(round(float(raw.get("monthly_price") or 0))),
        "deposit_amount": int(round(float(raw.get("deposit_amount") or 0))),
        "admin_cccd": str(raw.get("admin_cccd") or "").strip(),
        "resident_cccd": str(raw.get("resident_cccd") or "").strip(),
        "start_date": str(raw.get("start_date") or "")[:10],
        "end_date": str(raw.get("end_date") or "")[:10],
        "title": str(raw.get("title") or "").strip(),
        "terms_content": str(raw.get("terms_content") or "").strip(),
        "lease_months": int(raw.get("lease_months") or 0),
    }


def _canonical_dict(c: dict) -> dict:
    return _canonical_contract_dict(c)


def _compute_hash(canonical: dict) -> str:
    raw = json.dumps(canonical, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    return hashlib.sha256(raw.encode("utf-8")).hexdigest().lower()


def _parse_date(raw: str, label: str) -> date:
    try:
        return datetime.strptime(raw.strip()[:10], "%Y-%m-%d").date()
    except ValueError:
        raise HTTPException(status_code=400, detail=f"{label} không hợp lệ (định dạng YYYY-MM-DD).")


def expire_overdue_contracts(conn: pyodbc.Connection) -> int:
    """Chuyển các hợp đồng đã hết hạn sang Expired và trả lại chỗ trống cho phòng."""
    cur = conn.cursor()
    cur.execute(
        """
        SELECT contract_id, room_id, resident_id, registration_id
        FROM dbo.Contracts
        WHERE status IN (N'HieuLuc', N'Completed', N'Active', N'Expiring_Soon')
          AND end_date < CAST(GETDATE() AS DATE)
        """
    )
    overdue_rows = cur.fetchall()
    if not overdue_rows:
        return 0

    affected_rooms: set[int] = set()
    for cid, rid, res_id, reg_id in overdue_rows:
        cur.execute(
            "UPDATE dbo.Contracts SET status = N'HetHan', updated_at = SYSDATETIMEOFFSET() WHERE contract_id = ?",
            (cid,),
        )
        if reg_id:
            cur.execute(
                """
                UPDATE dbo.RoomRegistrations
                SET status = N'ENDED', move_out_date = CAST(GETDATE() AS DATE), updated_at = SYSDATETIMEOFFSET()
                WHERE registration_id = ? AND status IN (N'PENDING', N'ACTIVE')
                """,
                (reg_id,),
            )
        else:
            cur.execute(
                """
                UPDATE dbo.RoomRegistrations
                SET status = N'ENDED', move_out_date = CAST(GETDATE() AS DATE), updated_at = SYSDATETIMEOFFSET()
                WHERE room_id = ? AND user_id = ? AND status IN (N'PENDING', N'ACTIVE')
                """,
                (rid, res_id),
            )
        affected_rooms.add(int(rid))

    for rid in affected_rooms:
        cur.execute(
            """
            SELECT COUNT(*) FROM dbo.Contracts
            WHERE room_id = ? AND status IN (N'HieuLuc', N'Completed', N'Active', N'Expiring_Soon')
            """,
            (rid,),
        )
        active_cnt = int(cur.fetchone()[0] or 0)
        cur.execute(
            """
            UPDATE dbo.Rooms
            SET current_occupants = ?,
                status = CASE
                    WHEN status = N'MAINTENANCE' THEN N'MAINTENANCE'
                    WHEN ? >= max_occupants THEN N'REGISTERED'
                    ELSE N'AVAILABLE'
                END,
                updated_at = SYSDATETIMEOFFSET()
            WHERE room_id = ?
            """,
            (active_cnt, active_cnt, rid),
        )
    conn.commit()
    return len(overdue_rows)


def _check_resident_has_other_contract(
    conn: pyodbc.Connection, resident_id: int, exclude_contract_id: int | None = None
) -> None:
    """Chặn mỗi cư dân chỉ được thuê 1 phòng (trả về HTTP 409 nếu đã có hợp đồng chờ hoặc đang hiệu lực)."""
    sql = """
        SELECT TOP (1) contract_id, contract_code, status
        FROM dbo.Contracts
        WHERE resident_id = ?
          AND status IN (N'Draft', N'Pending_User_Sign', N'ChoUserKy', N'HieuLuc')
    """
    params: list = [resident_id]
    if exclude_contract_id is not None:
        sql += " AND contract_id <> ?"
        params.append(exclude_contract_id)
    existing = query_one(conn, sql, tuple(params))
    if existing:
        raise HTTPException(
            status_code=409,
            detail=f"Cư dân đã có hợp đồng {existing['contract_code']} ({existing['status']}). Mỗi cư dân chỉ được thuê 1 phòng.",
        )


def _activate_contract_and_generate_invoice(
    conn: pyodbc.Connection, detail: dict, actor_user_id: int
) -> str:
    """Kích hoạt hợp đồng, cập nhật chỗ ở của phòng và tự động sinh hóa đơn trọn gói trong 1 transaction."""
    cur = conn.cursor()
    contract_id = int(detail["contract_id"])
    room_id = int(detail["room_id"])
    resident_id = int(detail["resident_id"])
    contract_code = str(detail["contract_code"])
    room_code = str(detail.get("room_code") or "")

    start_d = detail["start_date"] if isinstance(detail["start_date"], date) else _parse_date(str(detail["start_date"]), "Ngày bắt đầu")
    end_d = detail["end_date"] if isinstance(detail["end_date"], date) else _parse_date(str(detail["end_date"]), "Ngày kết thúc")
    lease_months = int(detail.get("lease_months") or 0) or max(1, (end_d.year - start_d.year) * 12 + (end_d.month - start_d.month))
    monthly_price = float(detail.get("monthly_price") or 0)
    total_amount = round(lease_months * monthly_price, 2)

    # 1. Đảm bảo RoomRegistrations ACTIVE
    cur.execute(
        "SELECT TOP (1) registration_id FROM dbo.RoomRegistrations WHERE room_id = ? AND user_id = ? AND status IN (N'PENDING', N'ACTIVE') ORDER BY registration_id DESC",
        (room_id, resident_id),
    )
    reg_row = cur.fetchone()
    if reg_row:
        reg_id = int(reg_row[0])
        cur.execute(
            "UPDATE dbo.RoomRegistrations SET status = N'ACTIVE', lease_months = ?, updated_at = SYSDATETIMEOFFSET() WHERE registration_id = ?",
            (lease_months, reg_id),
        )
    else:
        cur.execute(
            "SELECT full_name, phone, cccd_masked FROM dbo.Users WHERE user_id = ?",
            (resident_id,),
        )
        u_row = cur.fetchone()
        cur.execute(
            """
            INSERT INTO dbo.RoomRegistrations (room_id, user_id, full_name, phone, cccd_masked, move_in_date, lease_months, status)
            OUTPUT INSERTED.registration_id
            VALUES (?, ?, ?, ?, ?, ?, ?, N'ACTIVE')
            """,
            (room_id, resident_id, u_row[0] if u_row else "Cư dân", u_row[1] if u_row else None, u_row[2] if u_row else None, start_d, lease_months),
        )
        reg_id = int(cur.fetchone()[0])

    cur.execute("UPDATE dbo.Contracts SET registration_id = ? WHERE contract_id = ?", (reg_id, contract_id))

    # 2. Tăng SoNguoiHienTai & cập nhật trạng thái phòng
    cur.execute(
        """
        UPDATE dbo.Rooms
        SET current_occupants = current_occupants + 1,
            status = CASE WHEN current_occupants + 1 >= max_occupants THEN N'REGISTERED' ELSE N'AVAILABLE' END,
            updated_at = SYSDATETIMEOFFSET()
        WHERE room_id = ?
        """,
        (room_id,),
    )

    # 3. Đảm bảo BillingCycle tồn tại cho tháng bắt đầu hợp đồng
    billing_month = start_d.replace(day=1)
    cur.execute("SELECT billing_cycle_id FROM dbo.BillingCycles WHERE billing_month = ?", (billing_month,))
    bc_row = cur.fetchone()
    if bc_row:
        cycle_id = int(bc_row[0])
    else:
        due_d = billing_month + timedelta(days=14)
        cur.execute(
            "INSERT INTO dbo.BillingCycles (billing_month, due_date, status) OUTPUT INSERTED.billing_cycle_id VALUES (?, ?, N'OPEN')",
            (billing_month, due_d),
        )
        cycle_id = int(cur.fetchone()[0])

    # 4. Tự động sinh hóa đơn tiền phòng trọn gói (UNPAID), mã HDYYYYMMDDXXXX liền mạch không dấu gạch
    from routers.services import generate_alnum_invoice_code
    inv_code = generate_alnum_invoice_code(conn)

    inv_due = date.today() + timedelta(days=7)
    inv_note = f"Tiền thuê phòng {room_code} ({lease_months} tháng) theo hợp đồng {contract_code}"
    cur.execute(
        """
        INSERT INTO dbo.Invoices (
            invoice_code, room_id, registration_id, user_id, billing_cycle_id,
            invoice_type, status, total_amount, paid_amount, is_demo, due_date, note, created_by
        )
        OUTPUT INSERTED.invoice_id
        VALUES (?, ?, ?, ?, ?, N'MONTHLY', N'UNPAID', ?, 0, 0, ?, ?, ?)
        """,
        (inv_code, room_id, reg_id, resident_id, cycle_id, total_amount, inv_due, inv_note, actor_user_id),
    )
    inv_id = int(cur.fetchone()[0])
    cur.execute(
        """
        INSERT INTO dbo.InvoiceItems (invoice_id, fee_type, description, quantity, quantity_label, unit_price, unit)
        VALUES (?, N'RENT', ?, ?, ?, ?, N'tháng')
        """,
        (inv_id, f"Tiền thuê phòng {room_code} ({lease_months} tháng)", float(lease_months), f"{lease_months} tháng", monthly_price),
    )
    return inv_code


def _enrich_contract_row(row: dict) -> dict:
    """Bổ sung các alias trường để tương thích cả DTO cũ và schema mới."""
    row["user_id"] = row.get("resident_id")
    row["contract_hash"] = row.get("contract_hash_sha256")
    row["admin_signature"] = row.get("admin_signature_base64")
    row["admin_signer_name"] = row.get("admin_signer_name") or row.get("admin_name")
    row["user_signature"] = row.get("resident_signature_base64")
    row["user_cert_serial"] = row.get("resident_cert_serial")
    row["user_signer_name"] = row.get("resident_signer_name") or row.get("resident_name")
    row["user_signed_at"] = row.get("resident_signed_at")
    row["file_path"] = row.get("file_path") or row.get("pdf_url")
    return row


_CONTRACT_SELECT = """
    SELECT c.contract_id, c.contract_code, c.title, c.contract_type, c.room_id, r.room_code,
           r.building_block, r.floor_no, r.area_m2,
           c.admin_id, u_ad.full_name AS admin_name, u_ad.email AS admin_email,
           COALESCE(p_ad.cccd, u_ad.cccd) AS admin_cccd, u_ad.cccd_masked AS admin_cccd_masked, u_ad.phone AS admin_phone,
           c.resident_id, u_res.full_name AS resident_name, u_res.email AS resident_email,
           COALESCE(p_res.cccd, u_res.cccd) AS resident_cccd, u_res.cccd_masked AS resident_cccd_masked, u_res.phone AS resident_phone,
           c.start_date, c.end_date, c.lease_months, c.monthly_price, c.deposit_amount, c.payment_cycle_months,
           c.terms_content, c.status, c.contract_hash_sha256,
           c.admin_signature_base64, c.admin_certificate_pem, c.admin_cert_serial, c.admin_signer_name, c.admin_signed_at,
           c.resident_signature_base64, c.resident_certificate_pem, c.resident_cert_serial, c.resident_signer_name, c.resident_signed_at,
           c.ca_issuer, c.is_verified, c.verified_at, c.file_path, c.pdf_url,
           c.liquidation_reason, c.liquidated_at, c.created_at, c.updated_at
    FROM dbo.Contracts c
    JOIN dbo.Rooms r ON r.room_id = c.room_id
    JOIN dbo.Users u_ad ON u_ad.user_id = c.admin_id
    LEFT JOIN dbo.UserProfiles p_ad ON p_ad.user_id = u_ad.user_id
    JOIN dbo.Users u_res ON u_res.user_id = c.resident_id
    LEFT JOIN dbo.UserProfiles p_res ON p_res.user_id = u_res.user_id
"""


def _build_contract_where(
    current_user: dict,
    status_filter: str | None,
    room_id: int | None,
    search: str | None,
) -> tuple[list[str], list]:
    where = ["1=1"]
    params: list = []
    if str(current_user["role"]).upper() != "ADMIN":
        where.append("c.resident_id = ?")
        params.append(int(current_user["user_id"]))
    if status_filter and status_filter.strip() and status_filter.upper() != "ALL":
        where.append("c.status = ?")
        params.append(status_filter.strip())
    if room_id is not None:
        where.append("c.room_id = ?")
        params.append(room_id)
    if search and search.strip():
        s = f"%{search.strip()}%"
        where.append("(c.contract_code LIKE ? OR c.title LIKE ? OR r.room_code LIKE ? OR u_res.full_name LIKE ?)")
        params.extend([s, s, s, s])
    return where, params


def _build_signers_summary(detail: dict, ca_result: dict | None = None) -> list[dict[str, Any]]:
    admin_ca = (ca_result or {}).get("admin_verification") or {}
    res_ca = (ca_result or {}).get("resident_verification") or {}
    issuer = detail.get("ca_issuer") or "Homely Root CA"
    return [
        {
            "party": "ADMIN",
            "role_label": "Bên A (Ban Quản Lý)",
            "full_name": admin_ca.get("signer_name") or detail.get("admin_signer_name") or detail.get("admin_name"),
            "email": detail.get("admin_email"),
            "cccd_masked": detail.get("admin_cccd_masked"),
            "cert_serial": admin_ca.get("serial_number") or detail.get("admin_cert_serial"),
            "ca_issuer": issuer,
            "signed_at": detail.get("admin_signed_at"),
            "is_signed": bool(detail.get("admin_signature_base64")),
            "ca_valid": admin_ca.get("valid"),
            "revocation_status": admin_ca.get("revocation_status"),
            "message": admin_ca.get("message") or ("Đã ký số" if detail.get("admin_signature_base64") else "Chưa ký"),
        },
        {
            "party": "USER",
            "role_label": "Bên B (Cư dân)",
            "full_name": res_ca.get("signer_name") or detail.get("resident_signer_name") or detail.get("resident_name"),
            "email": detail.get("resident_email"),
            "cccd_masked": detail.get("resident_cccd_masked"),
            "cert_serial": res_ca.get("serial_number") or detail.get("resident_cert_serial"),
            "ca_issuer": issuer,
            "signed_at": detail.get("resident_signed_at"),
            "is_signed": bool(detail.get("resident_signature_base64")),
            "ca_valid": res_ca.get("valid"),
            "revocation_status": res_ca.get("revocation_status"),
            "message": res_ca.get("message") or ("Đã ký số" if detail.get("resident_signature_base64") else "Chưa ký"),
        },
    ]


# ============================================================================
# Nhóm 1: Quản lý hợp đồng tổng thể
# ============================================================================
@router.get("/contracts/summary")
def get_contracts_summary(
    status_filter: str | None = Query(None, alias="status"),
    room_id: int | None = None,
    search: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(20, ge=1, le=1000),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    expire_overdue_contracts(conn)
    scope_where = "1=1"
    scope_params: tuple = ()
    if str(current_user["role"]).upper() != "ADMIN":
        scope_where = "resident_id = ?"
        scope_params = (int(current_user["user_id"]),)

    kpi_row = query_one(
        conn,
        f"""
        SELECT
            COUNT(*) AS total_contracts,
            SUM(CASE WHEN status IN (N'Draft', N'Pending_User_Sign', N'ChoUserKy') THEN 1 ELSE 0 END) AS pending_sign_count,
            SUM(CASE WHEN status = N'HieuLuc' THEN 1 ELSE 0 END) AS active_count,
            SUM(CASE WHEN status IN (N'HetHan', N'ChamDutTruocThoiHan')
                      OR (status = N'HieuLuc' AND DATEDIFF(DAY, CAST(GETDATE() AS DATE), end_date) <= 30)
                 THEN 1 ELSE 0 END) AS expiring_or_ended_count
        FROM dbo.Contracts
        WHERE {scope_where}
        """,
        scope_params,
    ) or {}

    where, params = _build_contract_where(current_user, status_filter, room_id, search)
    where_sql = " AND ".join(where)
    count_row = query_one(
        conn,
        f"""
        SELECT COUNT(*) AS cnt
        FROM dbo.Contracts c
        JOIN dbo.Rooms r ON r.room_id = c.room_id
        JOIN dbo.Users u_res ON u_res.user_id = c.resident_id
        WHERE {where_sql}
        """,
        tuple(params),
    )
    total = int((count_row or {}).get("cnt") or 0)
    offset = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        {_CONTRACT_SELECT}
        WHERE {where_sql}
        ORDER BY c.contract_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [offset, page_size]),
    )
    return {
        "kpis": {
            "total_contracts": int(kpi_row.get("total_contracts") or 0),
            "pending_sign_count": int(kpi_row.get("pending_sign_count") or 0),
            "active_count": int(kpi_row.get("active_count") or 0),
            "expiring_or_ended_count": int(kpi_row.get("expiring_or_ended_count") or 0),
        },
        "items": [_enrich_contract_row(r) for r in items],
        "total": total,
        "page": page,
        "page_size": page_size,
        "total_pages": max(1, math.ceil(total / page_size)),
    }


@router.get("/contracts")
def list_contracts(
    status_filter: str | None = Query(None, alias="status"),
    room_id: int | None = None,
    search: str | None = None,
    page: int | None = Query(None, ge=1),
    page_size: int = Query(50, ge=1, le=1000),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    expire_overdue_contracts(conn)
    where, params = _build_contract_where(current_user, status_filter, room_id, search)
    paging_sql = ""
    if page is not None:
        paging_sql = " OFFSET ? ROWS FETCH NEXT ? ROWS ONLY"
        params.extend([(page - 1) * page_size, page_size])

    items = query_all(
        conn,
        f"""
        {_CONTRACT_SELECT}
        WHERE {' AND '.join(where)}
        ORDER BY c.contract_id DESC
        {paging_sql}
        """,
        tuple(params),
    )
    return [_enrich_contract_row(r) for r in items]


@router.get("/contracts/{contract_id}")
def get_contract_detail(
    contract_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(conn, f"{_CONTRACT_SELECT} WHERE c.contract_id = ?", (contract_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy hợp đồng.")
    if str(current_user["role"]).upper() != "ADMIN" and int(row["resident_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền xem hợp đồng này.")

    row = _enrich_contract_row(row)
    row["signature_logs"] = query_all(
        conn,
        """
        SELECT log_id, contract_id, user_id, signer_role, signer_name, signer_email,
               cert_serial, ca_issuer, action, contract_hash, is_valid, details, signed_at
        FROM dbo.ContractSignatureLogs
        WHERE contract_id = ?
        ORDER BY log_id DESC
        """,
        (contract_id,),
    )
    row["revision_requests"] = query_all(
        conn,
        """
        SELECT cr.request_id, cr.contract_id, cr.requester_id, u.full_name AS requester_name,
               cr.request_type, cr.request_notes, cr.admin_response, cr.status, cr.created_at, cr.resolved_at
        FROM dbo.ContractRequests cr
        JOIN dbo.Users u ON u.user_id = cr.requester_id
        WHERE cr.contract_id = ?
        ORDER BY cr.request_id DESC
        """,
        (contract_id,),
    )
    return row


@router.post("/contracts", status_code=201)
@router.post("/admin/contracts", status_code=201)
def create_contract(
    payload: CreateContractRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    s_date = _parse_date(payload.start_date, "Ngày bắt đầu")
    e_date = _parse_date(payload.end_date, "Ngày kết thúc")
    if e_date <= s_date:
        raise HTTPException(status_code=400, detail="Ngày kết thúc phải sau ngày bắt đầu.")

    room_row = query_one(conn, "SELECT room_id, max_occupants, current_occupants, status FROM dbo.Rooms WHERE room_id = ? AND deleted_at IS NULL", (payload.room_id,))
    if not room_row:
        raise HTTPException(status_code=404, detail="Không tìm thấy căn hộ.")
    if room_row["status"] == "MAINTENANCE" or int(room_row["current_occupants"]) >= int(room_row["max_occupants"]):
        raise HTTPException(status_code=409, detail="Phòng đã đủ số người tối đa hoặc đang bảo trì.")
    if not query_one(conn, "SELECT user_id FROM dbo.Users WHERE user_id = ? AND deleted_at IS NULL", (payload.resident_id,)):
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")
    _check_resident_has_other_contract(conn, payload.resident_id)

    code = f"HD-{datetime.now().strftime('%Y%m%d%H%M%S')}"
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.Contracts (
            contract_code, title, contract_type, room_id, admin_id, resident_id,
            start_date, end_date, lease_months, monthly_price, deposit_amount, payment_cycle_months, terms_content, status
        )
        OUTPUT INSERTED.contract_id
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, N'Draft')
        """,
        (
            code,
            payload.title.strip(),
            payload.contract_type.strip().upper(),
            payload.room_id,
            int(admin_user["user_id"]),
            payload.resident_id,
            s_date,
            e_date,
            payload.lease_months,
            payload.monthly_price,
            payload.deposit_amount,
            payload.payment_cycle_months,
            payload.terms_content,
        ),
    )
    cid = int(cur.fetchone()[0])
    if payload.request_id:
        cur.execute(
            """
            UPDATE dbo.ContractRequests
            SET contract_id = ?, status = N'DaChapNhan', handled_by = ?, resolved_at = SYSDATETIMEOFFSET()
            WHERE request_id = ?
            """,
            (cid, int(admin_user["user_id"]), payload.request_id),
        )
    conn.commit()
    _log_audit(conn, int(admin_user["user_id"]), "CONTRACT_CREATE", cid, {"contract_code": code})
    return get_contract_detail(cid, admin_user, conn)


@router.put("/contracts/{contract_id}")
def update_contract(
    contract_id: int,
    payload: UpdateContractRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    existing = query_one(conn, "SELECT status, start_date, end_date FROM dbo.Contracts WHERE contract_id = ?", (contract_id,))
    if not existing:
        raise HTTPException(status_code=404, detail="Không tìm thấy hợp đồng.")
    if existing["status"] != "Draft":
        raise HTTPException(status_code=400, detail="Chỉ có thể chỉnh sửa hợp đồng ở trạng thái Draft.")

    s_date = _parse_date(payload.start_date, "Ngày bắt đầu") if payload.start_date else _parse_date(str(existing["start_date"]), "Ngày bắt đầu")
    e_date = _parse_date(payload.end_date, "Ngày kết thúc") if payload.end_date else _parse_date(str(existing["end_date"]), "Ngày kết thúc")
    if e_date <= s_date:
        raise HTTPException(status_code=400, detail="Ngày kết thúc phải sau ngày bắt đầu.")

    updates = []
    params = []
    for field in ("title", "room_id", "resident_id", "monthly_price", "deposit_amount", "payment_cycle_months", "terms_content"):
        val = getattr(payload, field)
        if val is not None:
            updates.append(f"{field} = ?")
            params.append(val.strip() if isinstance(val, str) else val)
    if payload.start_date is not None:
        updates.append("start_date = ?")
        params.append(s_date)
    if payload.end_date is not None:
        updates.append("end_date = ?")
        params.append(e_date)
    if updates:
        updates.append("updated_at = SYSDATETIMEOFFSET()")
        params.append(contract_id)
        execute(conn, f"UPDATE dbo.Contracts SET {', '.join(updates)} WHERE contract_id = ?", tuple(params), commit=True)
        _log_audit(conn, int(admin_user["user_id"]), "CONTRACT_UPDATE", contract_id)
    return get_contract_detail(contract_id, admin_user, conn)


@router.delete("/contracts/{contract_id}")
def delete_contract(
    contract_id: int,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    existing = query_one(conn, "SELECT status FROM dbo.Contracts WHERE contract_id = ?", (contract_id,))
    if not existing:
        raise HTTPException(status_code=404, detail="Không tìm thấy hợp đồng.")
    if existing["status"] != "Draft":
        raise HTTPException(status_code=400, detail="Chỉ có thể xóa hợp đồng ở trạng thái Draft.")
    execute(conn, "DELETE FROM dbo.Contracts WHERE contract_id = ?", (contract_id,), commit=True)
    _log_audit(conn, int(admin_user["user_id"]), "CONTRACT_DELETE", contract_id)
    return {"message": "Đã xóa bản nháp hợp đồng."}


@router.post("/contracts/{contract_id}/approve-request")
def approve_rental_request(
    contract_id: int,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Admin duyệt yêu cầu thuê phòng (Pending_Approval) -> tạo hợp đồng chính thức (Draft) để ký số đôi."""
    detail = get_contract_detail(contract_id, admin_user, conn)
    if detail["status"] != "Pending_Approval":
        raise HTTPException(status_code=400, detail="Chỉ duyệt tạo hợp đồng cho yêu cầu ở trạng thái Pending_Approval.")
    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET status = N'Draft',
            end_date = DATEADD(MONTH, lease_months, start_date),
            title = REPLACE(title, N'Yêu cầu thuê phòng', N'Hợp đồng thuê phòng'),
            updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (contract_id,),
        commit=True,
    )
    _log_audit(conn, int(admin_user["user_id"]), "ADMIN_APPROVE_RENTAL_REQUEST", contract_id)
    return {"message": "Đã tạo hợp đồng chính thức (Draft). Bạn có thể tiến hành ký số đôi.", "contract_id": contract_id, "status": "Draft"}


@router.post("/contracts/{contract_id}/send-to-resident")
def send_contract_to_resident(
    contract_id: int,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Chuyển hợp đồng Draft sang Pending_User_Sign (tính hash sẵn) để gửi cư dân xem/ký."""
    detail = get_contract_detail(contract_id, admin_user, conn)
    if detail["status"] != "Draft":
        raise HTTPException(status_code=400, detail="Chỉ gửi được hợp đồng ở trạng thái Draft.")

    c_hash = _compute_hash(_canonical_dict(detail))
    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET status = N'Pending_User_Sign', contract_hash_sha256 = ?, updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (c_hash, contract_id),
        commit=True,
    )
    _log_audit(conn, int(admin_user["user_id"]), "CONTRACT_SENT_TO_RESIDENT", contract_id, {"contract_hash": c_hash})
    return {"message": "Đã gửi hợp đồng cho cư dân ký.", "contract_id": contract_id, "contract_hash_sha256": c_hash}


@router.post("/contracts/{contract_id}/request-otp")
async def request_contract_otp(
    contract_id: int,
    signer_role: str = Query(..., pattern="^(Admin|Resident)$"),
    cccd: str | None = Query(default=None),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    # Tính ContractHash duy nhất 1 lần ở bước xin OTP (nếu Admin ký lại bản nháp thì cập nhật hash mới) và lưu ngay vào DB
    if detail["status"] in ("Draft", "Pending_Admin_Sign") or not detail.get("contract_hash_sha256"):
        c_hash = _compute_hash(_canonical_dict(detail))
        execute(
            conn,
            "UPDATE dbo.Contracts SET contract_hash_sha256 = ?, updated_at = SYSDATETIMEOFFSET() WHERE contract_id = ?",
            (c_hash, contract_id),
            commit=True,
        )
    else:
        c_hash = str(detail["contract_hash_sha256"]).strip().lower()
    target_cccd = (cccd or (detail["admin_cccd"] if signer_role == "Admin" else detail["resident_cccd"]) or "").strip()
    target_email = detail["admin_email"] if signer_role == "Admin" else detail["resident_email"]
    if not target_cccd:
        raise HTTPException(status_code=400, detail="Tài khoản chưa có số CCCD để yêu cầu OTP ký số.")

    async with httpx.AsyncClient(timeout=15) as client:
        try:
            res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/send-otp",
                json={"cccd": target_cccd, "email": target_email, "purpose": "SIGN", "contract_hash_sha256": c_hash},
            )
            if res.status_code != 200:
                ca_detail = res.json().get("detail") if "application/json" in res.headers.get("content-type", "") else res.text
                raise HTTPException(status_code=res.status_code, detail=ca_detail or "CA Server từ chối phát hành OTP.")
            return res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Không thể kết nối dịch vụ CA ({settings.THIRDPARTY_CA_URL}): {exc}")


@router.post("/contracts/{contract_id}/admin-sign")
async def admin_sign_contract(
    contract_id: int,
    req: SignContractRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, admin_user, conn)
    if detail["status"] not in ("Draft", "Pending_Admin_Sign"):
        raise HTTPException(status_code=400, detail="Chỉ ký Admin khi hợp đồng ở trạng thái Draft hoặc Pending_Admin_Sign.")

    c_hash = str(detail.get("contract_hash_sha256") or "").strip().lower()
    if not c_hash:
        raise HTTPException(status_code=400, detail="Chưa có mã băm hợp đồng (ContractHash). Vui lòng bấm Gửi OTP trước khi ký.")
    target_cccd = (req.cccd or detail.get("admin_cccd") or "").strip()
    async with httpx.AsyncClient(timeout=15) as client:
        try:
            ca_res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/sign-contract",
                json={
                    "cccd": target_cccd,
                    "pin": req.pin,
                    "otp": req.otp.strip(),
                    "contract_hash_sha256": c_hash,
                },
            )
            if ca_res.status_code != 200:
                ca_detail = ca_res.json().get("detail") if "application/json" in ca_res.headers.get("content-type", "") else ca_res.text
                raise HTTPException(status_code=ca_res.status_code, detail=ca_detail or "Lỗi ký số từ CA.")
            ca_data = ca_res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Lỗi kết nối CA Server: {exc}")

    # Admin ký nháp -> chuyển sang Pending_User_Sign
    next_status = "Pending_User_Sign"
    signer_name = ca_data.get("signer_name") or detail.get("admin_name")
    issuer = ca_data.get("issuer") or "Homely Root CA"

    generated_invoice_code: str | None = None
    try:
        cur = conn.cursor()
        cur.execute(
            """
            UPDATE dbo.Contracts
            SET status = ?,
                contract_hash_sha256 = ?,
                admin_signature_base64 = ?,
                admin_certificate_pem = ?,
                admin_cert_serial = ?,
                admin_signer_name = ?,
                admin_signed_at = SYSDATETIMEOFFSET(),
                ca_issuer = ?,
                is_verified = CASE WHEN ? = N'HieuLuc' THEN 1 ELSE is_verified END,
                verified_at = CASE WHEN ? = N'HieuLuc' THEN SYSDATETIMEOFFSET() ELSE verified_at END,
                updated_at = SYSDATETIMEOFFSET()
            WHERE contract_id = ?
            """,
            (
                next_status,
                c_hash,
                ca_data.get("signature_base64"),
                ca_data.get("certificate_pem"),
                ca_data.get("serial_number"),
                signer_name,
                issuer,
                next_status,
                next_status,
                contract_id,
            ),
        )
        if next_status == "HieuLuc":
            generated_invoice_code = _activate_contract_and_generate_invoice(conn, detail, int(admin_user["user_id"]))
        conn.commit()
    except Exception:
        conn.rollback()
        raise

    _log_signature(
        conn,
        contract_id,
        int(admin_user["user_id"]),
        "ADMIN",
        signer_name,
        detail.get("admin_email"),
        ca_data.get("serial_number"),
        issuer,
        "ADMIN_SIGN",
        c_hash,
        True,
        "Bên A (Ban Quản Lý) đã ký số hợp đồng qua CA.",
    )
    _log_audit(conn, int(admin_user["user_id"]), "ADMIN_SIGN_CONTRACT", contract_id, {"contract_hash": c_hash, "next_status": next_status, "invoice_code": generated_invoice_code})
    return {
        "message": "Admin đã ký số hợp đồng.",
        "contract_id": contract_id,
        "status": next_status,
        "contract_hash_sha256": c_hash,
        "invoice_code": generated_invoice_code,
    }


@router.post("/contracts/{contract_id}/revoke")
@router.post("/admin/contracts/{contract_id}/revoke-to-draft")
def revoke_contract_to_draft(
    contract_id: int,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, admin_user, conn)
    if detail["status"] not in ("ChoUserKy", "Pending_User_Sign"):
        raise HTTPException(status_code=400, detail="Chỉ thu hồi về nháp được khi hợp đồng ở trạng thái ChoUserKy.")
    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET status = N'Draft', contract_hash_sha256 = NULL,
            admin_signature_base64 = NULL, admin_certificate_pem = NULL, admin_cert_serial = NULL,
            admin_signer_name = NULL, admin_signed_at = NULL,
            is_verified = 0, verified_at = NULL,
            updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (contract_id,),
        commit=True,
    )
    _log_signature(
        conn, contract_id, int(admin_user["user_id"]), "ADMIN",
        detail.get("admin_name"), detail.get("admin_email"), None, None,
        "REVOKE_TO_DRAFT", detail.get("contract_hash_sha256"), None, "Thu hồi chữ ký Admin về trạng thái Draft.",
    )
    _log_audit(conn, int(admin_user["user_id"]), "REVOKE_CONTRACT_TO_DRAFT", contract_id)
    return {"message": "Đã thu hồi chữ ký Admin về trạng thái Draft."}


@router.post("/contracts/{contract_id}/user-sign")
async def user_sign_contract(
    contract_id: int,
    req: SignContractRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] not in ("ChoUserKy", "Pending_User_Sign"):
        raise HTTPException(status_code=400, detail="Hợp đồng chưa ở trạng thái ChoUserKy (chỉ ký khi Admin đã ký nháp).")
    c_hash = str(detail.get("contract_hash_sha256") or "").strip().lower()
    if not c_hash:
        raise HTTPException(status_code=400, detail="Chưa có mã băm hợp đồng (ContractHash). Vui lòng bấm Gửi OTP trước khi ký.")
    target_cccd = (req.cccd or detail.get("resident_cccd") or "").strip()

    async with httpx.AsyncClient(timeout=15) as client:
        try:
            ca_res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/sign-contract",
                json={
                    "cccd": target_cccd,
                    "pin": req.pin,
                    "otp": req.otp.strip(),
                    "contract_hash_sha256": c_hash,
                },
            )
            if ca_res.status_code != 200:
                ca_detail = ca_res.json().get("detail") if "application/json" in ca_res.headers.get("content-type", "") else ca_res.text
                raise HTTPException(status_code=ca_res.status_code, detail=ca_detail or "Lỗi ký số từ CA.")
            ca_data = ca_res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Lỗi kết nối CA Server: {exc}")

    signer_name = ca_data.get("signer_name") or detail.get("resident_name")
    issuer = ca_data.get("issuer") or detail.get("ca_issuer") or "Homely Root CA"
    next_status = "HieuLuc" if detail.get("admin_signature_base64") else "Pending_Admin_Sign"
    if next_status == "HieuLuc":
        _check_resident_has_other_contract(conn, int(detail["resident_id"]), exclude_contract_id=contract_id)

    generated_invoice_code: str | None = None
    try:
        cur = conn.cursor()
        cur.execute(
            """
            UPDATE dbo.Contracts
            SET status = ?,
                contract_hash_sha256 = ?,
                resident_signature_base64 = ?,
                resident_certificate_pem = ?,
                resident_cert_serial = ?,
                resident_signer_name = ?,
                resident_signed_at = SYSDATETIMEOFFSET(),
                ca_issuer = ?,
                is_verified = CASE WHEN ? = N'HieuLuc' THEN 1 ELSE is_verified END,
                verified_at = CASE WHEN ? = N'HieuLuc' THEN SYSDATETIMEOFFSET() ELSE verified_at END,
                updated_at = SYSDATETIMEOFFSET()
            WHERE contract_id = ?
            """,
            (
                next_status,
                c_hash,
                ca_data.get("signature_base64"),
                ca_data.get("certificate_pem"),
                ca_data.get("serial_number"),
                signer_name,
                issuer,
                next_status,
                next_status,
                contract_id,
            ),
        )
        if next_status == "HieuLuc":
            generated_invoice_code = _activate_contract_and_generate_invoice(conn, detail, int(current_user["user_id"]))
        conn.commit()
    except Exception:
        conn.rollback()
        raise

    if next_status == "HieuLuc":
        from routers.services import ensure_fixed_services_and_monthly_invoices
        ensure_fixed_services_and_monthly_invoices(conn, int(detail["resident_id"]))

    _log_signature(
        conn,
        contract_id,
        int(current_user["user_id"]),
        "USER",
        signer_name,
        detail.get("resident_email"),
        ca_data.get("serial_number"),
        issuer,
        "RESIDENT_SIGN",
        c_hash,
        True,
        "Bên B (Cư dân) đã ký số hợp đồng qua CA.",
    )
    _log_audit(conn, int(current_user["user_id"]), "RESIDENT_SIGN_COMPLETED", contract_id, {"next_status": next_status, "invoice_code": generated_invoice_code})
    msg = "Cư dân đã ký số hoàn tất. Hợp đồng có hiệu lực." if next_status == "HieuLuc" else "Cư dân đã ký số. Chờ Admin ký xác nhận."
    return {"message": msg, "contract_id": contract_id, "status": next_status, "invoice_code": generated_invoice_code}


@router.post("/contracts/{contract_id}/user-reject")
def user_reject_sign(
    contract_id: int,
    req: RejectSignRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] != "Pending_User_Sign":
        raise HTTPException(status_code=400, detail="Chỉ từ chối ký khi hợp đồng đang chờ cư dân ký.")
    execute(
        conn,
        """
        INSERT INTO dbo.ContractRequests (contract_id, requester_id, room_id, request_type, request_notes, status)
        VALUES (?, ?, ?, N'SIGN_REJECTION', ?, N'Pending')
        """,
        (contract_id, int(current_user["user_id"]), detail["room_id"], req.reason),
        commit=True,
    )
    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET status = N'Draft', contract_hash_sha256 = NULL,
            admin_signature_base64 = NULL, admin_certificate_pem = NULL, admin_cert_serial = NULL,
            admin_signer_name = NULL, admin_signed_at = NULL,
            is_verified = 0, verified_at = NULL,
            updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (contract_id,),
        commit=True,
    )
    _log_signature(
        conn, contract_id, int(current_user["user_id"]), "USER",
        detail.get("resident_name"), detail.get("resident_email"), None, None,
        "RESIDENT_REJECT", detail.get("contract_hash_sha256"), False, f"Từ chối ký: {req.reason}",
    )
    _log_audit(conn, int(current_user["user_id"]), "RESIDENT_REJECT_SIGN", contract_id, {"reason": req.reason})
    return {"message": "Đã từ chối ký và gửi yêu cầu chỉnh sửa tới Ban Quản Lý."}


@router.post("/contracts/{contract_id}/renew")
def renew_contract(
    contract_id: int,
    payload: RenewContractRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Gia hạn hợp đồng đang hiệu lực / sắp hết hạn / hết hạn."""
    detail = get_contract_detail(contract_id, admin_user, conn)
    if detail["status"] not in ("Completed", "Active", "Expiring_Soon", "Expired"):
        raise HTTPException(status_code=400, detail="Chỉ gia hạn được hợp đồng đã ký hoặc hết hạn.")

    cur_end = _parse_date(str(detail["end_date"]), "Ngày kết thúc hiện tại")
    new_end = _parse_date(payload.new_end_date, "Ngày kết thúc mới")
    if new_end <= cur_end:
        raise HTTPException(status_code=400, detail="Ngày kết thúc mới phải sau ngày kết thúc hiện tại.")

    new_price = payload.new_monthly_price if payload.new_monthly_price is not None else float(detail["monthly_price"])
    append_note = f"\n[Gia hạn đến {new_end.isoformat()}] {payload.notes.strip()}" if payload.notes and payload.notes.strip() else ""
    new_terms = f"{detail['terms_content']}{append_note}"

    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET end_date = ?, monthly_price = ?, terms_content = ?, status = N'Active', updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (new_end, new_price, new_terms, contract_id),
        commit=True,
    )
    _log_audit(conn, int(admin_user["user_id"]), "CONTRACT_RENEW", contract_id, {"new_end_date": new_end.isoformat(), "new_monthly_price": new_price})
    return get_contract_detail(contract_id, admin_user, conn)


@router.post("/contracts/{contract_id}/reject-and-request-edit")
def reject_and_request_edit(
    contract_id: int,
    req: RejectSignRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    """User từ chối ký (Pending_User_Sign / ChoUserKy) -> hủy chữ ký Admin, đẩy hợp đồng về Draft kèm yêu cầu sửa."""
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] not in ("Pending_User_Sign", "ChoUserKy"):
        raise HTTPException(status_code=400, detail="Chỉ từ chối & yêu cầu sửa khi hợp đồng ở trạng thái Chờ user ký.")
    reason = req.reason.strip()
    execute(
        conn,
        """
        UPDATE dbo.Contracts
        SET status = N'Draft',
            contract_hash_sha256 = NULL,
            admin_signature_base64 = NULL,
            admin_certificate_pem = NULL,
            admin_cert_serial = NULL,
            admin_signer_name = NULL,
            admin_signed_at = NULL,
            is_verified = 0,
            verified_at = NULL,
            updated_at = SYSDATETIMEOFFSET()
        WHERE contract_id = ?
        """,
        (contract_id,),
        commit=True,
    )
    execute(
        conn,
        """
        INSERT INTO dbo.ContractRequests (contract_id, requester_id, room_id, request_type, request_notes, status)
        VALUES (?, ?, ?, N'ChinhSuaNhap', ?, N'DaTiepNhan')
        """,
        (contract_id, int(current_user["user_id"]), detail["room_id"], reason),
        commit=True,
    )
    _log_signature(
        conn, contract_id, int(current_user["user_id"]), "USER",
        detail.get("resident_name"), detail.get("resident_email"), None, None,
        "REJECT_TO_DRAFT", detail.get("contract_hash_sha256"), None, f"Cư dân từ chối & yêu cầu sửa lại: {reason}",
    )
    return {"contract_id": contract_id, "status": "Draft", "message": "Đã từ chối ký và chuyển hợp đồng về Nháp để Admin chỉnh sửa."}


@router.post("/contracts/{contract_id}/request-early-termination")
def request_early_termination(
    contract_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Gửi mã OTP 6 số qua Email cư dân để xác nhận chấm dứt hợp đồng trước thời hạn."""
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] != "HieuLuc":
        raise HTTPException(status_code=400, detail="Chỉ chấm dứt trước thời hạn được khi hợp đồng đang Có hiệu lực (HieuLuc).")
    if str(current_user["role"]).upper() != "ADMIN" and int(detail["resident_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền thực hiện thao tác này.")

    to_email = detail.get("resident_email") or current_user.get("email")
    if not to_email:
        raise HTTPException(status_code=400, detail="Tài khoản chưa có Email để nhận OTP.")

    otp = f"{secrets.randbelow(1000000):06d}"
    expires_at = datetime.now(timezone.utc) + timedelta(minutes=5)
    execute(
        conn,
        "INSERT INTO dbo.OtpVerifications (user_id, purpose, channel, destination, code_hash, expires_at) VALUES (?, N'SIGN_CONTRACT', N'EMAIL', ?, ?, ?)",
        (int(current_user["user_id"]), to_email, hash_token(otp), expires_at),
        commit=True,
    )

    email_sent = False
    if settings.SMTP_USER and settings.SMTP_PASSWORD:
        try:
            msg = EmailMessage()
            msg["Subject"] = f"[Homely] OTP xác nhận chấm dứt hợp đồng {detail['contract_code']}"
            msg["From"] = settings.SMTP_FROM or settings.SMTP_USER
            msg["To"] = to_email
            msg.set_content(
                f"Xin chào {detail.get('resident_name')},\n\n"
                f"Mã OTP xác nhận chấm dứt hợp đồng {detail['contract_code']} trước thời hạn là: {otp}\n"
                "Mã có hiệu lực trong 5 phút.\n\nTrân trọng,\nHomely"
            )
            with smtplib.SMTP(settings.SMTP_HOST, settings.SMTP_PORT, timeout=20) as smtp:
                smtp.ehlo(); smtp.starttls(); smtp.ehlo()
                smtp.login(settings.SMTP_USER, settings.SMTP_PASSWORD)
                smtp.send_message(msg)
            email_sent = True
        except Exception:
            email_sent = False

    res: dict[str, Any] = {
        "email_sent": email_sent,
        "message": f"Đã gửi mã OTP xác nhận chấm dứt hợp đồng tới {to_email}." if email_sent else "Đã tạo mã OTP (chế độ test).",
    }
    if not email_sent:
        res["debug_otp"] = otp
    return res


@router.post("/contracts/{contract_id}/confirm-early-termination")
def confirm_early_termination(
    contract_id: int,
    req: EarlyTerminationConfirmRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Xác nhận OTP chấm dứt hợp đồng trước thời hạn -> ChamDutTruocThoiHan, trả slot phòng & ngắt dịch vụ."""
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] != "HieuLuc":
        raise HTTPException(status_code=400, detail="Hợp đồng không ở trạng thái Có hiệu lực (HieuLuc).")

    uid = int(current_user["user_id"])
    otp_row = query_one(
        conn,
        """
        SELECT TOP (1) otp_id, code_hash, expires_at
        FROM dbo.OtpVerifications
        WHERE user_id = ? AND purpose = N'SIGN_CONTRACT' AND consumed_at IS NULL
        ORDER BY created_at DESC
        """,
        (uid,),
    )
    if not otp_row or otp_row["code_hash"] != hash_token(req.otp_code.strip()):
        raise HTTPException(status_code=400, detail="Mã OTP không chính xác hoặc đã hết hạn.")

    cur = conn.cursor()
    cur.execute("UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (otp_row["otp_id"],))
    cur.execute(
        "UPDATE dbo.Contracts SET status = N'ChamDutTruocThoiHan', liquidation_reason = ?, liquidated_at = SYSDATETIMEOFFSET(), updated_at = SYSDATETIMEOFFSET() WHERE contract_id = ?",
        (req.reason or "Cư dân chấm dứt hợp đồng trước thời hạn", contract_id),
    )
    cur.execute(
        "UPDATE dbo.RoomRegistrations SET status = N'ENDED', move_out_date = CAST(GETDATE() AS DATE), updated_at = SYSDATETIMEOFFSET() WHERE room_id = ? AND user_id = ? AND status = N'ACTIVE'",
        (detail["room_id"], detail["resident_id"]),
    )
    cur.execute(
        """
        UPDATE dbo.ServiceSubscriptions
        SET status = N'CANCELLED', cancelled_at = SYSDATETIMEOFFSET(), updated_at = SYSDATETIMEOFFSET()
        WHERE user_id = ? AND status IN (N'ACTIVE', N'PENDING', N'PENDING_PAYMENT')
        """,
        (detail["resident_id"],),
    )
    cur.execute("SELECT COUNT(*) FROM dbo.Contracts WHERE room_id = ? AND status = N'HieuLuc'", (detail["room_id"],))
    active_cnt = int(cur.fetchone()[0] or 0)
    cur.execute(
        """
        UPDATE dbo.Rooms
        SET current_occupants = ?,
            status = CASE WHEN status = N'MAINTENANCE' THEN N'MAINTENANCE' WHEN ? >= max_occupants THEN N'REGISTERED' ELSE N'AVAILABLE' END,
            updated_at = SYSDATETIMEOFFSET()
        WHERE room_id = ?
        """,
        (active_cnt, active_cnt, detail["room_id"]),
    )
    conn.commit()
    _log_audit(conn, uid, "EARLY_TERMINATION", contract_id, {"room_id": detail["room_id"]})
    return {"contract_id": contract_id, "status": "ChamDutTruocThoiHan", "message": "Đã chấm dứt hợp đồng trước thời hạn và trả lại chỗ trống cho phòng."}


@router.get("/contracts/{contract_id}/export-json")
@router.get("/contracts/{contract_id}/evidence-json")
def export_contract_json(
    contract_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] not in ("HieuLuc", "HetHan", "ChamDutTruocThoiHan"):
        raise HTTPException(status_code=400, detail="Chỉ xuất chứng từ .json cho hợp đồng đã hoàn tất ký số 2 bên.")
    canonical = _canonical_contract_dict(detail)
    computed_hash = _compute_hash(canonical)
    return {
        "contract_info": {
            "contract_id": detail["contract_id"],
            "contract_code": detail["contract_code"],
            "title": detail.get("title"),
            "room_code": detail.get("room_code"),
            "status": detail.get("status"),
            "lease_months": detail.get("lease_months"),
        },
        "contract_content": canonical,
        "contract_data": canonical,
        "contract_hash_sha256": detail.get("contract_hash_sha256") or computed_hash,
        "signatures": {
            "admin": {"signature_base64": detail["admin_signature_base64"], "signed_at": detail["admin_signed_at"]},
            "resident": {"signature_base64": detail["resident_signature_base64"], "signed_at": detail["resident_signed_at"]},
        },
        "certificates": {
            "admin": {"certificate_pem": detail["admin_certificate_pem"], "cert_serial": detail["admin_cert_serial"]},
            "resident": {"certificate_pem": detail["resident_certificate_pem"], "cert_serial": detail["resident_cert_serial"]},
        },
        "admin_signature": {
            "full_name": detail["admin_signer_name"] or detail["admin_name"],
            "email": detail["admin_email"],
            "cert_serial": detail["admin_cert_serial"],
            "signature_base64": detail["admin_signature_base64"],
            "certificate_pem": detail["admin_certificate_pem"],
            "signed_at": detail["admin_signed_at"],
        },
        "resident_signature": {
            "full_name": detail["resident_signer_name"] or detail["resident_name"],
            "email": detail["resident_email"],
            "cert_serial": detail["resident_cert_serial"],
            "signature_base64": detail["resident_signature_base64"],
            "certificate_pem": detail["resident_certificate_pem"],
            "signed_at": detail["resident_signed_at"],
        },
        "system_metadata": {
            "contract_id": detail["contract_id"],
            "contract_code": detail["contract_code"],
            "ca_issuer": detail.get("ca_issuer") or "Homely Root CA",
            "status": detail["status"],
            "exported_at": datetime.now(timezone.utc).isoformat(),
        },
    }


@router.get("/contracts/{contract_id}/export-pdf")
def export_contract_pdf(
    contract_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] not in ("HieuLuc", "HetHan", "ChamDutTruocThoiHan"):
        raise HTTPException(status_code=400, detail="Chỉ xuất PDF chính thức cho hợp đồng đã hoàn tất ký số 2 bên.")
    buffer = BytesIO()
    doc = SimpleDocTemplate(buffer, pagesize=A4, rightMargin=36, leftMargin=36, topMargin=36, bottomMargin=36)
    styles = getSampleStyleSheet()
    title_style = ParagraphStyle("TitleC", parent=styles["Heading1"], fontSize=16, alignment=1, textColor=colors.HexColor("#16A34A"))
    sub_style = ParagraphStyle("SubC", parent=styles["Normal"], fontSize=10, alignment=1, textColor=colors.HexColor("#4B5563"))
    body_style = ParagraphStyle("BodyC", parent=styles["Normal"], fontSize=10, leading=14)

    story = [
        Paragraph("CONG HOA XA HOI CHU NGHIA VIET NAM", sub_style),
        Paragraph("Doc lap - Tu do - Hanh phuc", sub_style),
        Spacer(1, 8),
        HRFlowable(width="60%", thickness=1, color=colors.HexColor("#16A34A"), spaceAfter=12),
        Paragraph("HOP DONG THUE CAN HO DIEN TU", title_style),
        Paragraph(f"Ma so: {detail['contract_code']} | Phong: {detail['room_code']} | Trang thai: {detail['status']}", sub_style),
        Spacer(1, 14),
    ]
    t_parties = Table(
        [
            [Paragraph("<b>BEN CHO THUE (BQL)</b>", body_style), Paragraph("<b>BEN THUE (CU DAN)</b>", body_style)],
            [
                Paragraph(
                    f"{detail['admin_name']}<br/>Email: {detail['admin_email'] or ''}<br/>Serial CA: {detail['admin_cert_serial'] or 'Chua ky'}",
                    body_style,
                ),
                Paragraph(
                    f"{detail['resident_name']}<br/>Email: {detail['resident_email'] or ''}<br/>Serial CA: {detail['resident_cert_serial'] or 'Chua ky'}",
                    body_style,
                ),
            ],
        ],
        colWidths=[260, 260],
    )
    t_parties.setStyle(TableStyle([("GRID", (0, 0), (-1, -1), 0.5, colors.HexColor("#BBF7D0")), ("BACKGROUND", (0, 0), (-1, -1), colors.HexColor("#F0FDF4"))]))
    story.extend([t_parties, Spacer(1, 12)])
    for line in str(detail["terms_content"]).split("\n"):
        if line.strip():
            story.append(Paragraph(line.strip(), body_style))
            story.append(Spacer(1, 3))
    doc.build(story)
    buffer.seek(0)

    pdf_path = f"/api/contracts/{contract_id}/export-pdf"
    execute(conn, "UPDATE dbo.Contracts SET file_path = ?, pdf_url = ? WHERE contract_id = ?", (pdf_path, pdf_path, contract_id), commit=True)

    return StreamingResponse(
        buffer,
        media_type="application/pdf",
        headers={"Content-Disposition": f"attachment; filename=HopDong_{detail['contract_code']}.pdf"},
    )


# ============================================================================
# Nhóm 2: Xác thực chứng từ & Proxy CA (cổng 5050)
# ============================================================================
@router.post("/contracts/{contract_id}/verify-1click")
@router.post("/contracts/{contract_id}/verify-live")
async def verify_contract_1click(
    contract_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    detail = get_contract_detail(contract_id, current_user, conn)
    if detail["status"] not in ("HieuLuc", "HetHan", "ChamDutTruocThoiHan"):
        raise HTTPException(status_code=400, detail="Chỉ giám định CA cho hợp đồng đã hoàn tất ký số 2 bên.")
    if not detail["admin_signature_base64"] or not detail["resident_signature_base64"]:
        return {
            "status": "INCOMPLETE",
            "is_valid": False,
            "verdict": "Hợp đồng chưa đủ chữ ký của cả hai bên.",
            "signers": _build_signers_summary(detail),
        }

    payload = {
        "contract_data": _canonical_dict(detail),
        "contract_hash_sha256": detail["contract_hash_sha256"],
        "admin_signature": {
            "cccd": detail["admin_cccd"],
            "full_name": detail["admin_name"],
            "signature_base64": detail["admin_signature_base64"],
            "certificate_pem": detail["admin_certificate_pem"],
        },
        "resident_signature": {
            "cccd": detail["resident_cccd"],
            "full_name": detail["resident_name"],
            "signature_base64": detail["resident_signature_base64"],
            "certificate_pem": detail["resident_certificate_pem"],
        },
    }
    async with httpx.AsyncClient(timeout=15) as client:
        try:
            ca_res = await client.post(f"{settings.THIRDPARTY_CA_URL}/api/ca/verify-contract", json=payload)
            ca_data = ca_res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Không thể kết nối dịch vụ CA ({settings.THIRDPARTY_CA_URL}): {exc}")

    is_valid = bool(ca_data.get("is_valid"))
    execute(
        conn,
        "UPDATE dbo.Contracts SET is_verified = ?, verified_at = SYSDATETIMEOFFSET() WHERE contract_id = ?",
        (1 if is_valid else 0, contract_id),
        commit=True,
    )
    _log_signature(
        conn,
        contract_id,
        int(current_user["user_id"]),
        "SYSTEM",
        current_user.get("full_name"),
        current_user.get("email"),
        None,
        detail.get("ca_issuer") or "Homely Root CA",
        "VERIFY_1CLICK",
        detail.get("contract_hash_sha256"),
        is_valid,
        ca_data.get("verdict"),
    )
    ca_data["contract_code"] = detail["contract_code"]
    ca_data["signers"] = _build_signers_summary(detail, ca_data)
    return ca_data


@router.post("/contracts/verify")
@router.post("/contracts/verify-offline")
@router.post("/contracts/verify-upload")
async def verify_offline_contract(
    envelope: dict[str, Any] = Body(...),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    if not isinstance(envelope, dict):
        raise HTTPException(status_code=400, detail="File không đúng định dạng gói chứng từ hợp đồng số chuẩn.")
    claimed_hash = str(envelope.get("contract_hash_sha256") or "").strip().lower()
    raw_content = envelope.get("contract_content") if isinstance(envelope.get("contract_content"), dict) else envelope.get("contract_data")
    has_sigs = bool(envelope.get("admin_signature") and envelope.get("resident_signature")) or bool(
        isinstance(envelope.get("signatures"), dict) and envelope["signatures"].get("admin") and envelope["signatures"].get("resident")
    )
    if not claimed_hash or not isinstance(raw_content, dict) or not has_sigs:
        raise HTTPException(
            status_code=400,
            detail="File không đúng định dạng gói chứng từ hợp đồng số chuẩn (thiếu contract_hash_sha256, contract_content/contract_data hoặc chữ ký 2 bên).",
        )

    # Đọc trực tiếp 11 trường từ chính file JSON người dùng upload (không truy vấn lại nội dung từ SQL Server)
    canonical_11 = _canonical_contract_dict(raw_content)
    ca_payload = dict(envelope)
    ca_payload["contract_data"] = canonical_11
    if "admin_signature" not in ca_payload and isinstance(envelope.get("signatures"), dict):
        certs = envelope.get("certificates") or {}
        ca_payload["admin_signature"] = {
            "signature_base64": envelope["signatures"]["admin"].get("signature_base64"),
            "certificate_pem": (certs.get("admin") or {}).get("certificate_pem"),
        }
        ca_payload["resident_signature"] = {
            "signature_base64": envelope["signatures"]["resident"].get("signature_base64"),
            "certificate_pem": (certs.get("resident") or {}).get("certificate_pem"),
        }

    async with httpx.AsyncClient(timeout=15) as client:
        try:
            ca_res = await client.post(f"{settings.THIRDPARTY_CA_URL}/api/ca/verify-contract", json=ca_payload)
            if ca_res.status_code != 200:
                raise HTTPException(status_code=400, detail=f"CA 5050 từ chối gói chứng từ: {ca_res.text}")
            ca_data = ca_res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Không thể kết nối dịch vụ CA: {exc}")

    ca_data["contract_code"] = canonical_11["contract_code"]
    ca_data["contract_content"] = canonical_11.get("terms_content") or json.dumps(canonical_11, ensure_ascii=False, indent=2)
    return ca_data


@router.post("/contracts/verify-lookup")
async def verify_lookup(
    payload: VerifyLookupRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Tra cứu & xác thực chứng từ theo mã hợp đồng, mã hash hoặc chuỗi chữ ký/serial."""
    where_parts: list[str] = []
    params: list[Any] = []
    if payload.contract_code and payload.contract_code.strip():
        where_parts.append("c.contract_code = ?")
        params.append(payload.contract_code.strip())
    if payload.contract_hash and payload.contract_hash.strip():
        where_parts.append("c.contract_hash_sha256 = ?")
        params.append(payload.contract_hash.strip().lower())
    if payload.cert_serial and payload.cert_serial.strip():
        s = payload.cert_serial.strip()
        where_parts.append("(c.admin_cert_serial = ? OR c.resident_cert_serial = ?)")
        params.extend([s, s])
    if payload.signature and payload.signature.strip():
        sig = payload.signature.strip()
        where_parts.append("(c.admin_signature_base64 = ? OR c.resident_signature_base64 = ?)")
        params.extend([sig, sig])

    if not where_parts:
        raise HTTPException(status_code=400, detail="Vui lòng nhập mã hợp đồng, mã hash, serial chứng thư hoặc chữ ký để tra cứu.")

    row = query_one(conn, f"{_CONTRACT_SELECT} WHERE ({' OR '.join(where_parts)})", tuple(params))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy chứng từ hợp đồng khớp với thông tin tra cứu.")

    if str(current_user["role"]).upper() != "ADMIN" and int(row["resident_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền xác thực hợp đồng này.")

    detail = _enrich_contract_row(row)
    computed_hash = _compute_hash(_canonical_dict(detail))
    stored_hash = (detail.get("contract_hash_sha256") or "").lower()
    hash_matched = bool(stored_hash and stored_hash == computed_hash)

    ca_result: dict[str, Any] | None = None
    ca_reachable = False
    if detail.get("admin_signature_base64") and detail.get("resident_signature_base64") and detail.get("admin_certificate_pem") and detail.get("resident_certificate_pem"):
        ca_payload = {
            "contract_data": _canonical_dict(detail),
            "contract_hash_sha256": stored_hash or computed_hash,
            "admin_signature": {
                "cccd": detail["admin_cccd"],
                "full_name": detail["admin_name"],
                "signature_base64": detail["admin_signature_base64"],
                "certificate_pem": detail["admin_certificate_pem"],
            },
            "resident_signature": {
                "cccd": detail["resident_cccd"],
                "full_name": detail["resident_name"],
                "signature_base64": detail["resident_signature_base64"],
                "certificate_pem": detail["resident_certificate_pem"],
            },
        }
        try:
            async with httpx.AsyncClient(timeout=10) as client:
                ca_res = await client.post(f"{settings.THIRDPARTY_CA_URL}/api/ca/verify-contract", json=ca_payload)
                if ca_res.status_code == 200:
                    ca_result = ca_res.json()
                    ca_reachable = True
        except httpx.RequestError:
            ca_reachable = False

    logs = query_all(
        conn,
        """
        SELECT log_id, signer_role, signer_name, signer_email, cert_serial, ca_issuer, action, contract_hash, is_valid, details, signed_at
        FROM dbo.ContractSignatureLogs
        WHERE contract_id = ?
        ORDER BY log_id DESC
        """,
        (detail["contract_id"],),
    )

    is_valid = bool(ca_result.get("is_valid")) if ca_result is not None else (hash_matched and bool(detail.get("is_verified")))
    verdict = (
        ca_result.get("verdict")
        if ca_result is not None
        else (
            "Dữ liệu hợp đồng toàn vẹn (khớp SHA-256) và đã ghi nhận xác thực trên hệ thống."
            if is_valid
            else "Chứng từ chưa hoàn tất ký số hoặc chưa được xác thực bởi CA."
        )
    )

    return {
        "is_valid": is_valid,
        "ca_reachable": ca_reachable,
        "verdict": verdict,
        "contract": {
            "contract_id": detail["contract_id"],
            "contract_code": detail["contract_code"],
            "title": detail["title"],
            "room_code": detail["room_code"],
            "status": detail["status"],
            "start_date": detail["start_date"],
            "end_date": detail["end_date"],
            "is_verified": bool(detail.get("is_verified")),
            "verified_at": detail.get("verified_at"),
        },
        "integrity_check": (ca_result or {}).get("integrity_check") or {
            "passed": hash_matched,
            "claimed_hash": stored_hash,
            "computed_hash": computed_hash,
            "details": "Mã băm SHA-256 khớp dữ liệu hợp đồng." if hash_matched else "Mã băm chưa khớp hoặc hợp đồng chưa phát hành ký số.",
        },
        "signers": _build_signers_summary(detail, ca_result),
        "signature_logs": logs,
    }


@router.get("/ca/cert-status/{cccd}")
async def proxy_cert_status(cccd: str, current_user: dict = Depends(get_current_user)):
    async with httpx.AsyncClient(timeout=10) as client:
        try:
            res = await client.get(f"{settings.THIRDPARTY_CA_URL}/api/ca/cert-status/{cccd.strip()}")
            return res.json()
        except httpx.RequestError as exc:
            raise HTTPException(status_code=503, detail=f"Không thể kết nối CA Server: {exc}")


# ============================================================================
# Yêu cầu chỉnh sửa / gia hạn / chấm dứt hợp đồng
# ============================================================================
_REQ_SELECT = """
    SELECT cr.request_id, cr.contract_id, c.contract_code, c.title AS contract_title, c.status AS contract_status,
           c.terms_content AS contract_terms,
           cr.requester_id, u.full_name AS requester_name, u.email AS requester_email, u.phone AS requester_phone, u.cccd AS requester_cccd,
           COALESCE(cr.room_id, c.room_id) AS room_id, r.room_code, r.rent_price AS monthly_price, r.deposit_amount,
           cr.request_type, cr.expected_start_date, cr.lease_months,
           cr.request_notes, cr.admin_response, cr.status, cr.created_at, cr.resolved_at
    FROM dbo.ContractRequests cr
    JOIN dbo.Users u ON u.user_id = cr.requester_id
    LEFT JOIN dbo.Contracts c ON c.contract_id = cr.contract_id
    LEFT JOIN dbo.Rooms r ON r.room_id = COALESCE(cr.room_id, c.room_id)
"""


@router.get("/contract-requests")
@router.get("/contract-requests/my")
@router.get("/admin/contract-requests")
@router.get("/requests")
def list_contract_requests(
    status_filter: str | None = Query(None, alias="status"),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    where = ["1=1"]
    params: list = []
    if str(current_user["role"]).upper() != "ADMIN":
        where.append("cr.requester_id = ?")
        params.append(int(current_user["user_id"]))
    if status_filter and status_filter != "ALL":
        where.append("cr.status = ?")
        params.append(status_filter)

    return query_all(
        conn,
        f"{_REQ_SELECT} WHERE {' AND '.join(where)} ORDER BY cr.request_id DESC",
        tuple(params),
    )


@router.post("/contract-requests", status_code=201)
@router.post("/requests", status_code=201)
def create_contract_request(
    payload: ContractRequestCreate,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    uid = int(current_user["user_id"])
    rtype = payload.request_type.strip()
    exp_date = _parse_date(payload.expected_start_date, "Ngày bắt đầu dự kiến") if payload.expected_start_date else date.today()
    months = payload.lease_months

    if rtype == "TaoHopDong":
        if not payload.room_id:
            raise HTTPException(status_code=400, detail="Vui lòng chọn phòng cần thuê.")
        if months is None or months < 6 or months > 24:
            raise HTTPException(status_code=400, detail="Số tháng thuê phải từ 6 đến 24 tháng.")
        _check_resident_has_other_contract(conn, uid)
        open_req = query_one(
            conn,
            "SELECT TOP (1) request_id FROM dbo.ContractRequests WHERE requester_id = ? AND request_type = N'TaoHopDong' AND status IN (N'DaTiepNhan', N'DangThaoLuan', N'Pending')",
            (uid,),
        )
        if open_req:
            raise HTTPException(status_code=409, detail="Bạn đang có 1 yêu cầu tạo hợp đồng chờ xử lý.")
        room = query_one(conn, "SELECT room_id, max_occupants, current_occupants, status FROM dbo.Rooms WHERE room_id = ? AND deleted_at IS NULL", (payload.room_id,))
        if not room or room["status"] == "MAINTENANCE" or int(room["current_occupants"]) >= int(room["max_occupants"]):
            raise HTTPException(status_code=409, detail="Phòng không trống hoặc đang bảo trì.")
    elif rtype == "ChinhSuaNhap":
        if not payload.contract_id:
            raise HTTPException(status_code=400, detail="Vui lòng chọn hợp đồng nháp cần chỉnh sửa.")
        con = query_one(conn, "SELECT status, resident_id FROM dbo.Contracts WHERE contract_id = ?", (payload.contract_id,))
        if not con or int(con["resident_id"]) != uid or con["status"] != "Draft":
            raise HTTPException(status_code=400, detail="Chỉ gửi yêu cầu chỉnh sửa khi hợp đồng đang ở trạng thái Nháp (Draft).")
    else:
        raise HTTPException(status_code=400, detail="Loại yêu cầu chỉ hỗ trợ TaoHopDong hoặc ChinhSuaNhap.")

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.ContractRequests (contract_id, requester_id, room_id, request_type, expected_start_date, lease_months, request_notes, status)
        OUTPUT INSERTED.request_id
        VALUES (?, ?, ?, ?, ?, ?, ?, N'DaTiepNhan')
        """,
        (payload.contract_id, uid, payload.room_id, rtype, exp_date, months, payload.request_notes.strip()),
    )
    req_id = int(cur.fetchone()[0])
    conn.commit()
    return {"request_id": req_id, "status": "DaTiepNhan", "message": "Đã gửi yêu cầu thành công (Đã tiếp nhận)."}


@router.post("/contract-requests/{request_id}/reply")
def reply_contract_request(
    request_id: int,
    payload: ContractRequestReply,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(conn, "SELECT request_id, requester_id, admin_response, status FROM dbo.ContractRequests WHERE request_id = ?", (request_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy yêu cầu.")
    is_admin = str(current_user["role"]).upper() == "ADMIN"
    if not is_admin and int(row["requester_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền phản hồi yêu cầu này.")
    if row["status"] not in ("DaTiepNhan", "DangThaoLuan", "Pending"):
        raise HTTPException(status_code=400, detail="Yêu cầu đã được chốt, không thể thảo luận thêm.")

    sender_tag = "Admin" if is_admin else "Cư dân"
    ts = datetime.now().strftime("%d/%m/%Y %H:%M")
    prev = (row.get("admin_response") or "").strip()
    line = f"[{ts} - {sender_tag}]: {payload.message.strip()}"
    new_hist = f"{prev}\n{line}" if prev else line

    execute(
        conn,
        "UPDATE dbo.ContractRequests SET admin_response = ?, status = N'DangThaoLuan', handled_by = CASE WHEN ? = 1 THEN ? ELSE handled_by END WHERE request_id = ?",
        (new_hist, 1 if is_admin else 0, int(current_user["user_id"]), request_id),
        commit=True,
    )
    return {"request_id": request_id, "status": "DangThaoLuan", "admin_response": new_hist, "message": "Đã gửi phản hồi thảo luận."}


@router.put("/contract-requests/{request_id}/cancel")
def cancel_contract_request(
    request_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(conn, "SELECT request_id, requester_id, status FROM dbo.ContractRequests WHERE request_id = ?", (request_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy yêu cầu.")
    if int(row["requester_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Không có quyền hủy yêu cầu này.")
    if row["status"] not in ("DaTiepNhan", "DangThaoLuan", "Pending"):
        raise HTTPException(status_code=400, detail="Chỉ hủy được yêu cầu chưa chốt.")
    execute(conn, "UPDATE dbo.ContractRequests SET status = N'DaHuy', resolved_at = SYSDATETIMEOFFSET() WHERE request_id = ?", (request_id,), commit=True)
    return {"request_id": request_id, "status": "DaHuy", "message": "Đã hủy yêu cầu."}


@router.post("/admin/contract-requests/{request_id}/reject")
def reject_contract_request(
    request_id: int,
    payload: ContractRequestDecision,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(conn, "SELECT request_id, admin_response, status FROM dbo.ContractRequests WHERE request_id = ?", (request_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy yêu cầu.")
    reason = (payload.admin_response or "Ban quản lý từ chối yêu cầu.").strip()
    prev = (row.get("admin_response") or "").strip()
    ts = datetime.now().strftime("%d/%m/%Y %H:%M")
    new_hist = f"{prev}\n[{ts} - Admin Từ chối]: {reason}" if prev else f"[{ts} - Admin Từ chối]: {reason}"
    execute(
        conn,
        "UPDATE dbo.ContractRequests SET status = N'BiTuChoi', admin_response = ?, handled_by = ?, resolved_at = SYSDATETIMEOFFSET() WHERE request_id = ?",
        (new_hist, int(admin_user["user_id"]), request_id),
        commit=True,
    )
    return {"request_id": request_id, "status": "BiTuChoi", "message": "Đã từ chối yêu cầu."}


@router.post("/admin/contract-requests/{request_id}/accept")
def accept_contract_request(
    request_id: int,
    payload: ContractRequestDecision | None = None,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(conn, f"{_REQ_SELECT} WHERE cr.request_id = ?", (request_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy yêu cầu.")
    if row["status"] not in ("DaTiepNhan", "DangThaoLuan", "Pending"):
        raise HTTPException(status_code=400, detail="Yêu cầu đã được xử lý trước đó.")

    rtype = str(row.get("request_type") or "")
    # Nhánh 1: Thuần yêu cầu tạo hợp đồng mới -> trả payload điền sẵn cho Admin xác nhận Accept tạo
    if rtype == "TaoHopDong":
        s_d = row.get("expected_start_date") or date.today()
        if isinstance(s_d, str):
            s_d = _parse_date(s_d, "Ngày bắt đầu")
        months = int(row.get("lease_months") or 6)
        m = s_d.month - 1 + months
        ey = s_d.year + m // 12
        em = m % 12 + 1
        ed = date(ey, em, min(s_d.day, 28))
        price = float(row.get("monthly_price") or 0)
        return {
            "branch": "CREATE_DRAFT",
            "request_id": request_id,
            "resident_id": row["requester_id"],
            "resident_name": row["requester_name"],
            "room_id": row["room_id"],
            "room_code": row["room_code"],
            "start_date": s_d.isoformat(),
            "end_date": ed.isoformat(),
            "lease_months": months,
            "monthly_price": price,
            "deposit_amount": float(row.get("deposit_amount") or price),
            "total_amount": round(price * months, 2),
            "title": f"Hợp đồng thuê phòng {row['room_code']} ({months} tháng)",
            "terms_content": f"Điều 1: Bên A cho {row['requester_name']} thuê phòng {row['room_code']} thời hạn {months} tháng ({s_d.isoformat()} -> {ed.isoformat()}).\nĐiều 2: Giá thuê {int(price):,} VNĐ/tháng.\nGhi chú cư dân: {row['request_notes']}",
        }

    # Nhánh 2: Chỉnh sửa nháp / Thanh lý / Phản hồi khác -> Chốt DaChapNhan & cập nhật thẳng vào hợp đồng
    note = (payload.admin_response if payload and payload.admin_response else "Admin đã chấp nhận nội dung thảo luận.").strip()
    prev = (row.get("admin_response") or "").strip()
    ts = datetime.now().strftime("%d/%m/%Y %H:%M")
    new_hist = f"{prev}\n[{ts} - Admin Chấp nhận]: {note}" if prev else f"[{ts} - Admin Chấp nhận]: {note}"

    execute(
        conn,
        "UPDATE dbo.ContractRequests SET status = N'DaChapNhan', admin_response = ?, handled_by = ?, resolved_at = SYSDATETIMEOFFSET() WHERE request_id = ?",
        (new_hist, int(admin_user["user_id"]), request_id),
        commit=True,
    )
    if row.get("contract_id") and row.get("contract_status") == "Draft":
        new_terms = (payload.updated_terms_content if payload and payload.updated_terms_content else f"{row.get('contract_terms') or ''}\n[Cập nhật theo thảo luận]: {note}").strip()
        execute(
            conn,
            "UPDATE dbo.Contracts SET terms_content = ?, updated_at = SYSDATETIMEOFFSET() WHERE contract_id = ? AND status = N'Draft'",
            (new_terms, row["contract_id"]),
            commit=True,
        )
    return {"branch": "APPLIED", "request_id": request_id, "status": "DaChapNhan", "message": "Đã chấp nhận và cập nhật vào hợp đồng."}


@router.put("/contract-requests/{request_id}/resolve")
@router.put("/requests/{request_id}/resolve")
def resolve_contract_request(
    request_id: int,
    payload: ResolveContractRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE dbo.ContractRequests
        SET status = ?, admin_response = ?, handled_by = ?, resolved_at = SYSDATETIMEOFFSET()
        WHERE request_id = ?
        """,
        (payload.status, payload.admin_response, int(admin_user["user_id"]), request_id),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy yêu cầu.")
    return {"request_id": request_id, "status": payload.status, "message": "Đã xử lý yêu cầu."}
