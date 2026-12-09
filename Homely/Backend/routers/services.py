"""Services, pricing, resident subscriptions & meter readings router (Admin & User)."""
import calendar
from datetime import date, datetime, timedelta
import hashlib
import math
from fastapi import APIRouter, Depends, HTTPException, Query
from pydantic import BaseModel, Field
from psycopg2.extensions import connection as PgConnection

from core.database import execute, get_db, query_all, query_one

# Note: Services router uses get_current_user & require_admin from core.security
from core.security import get_current_user, require_admin

router = APIRouter(prefix="/api", tags=["Services"])


# ============================================================================
# Schemas
# ============================================================================
class ServiceCreateRequest(BaseModel):
    service_code: str = Field(min_length=2, max_length=30)
    service_name: str = Field(min_length=2, max_length=100)
    category: str = Field(pattern="^(UTILITY|PARKING|AMENITY|OTHER)$")
    service_type: str = Field(default="Option", pattern="^(Fixed|Option)$")
    billing_unit: str = Field(default="Tháng", pattern="^(Ngày|Tháng|Năm)$")
    requires_vehicle_plate: bool = False
    unit: str = Field(min_length=1, max_length=30)
    description: str | None = None
    is_metered: bool = False
    requires_subscription: bool = True
    cho_phep_chon_so_luong: bool = False
    max_slots: int | None = Field(default=None, ge=1)
    unit_price: float = Field(ge=0)
    status: str = Field(default="ACTIVE", pattern="^(ACTIVE|INACTIVE)$")


class ServiceUpdateRequest(BaseModel):
    service_name: str | None = None
    category: str | None = None
    service_type: str | None = Field(default=None, pattern="^(Fixed|Option)$")
    billing_unit: str | None = Field(default=None, pattern="^(Ngày|Tháng|Năm)$")
    requires_vehicle_plate: bool | None = None
    unit: str | None = None
    description: str | None = None
    is_metered: bool | None = None
    requires_subscription: bool | None = None
    cho_phep_chon_so_luong: bool | None = None
    max_slots: int | None = None
    status: str | None = None
    unit_price: float | None = Field(default=None, ge=0)
    confirm_next_month_price: bool = True


class SubscriptionCreateRequest(BaseModel):
    service_id: int
    quantity: int = Field(default=1, ge=1, le=20)
    duration: int = Field(default=1, ge=1, le=365)
    license_plate: str | None = None
    start_at: str | None = None
    start_date: str | None = None
    signature_base64: str | None = None


class RenewSubscriptionRequest(BaseModel):
    start_at: str | None = None
    duration: int = Field(default=1, ge=1, le=365)


class RejectSubscriptionRequest(BaseModel):
    reason: str = Field(min_length=2, max_length=500)


class AssignRoomServiceRequest(BaseModel):
    room_id: int
    service_id: int
    quantity: int = Field(default=1, ge=1, le=20)
    action: str = Field(default="ASSIGN", pattern="^(ASSIGN|REMOVE)$")


class MeterReadingRequest(BaseModel):
    room_id: int
    service_id: int
    billing_cycle_id: int | None = None
    period: str | None = None  # MM/yyyy fallback
    previous_index: float = Field(ge=0)
    current_index: float = Field(ge=0)
    note: str | None = Field(default=None, max_length=300)


def _first_day_next_month() -> date:
    today = date.today()
    return date(today.year + 1, 1, 1) if today.month == 12 else date(today.year, today.month + 1, 1)


def _add_one_month(d: date) -> date:
    y = d.year + (1 if d.month == 12 else 0)
    m = 1 if d.month == 12 else d.month + 1
    day = min(d.day, 28)
    return date(y, m, day)


def _get_latest_price(conn: PgConnection, service_id: int, effective_on: date | None = None) -> float:
    target = effective_on or date.today()
    row = query_one(
        conn,
        "SELECT unit_price FROM ServicePrices WHERE service_id = %s AND effective_from <= %s ORDER BY effective_from DESC, price_id DESC LIMIT 1",
        (service_id, target),
    )
    if not row:
        row = query_one(
            conn,
            "SELECT unit_price FROM ServicePrices WHERE service_id = %s ORDER BY effective_from ASC, price_id ASC LIMIT 1",
            (service_id,),
        )
    return float(row["unit_price"]) if row and row.get("unit_price") is not None else 0.0


def _parse_datetime_flex(raw: str) -> datetime:
    s = raw.strip()
    for fmt in ("%Y-%m-%dT%H:%M:%S", "%Y-%m-%dT%H:%M", "%Y-%m-%d %H:%M:%S", "%Y-%m-%d %H:%M", "%Y-%m-%d", "%d/%m/%Y"):
        try:
            return datetime.strptime(s[:19], fmt)
        except ValueError:
            continue
    raise HTTPException(status_code=400, detail="Định dạng thời gian không hợp lệ (dùng YYYY-MM-DDTHH:MM hoặc YYYY-MM-DD).")


def _add_duration(start_dt: datetime, billing_unit: str, duration: int) -> datetime:
    if billing_unit == "Ngày":
        return start_dt + timedelta(days=duration)
    months = duration * 12 if billing_unit == "Năm" else duration
    m = start_dt.month - 1 + months
    y = start_dt.year + m // 12
    mo = m % 12 + 1
    d = min(start_dt.day, calendar.monthrange(y, mo)[1])
    return start_dt.replace(year=y, month=mo, day=d)


def cleanup_overdue_service_invoices(conn: PgConnection) -> int:
    """Tự động xóa hóa đơn dịch vụ quá hạn (quá ThoiGianBatDau / ThoiGianBatDauGiaHan mà chưa thanh toán)."""
    cur = conn.cursor()
    cur.execute(
        """
        SELECT invoice_id, service_subscription_id, service_action
        FROM Invoices
        WHERE service_subscription_id IS NOT NULL
          AND status IN ('UNPAID', 'OVERDUE')
          AND payment_deadline IS NOT NULL
          AND payment_deadline < NOW()
        """
    )
    rows = cur.fetchall()
    if not rows:
        return 0

    for inv_id, sub_id, action in rows:
        if action == "RENEW_SUB":
            cur.execute(
                """
                UPDATE ServiceSubscriptions
                SET pending_invoice_id = NULL, pending_renew_end_at = NULL, updated_at = NOW()
                WHERE subscription_id = %s
                """,
                (sub_id,),
            )
            cur.execute(
                "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, note) VALUES (%s, 'RENEW_CANCELLED', 'Tự động hủy gia hạn do quá hạn thanh toán')",
                (sub_id,),
            )
        else:
            cur.execute(
                """
                UPDATE ServiceSubscriptions
                SET status = 'CANCELLED', pending_invoice_id = NULL, reject_reason = 'Quá hạn thanh toán trước thời gian bắt đầu', updated_at = NOW()
                WHERE subscription_id = %s AND status = 'PENDING_PAYMENT'
                """,
                (sub_id,),
            )
            cur.execute(
                "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, note) VALUES (%s, 'AUTO_CANCELLED', 'Tự động hủy đăng ký do quá hạn thanh toán')",
                (sub_id,),
            )

        cur.execute("UPDATE Invoices SET paid_payment_id = NULL WHERE invoice_id = %s", (inv_id,))
        cur.execute("DELETE FROM SepayTransactions WHERE payment_id IN (SELECT payment_id FROM PaymentAttempts WHERE invoice_id = %s)", (inv_id,))
        cur.execute("DELETE FROM PaymentAttempts WHERE invoice_id = %s", (inv_id,))
        cur.execute("DELETE FROM InvoiceItems WHERE invoice_id = %s", (inv_id,))
        cur.execute("DELETE FROM Invoices WHERE invoice_id = %s", (inv_id,))

    conn.commit()
    return len(rows)


def generate_alnum_invoice_code(conn: PgConnection) -> str:
    """Sinh mã hóa đơn liền mạch chỉ gồm chữ và số (HDYYYYMMDDXXXX), không dùng dấu '-' hay '_'."""
    prefix = f"HD{date.today().strftime('%Y%m%d')}"
    cur = conn.cursor()
    cur.execute(
        "SELECT invoice_code FROM Invoices WHERE invoice_code LIKE %s ORDER BY invoice_code DESC LIMIT 1",
        (f"{prefix}%",),
    )
    row = cur.fetchone()
    seq = 1
    if row and row[0]:
        tail = str(row[0])[len(prefix):]
        if tail.isdigit():
            seq = int(tail) + 1
    return f"{prefix}{seq:04d}"


def _to_date(val) -> date:
    if isinstance(val, datetime):
        return val.date()
    if isinstance(val, date):
        return val
    return date.fromisoformat(str(val)[:10])


def _add_months(d: date, months: int) -> date:
    m0 = d.month - 1 + months
    y = d.year + m0 // 12
    mo = m0 % 12 + 1
    last_day = calendar.monthrange(y, mo)[1]
    return date(y, mo, min(d.day, last_day))


def ensure_fixed_services_and_monthly_invoices(conn: PgConnection, user_id: int | None = None) -> int:
    """Tự động kích hoạt dịch vụ cố định theo hợp đồng HieuLuc & lập hóa đơn định kỳ mỗi 1 tháng (chống trùng)."""
    c_where = "c.status = 'HieuLuc' AND c.registration_id IS NOT NULL"
    c_params: list = []
    if user_id is not None:
        c_where += " AND c.resident_id = %s"
        c_params.append(int(user_id))

    contracts = query_all(
        conn,
        f"""
        SELECT c.contract_id, c.contract_code, c.resident_id, c.room_id, c.registration_id,
               c.start_date, c.end_date, rm.room_code
        FROM Contracts c
        JOIN Rooms rm ON rm.room_id = c.room_id
        WHERE {c_where}
        """,
        tuple(c_params),
    )
    if not contracts:
        return 0

    fixed_services = query_all(
        conn,
        """
        SELECT service_id, service_name, unit
        FROM Services
        WHERE deleted_at IS NULL
          AND status = 'ACTIVE'
          AND (service_type = 'Fixed' OR requires_subscription = FALSE)
          AND COALESCE(is_metered, FALSE) = FALSE
        """,
    )
    if not fixed_services:
        return 0

    cur = conn.cursor()
    created_invoices = 0
    changed = False
    today = date.today()

    for con in contracts:
        uid = int(con["resident_id"])
        room_id = int(con["room_id"])
        reg_id = int(con["registration_id"])
        c_start = _to_date(con["start_date"])
        c_end = _to_date(con["end_date"])
        room_code = con["room_code"]

        for svc in fixed_services:
            svc_id = int(svc["service_id"])
            svc_name = svc["service_name"]
            svc_unit = svc.get("unit") or "Tháng"

            cur.execute(
                """
                SELECT subscription_id, quantity, start_date
                FROM ServiceSubscriptions
                WHERE service_id = %s AND registration_id = %s AND user_id = %s AND status = 'ACTIVE'
                ORDER BY subscription_id DESC
                LIMIT 1
                """,
                (svc_id, reg_id, uid),
            )
            sub_row = cur.fetchone()

            if sub_row:
                sub_id = int(sub_row[0])
                qty = int(sub_row[1] or 1)
                anchor = _to_date(sub_row[2] or c_start)
            else:
                cur.execute(
                    """
                    INSERT INTO ServiceSubscriptions (
                        service_id, registration_id, user_id, quantity, status,
                        start_date, end_date, duration_value, approved_at
                    )
                    VALUES (%s, %s, %s, 1, 'ACTIVE', %s, %s, 1, NOW())
                    RETURNING subscription_id
                    """,
                    (svc_id, reg_id, uid, c_start, c_end),
                )
                sub_id = int(cur.fetchone()[0])
                qty = 1
                anchor = c_start
                changed = True

            # Kiểm tra từng chu kỳ 1 tháng kể từ ngày hiệu lực hợp đồng / bắt đầu dịch vụ
            limit_end = min(today, c_end)
            month_idx = 1
            while True:
                p_end = _add_months(anchor, month_idx)
                if p_end > limit_end:
                    break
                p_start = _add_months(anchor, month_idx - 1)
                period_tag = f"[FIXED:{sub_id}:{p_start.isoformat()}]"

                cur.execute(
                    """
                    SELECT invoice_id
                    FROM Invoices
                    WHERE service_subscription_id = %s
                      AND service_action = 'FIXED_SUB'
                      AND note LIKE %s
                    LIMIT 1
                    """,
                    (sub_id, f"%{period_tag}%"),
                )
                dup = cur.fetchone()
                if not dup:
                    unit_price = _get_latest_price(conn, svc_id, p_start)
                    if unit_price > 0:
                        total_amt = round(unit_price * qty, 2)
                        b_month = p_start.replace(day=1)
                        cur.execute(
                            "SELECT billing_cycle_id FROM BillingCycles WHERE billing_month = %s",
                            (b_month,),
                        )
                        bc_row = cur.fetchone()
                        if bc_row:
                            cycle_id = int(bc_row[0])
                        else:
                            cur.execute(
                                "INSERT INTO BillingCycles (billing_month, due_date, status) VALUES (%s, %s, 'OPEN') RETURNING billing_cycle_id",
                                (b_month, p_end + timedelta(days=5)),
                            )
                            cycle_id = int(cur.fetchone()[0])

                        inv_code = generate_alnum_invoice_code(conn)

                        note = (
                            f"Hóa đơn dịch vụ cố định {svc_name} (Phòng {room_code}, SL: {qty}, "
                            f"kỳ {p_start.strftime('%d/%m/%Y')} - {p_end.strftime('%d/%m/%Y')}) {period_tag}"
                        )
                        cur.execute(
                            """
                            INSERT INTO Invoices (
                                invoice_code, room_id, registration_id, user_id, billing_cycle_id,
                                invoice_type, status, total_amount, paid_amount, is_demo, due_date,
                                service_subscription_id, service_action, note, created_by
                            )
                            VALUES (%s, %s, %s, %s, %s, 'SERVICE', 'UNPAID', %s, 0, FALSE, %s, %s, 'FIXED_SUB', %s, %s)
                            RETURNING invoice_id
                            """,
                            (inv_code, room_id, reg_id, uid, cycle_id, total_amt, p_end + timedelta(days=5), sub_id, note, uid),
                        )
                        inv_id = int(cur.fetchone()[0])
                        cur.execute(
                            """
                            INSERT INTO InvoiceItems (
                                invoice_id, subscription_id, fee_type, description, quantity, quantity_label, unit_price, unit
                            )
                            VALUES (%s, %s, 'SERVICE', %s, %s, %s, %s, %s)
                            """,
                            (
                                inv_id,
                                sub_id,
                                f"{svc_name} (Cố định {p_start.strftime('%d/%m/%Y')} - {p_end.strftime('%d/%m/%Y')})",
                                float(qty),
                                f"{qty} {svc_unit}",
                                unit_price,
                                svc_unit,
                            ),
                        )
                        created_invoices += 1
                        changed = True
                month_idx += 1

    if changed:
        conn.commit()
    return created_invoices


# ============================================================================
# ADMIN SERVICES
# ============================================================================
@router.get("/admin/services/stats")
def admin_service_stats(_: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT COUNT(*) AS total_services,
               COALESCE(SUM(CASE WHEN requires_subscription = FALSE THEN 1 ELSE 0 END), 0) AS fixed_services,
               COALESCE(SUM(CASE WHEN requires_subscription = TRUE THEN 1 ELSE 0 END), 0) AS optional_services,
               (SELECT COUNT(*) FROM ServiceSubscriptions WHERE status = 'ACTIVE') AS active_subscribers
        FROM Services
        WHERE deleted_at IS NULL AND status = 'ACTIVE'
        """,
    )
    return row or {"total_services": 0, "fixed_services": 0, "optional_services": 0, "active_subscribers": 0}


@router.get("/admin/services")
def admin_list_services(
    type: str | None = None,
    status: str | None = None,
    keyword: str | None = None,
    page: int | None = Query(None, ge=1),
    page_size: int = Query(20, ge=1, le=1000),
    _: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    where = ["s.deleted_at IS NULL"]
    params: list = []
    if type == "OPTIONAL":
        where.append("s.requires_subscription = TRUE")
    elif type == "FIXED":
        where.append("s.requires_subscription = FALSE")
    elif type == "METERED":
        where.append("s.is_metered = TRUE")
    if status and status.upper() in ("ACTIVE", "INACTIVE"):
        where.append("s.status = %s")
        params.append(status.upper())
    if keyword and keyword.strip():
        kw = f"%{keyword.strip()}%"
        where.append("(s.service_name ILIKE %s OR s.service_code ILIKE %s OR s.description ILIKE %s)")
        params.extend([kw, kw, kw])

    where_sql = " AND ".join(where)
    base_select = f"""
        SELECT s.service_id, s.service_code, s.service_name, s.category, s.service_type, s.billing_unit, s.requires_vehicle_plate,
               s.unit, s.description, s.is_metered, s.requires_subscription,
               COALESCE(s.cho_phep_chon_so_luong, FALSE) AS cho_phep_chon_so_luong,
               s.max_slots, s.status,
               COALESCE(p.unit_price, 0) AS unit_price, p.effective_from,
               (SELECT COUNT(*) FROM ServiceSubscriptions sub WHERE sub.service_id = s.service_id AND sub.status = 'ACTIVE') AS subscriber_count
        FROM Services s
        LEFT JOIN LATERAL (
            SELECT unit_price, effective_from
            FROM ServicePrices sp
            WHERE sp.service_id = s.service_id
            ORDER BY sp.effective_from DESC, sp.price_id DESC
            LIMIT 1
        ) p ON TRUE
        WHERE {where_sql}
        ORDER BY s.service_id ASC
    """

    if page is None:
        return query_all(conn, base_select, tuple(params))

    total_row = query_one(conn, f"SELECT COUNT(*) AS cnt FROM Services s WHERE {where_sql}", tuple(params))
    total = int((total_row or {}).get("cnt") or 0)
    offset = (page - 1) * page_size
    items = query_all(
        conn,
        f"{base_select} OFFSET %s LIMIT %s",
        tuple(params + [offset, page_size]),
    )
    return {
        "items": items,
        "total": total,
        "page": page,
        "page_size": page_size,
        "total_pages": max(1, math.ceil(total / page_size)),
    }


@router.post("/admin/services", status_code=201)
def admin_create_service(
    payload: ServiceCreateRequest,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    code = payload.service_code.strip().upper()
    dup = query_one(conn, "SELECT service_id FROM Services WHERE service_code = %s AND deleted_at IS NULL", (code,))
    if dup:
        raise HTTPException(status_code=409, detail="Mã dịch vụ đã tồn tại.")

    req_sub = payload.service_type == "Option"
    req_veh = bool(payload.requires_vehicle_plate or payload.category == "PARKING")
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO Services (
            service_code, service_name, category, service_type, billing_unit, requires_vehicle_plate,
            unit, description, is_metered, requires_subscription, cho_phep_chon_so_luong, max_slots, status
        )
        VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s)
        RETURNING service_id
        """,
        (
            code,
            payload.service_name.strip(),
            payload.category,
            payload.service_type,
            payload.billing_unit,
            req_veh,
            payload.unit.strip(),
            payload.description,
            bool(payload.is_metered),
            req_sub,
            bool(payload.cho_phep_chon_so_luong),
            payload.max_slots,
            payload.status,
        ),
    )
    svc_id = int(cur.fetchone()[0])
    eff = date(date.today().year, date.today().month, 1)
    cur.execute(
        "INSERT INTO ServicePrices (service_id, unit_price, effective_from, created_by) VALUES (%s, %s, %s, %s)",
        (svc_id, payload.unit_price, eff, int(admin_user["user_id"])),
    )
    conn.commit()
    return {"service_id": svc_id, "service_code": code, "message": "Đã tạo dịch vụ thành công."}


@router.put("/admin/services/{service_id}")
def admin_update_service(
    service_id: int,
    payload: ServiceUpdateRequest,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    updates = []
    params = []
    for field in ("service_name", "category", "service_type", "billing_unit", "unit", "description", "status"):
        val = getattr(payload, field)
        if val is not None:
            updates.append(f"{field} = %s")
            params.append(val.strip() if isinstance(val, str) else val)
    if payload.service_type is not None:
        updates.append("requires_subscription = %s")
        params.append(payload.service_type == "Option")
    elif payload.requires_subscription is not None:
        updates.append("requires_subscription = %s")
        params.append(bool(payload.requires_subscription))
    if payload.requires_vehicle_plate is not None:
        updates.append("requires_vehicle_plate = %s")
        params.append(bool(payload.requires_vehicle_plate))
    if payload.is_metered is not None:
        updates.append("is_metered = %s")
        params.append(bool(payload.is_metered))
    if payload.cho_phep_chon_so_luong is not None:
        updates.append("cho_phep_chon_so_luong = %s")
        params.append(bool(payload.cho_phep_chon_so_luong))
    if payload.max_slots is not None:
        updates.append("max_slots = %s")
        params.append(payload.max_slots)

    if updates:
        updates.append("updated_at = NOW()")
        params.append(service_id)
        execute(conn, f"UPDATE Services SET {', '.join(updates)} WHERE service_id = %s AND deleted_at IS NULL", tuple(params), commit=True)

    if payload.unit_price is not None:
        eff = _first_day_next_month() if payload.confirm_next_month_price else date(date.today().year, date.today().month, 1)
        execute(
            conn,
            """
            INSERT INTO ServicePrices (service_id, unit_price, effective_from, created_by)
            VALUES (%s, %s, %s, %s)
            ON CONFLICT (service_id, effective_from) DO UPDATE SET
                unit_price = EXCLUDED.unit_price,
                created_by = EXCLUDED.created_by
            """,
            (service_id, payload.unit_price, eff, int(admin_user["user_id"])),
            commit=True,
        )
    return {"service_id": service_id, "message": "Đã cập nhật dịch vụ thành công."}


@router.patch("/admin/services/{service_id}/toggle-status")
def admin_toggle_service_status(service_id: int, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    row = query_one(conn, "SELECT status FROM Services WHERE service_id = %s AND deleted_at IS NULL", (service_id,))
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy dịch vụ.")
    new_status = "INACTIVE" if row["status"] == "ACTIVE" else "ACTIVE"
    execute(
        conn,
        "UPDATE Services SET status = %s, updated_at = NOW() WHERE service_id = %s",
        (new_status, service_id),
        commit=True,
    )
    return {"service_id": service_id, "status": new_status, "message": f"Đã chuyển trạng thái sang {new_status}."}


@router.delete("/admin/services/{service_id}")
def admin_delete_service(service_id: int, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    affected = execute(
        conn,
        "UPDATE Services SET status = 'INACTIVE', deleted_at = NOW() WHERE service_id = %s AND deleted_at IS NULL",
        (service_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy dịch vụ.")
    return {"message": "Đã xóa / ngừng cung cấp dịch vụ."}


@router.get("/admin/services/{service_id}/subscribers")
def admin_service_subscribers(service_id: int, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    ensure_fixed_services_and_monthly_invoices(conn)
    return query_all(
        conn,
        """
        SELECT sub.subscription_id, sub.user_id, u.full_name, rm.room_code, v.license_plate,
               sub.quantity, COALESCE(sub.duration_value, 1) AS duration_value,
               COALESCE(p.unit_price, 0) AS unit_price,
               COALESCE(inv.total_amount, COALESCE(p.unit_price, 0) * sub.quantity * COALESCE(sub.duration_value, 1)) AS total_amount,
               inv.invoice_code, inv.status AS invoice_status,
               sub.status, sub.start_date, sub.end_date, sub.start_at, sub.end_at, sub.renew_count
        FROM ServiceSubscriptions sub
        JOIN Users u ON u.user_id = sub.user_id
        LEFT JOIN RoomRegistrations reg ON reg.registration_id = sub.registration_id
        LEFT JOIN Rooms rm ON rm.room_id = reg.room_id
        LEFT JOIN Vehicles v ON v.vehicle_id = sub.vehicle_id
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = sub.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        LEFT JOIN LATERAL (
            SELECT invoice_code, status, total_amount
            FROM Invoices i
            WHERE i.service_subscription_id = sub.subscription_id
            ORDER BY i.invoice_id DESC
            LIMIT 1
        ) inv ON TRUE
        WHERE sub.service_id = %s AND sub.status IN ('ACTIVE', 'PENDING', 'PENDING_PAYMENT')
        ORDER BY sub.created_at DESC
        """,
        (service_id,),
    )


@router.get("/admin/services/subscriptions")
def admin_list_subscriptions(
    status: str | None = None,
    service_id: int | None = None,
    _: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    where = ["1=1"]
    params: list = []
    if status and status.upper() != "ALL":
        where.append("sub.status = %s")
        params.append(status.upper())
    if service_id is not None and service_id > 0:
        where.append("sub.service_id = %s")
        params.append(service_id)

    return query_all(
        conn,
        f"""
        SELECT sub.subscription_id, sub.service_id, s.service_code, s.service_name, s.unit,
               sub.user_id, u.full_name, u.email, rm.room_id, rm.room_code, v.license_plate,
               sub.quantity, sub.status, sub.start_date, sub.end_date, sub.renew_count, sub.reject_reason, sub.requested_at
        FROM ServiceSubscriptions sub
        JOIN Services s ON s.service_id = sub.service_id
        JOIN Users u ON u.user_id = sub.user_id
        LEFT JOIN RoomRegistrations reg ON reg.registration_id = sub.registration_id
        LEFT JOIN Rooms rm ON rm.room_id = reg.room_id
        LEFT JOIN Vehicles v ON v.vehicle_id = sub.vehicle_id
        WHERE {' AND '.join(where)}
        ORDER BY CASE WHEN sub.status = 'PENDING' THEN 0 ELSE 1 END, sub.created_at DESC
        """,
        tuple(params),
    )


@router.post("/admin/services/subscriptions/{subscription_id}/approve")
def admin_approve_subscription(
    subscription_id: int,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE ServiceSubscriptions
        SET status = 'ACTIVE', approved_by = %s, approved_at = NOW(), updated_at = NOW()
        WHERE subscription_id = %s AND status = 'PENDING'
        """,
        (int(admin_user["user_id"]), subscription_id),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy đăng ký dịch vụ đang chờ duyệt.")
    execute(
        conn,
        "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (%s, 'APPROVED', %s, 'Admin duyệt đăng ký dịch vụ')",
        (subscription_id, int(admin_user["user_id"])),
        commit=True,
    )
    return {"subscription_id": subscription_id, "status": "ACTIVE", "message": "Đã duyệt đăng ký dịch vụ."}


@router.post("/admin/services/subscriptions/{subscription_id}/reject")
def admin_reject_subscription(
    subscription_id: int,
    payload: RejectSubscriptionRequest,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE ServiceSubscriptions
        SET status = 'REJECTED', reject_reason = %s, approved_by = %s, approved_at = NOW(), updated_at = NOW()
        WHERE subscription_id = %s AND status = 'PENDING'
        """,
        (payload.reason.strip(), int(admin_user["user_id"]), subscription_id),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy đăng ký đang chờ duyệt.")
    execute(
        conn,
        "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (%s, 'REJECTED', %s, %s)",
        (subscription_id, int(admin_user["user_id"]), payload.reason.strip()),
        commit=True,
    )
    return {"subscription_id": subscription_id, "status": "REJECTED", "message": "Đã từ chối đăng ký dịch vụ."}


@router.post("/admin/services/subscriptions/assign")
def admin_assign_room_service(
    payload: AssignRoomServiceRequest,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    reg = query_one(
        conn,
        "SELECT registration_id, user_id FROM RoomRegistrations WHERE room_id = %s AND status = 'ACTIVE' ORDER BY registration_id DESC LIMIT 1",
        (payload.room_id,),
    )
    if not reg:
        raise HTTPException(status_code=400, detail="Căn hộ này hiện chưa có cư dân đang cư trú (ACTIVE).")

    if payload.action == "REMOVE":
        affected = execute(
            conn,
            """
            UPDATE ServiceSubscriptions
            SET status = 'CANCELLED', cancelled_at = NOW(), updated_at = NOW()
            WHERE service_id = %s AND registration_id = %s AND status IN ('ACTIVE', 'PENDING')
            """,
            (payload.service_id, reg["registration_id"]),
            commit=True,
        )
        if not affected:
            raise HTTPException(status_code=404, detail="Phòng này không sử dụng dịch vụ đã chọn.")
        return {"message": "Đã gỡ dịch vụ khỏi căn hộ."}

    existing = query_one(
        conn,
        "SELECT subscription_id FROM ServiceSubscriptions WHERE service_id = %s AND registration_id = %s AND status IN ('ACTIVE', 'PENDING')",
        (payload.service_id, reg["registration_id"]),
    )
    if existing:
        raise HTTPException(status_code=409, detail="Căn hộ đang sử dụng hoặc chờ duyệt dịch vụ này.")

    start_d = date.today()
    end_d = _add_one_month(start_d)
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO ServiceSubscriptions (service_id, registration_id, user_id, quantity, status, start_date, end_date, approved_by, approved_at)
        VALUES (%s, %s, %s, %s, 'ACTIVE', %s, %s, %s, NOW())
        RETURNING subscription_id
        """,
        (payload.service_id, reg["registration_id"], reg["user_id"], payload.quantity, start_d, end_d, int(admin_user["user_id"])),
    )
    sub_id = int(cur.fetchone()[0])
    cur.close()
    conn.commit()
    return {"subscription_id": sub_id, "message": "Đã gán dịch vụ cho căn hộ thành công."}


@router.get("/admin/services/meter-readings")
def admin_list_meter_readings(
    room_id: int | None = None,
    service_id: int | None = None,
    billing_cycle_id: int | None = None,
    _: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    where = ["1=1"]
    params: list = []
    if room_id:
        where.append("mr.room_id = %s")
        params.append(room_id)
    if service_id:
        where.append("mr.service_id = %s")
        params.append(service_id)
    if billing_cycle_id:
        where.append("mr.billing_cycle_id = %s")
        params.append(billing_cycle_id)

    items = query_all(
        conn,
        f"""
        SELECT mr.reading_id, mr.room_id, r.room_code, mr.service_id, s.service_code, s.service_name, s.unit,
               mr.billing_cycle_id, TO_CHAR(bc.billing_month, 'MM/YYYY') AS period_label,
               mr.previous_index, mr.current_index, mr.usage_amount,
               COALESCE(mr.total_amount, mr.usage_amount * COALESCE(p.unit_price, 0)) AS total_amount,
               mr.note, u.full_name AS recorded_by_name, mr.created_at
        FROM MeterReadings mr
        JOIN Rooms r ON r.room_id = mr.room_id
        JOIN Services s ON s.service_id = mr.service_id
        JOIN BillingCycles bc ON bc.billing_cycle_id = mr.billing_cycle_id
        LEFT JOIN Users u ON u.user_id = mr.recorded_by
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        WHERE {' AND '.join(where)}
        ORDER BY bc.billing_month DESC, r.room_code ASC, s.service_id ASC
        """,
        tuple(params),
    )
    rooms = query_all(conn, "SELECT room_id, room_code, status, current_occupants FROM Rooms WHERE deleted_at IS NULL AND current_occupants > 0 ORDER BY room_code ASC")
    metered_services = query_all(
        conn,
        """
        SELECT s.service_id, s.service_code, s.service_name, s.unit, COALESCE(p.unit_price, 0) AS unit_price
        FROM Services s
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id AND sp.effective_from <= CURRENT_DATE
            ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        WHERE s.deleted_at IS NULL AND s.is_metered = TRUE
        ORDER BY s.service_id ASC
        """,
    )
    cycles = query_all(
        conn,
        "SELECT billing_cycle_id, TO_CHAR(billing_month, 'MM/YYYY') AS period_label, billing_month, status FROM BillingCycles ORDER BY billing_month DESC",
    )
    return {"items": items, "rooms": rooms, "metered_services": metered_services, "billing_cycles": cycles}


@router.post("/admin/services/meter-readings", status_code=201)
def record_meter_reading(
    payload: MeterReadingRequest,
    admin_user: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    if payload.current_index < payload.previous_index:
        raise HTTPException(status_code=400, detail="Chỉ số mới phải lớn hơn hoặc bằng chỉ số cũ.")

    cycle_id = payload.billing_cycle_id
    if not cycle_id and payload.period:
        parts = payload.period.strip().split("/")
        if len(parts) != 2:
            raise HTTPException(status_code=400, detail="Kỳ ghi phải có định dạng MM/yyyy (VD: 11/2026).")
        month_date = date(int(parts[1]), int(parts[0]), 1)
        cyc = query_one(conn, "SELECT billing_cycle_id FROM BillingCycles WHERE billing_month = %s", (month_date,))
        if cyc:
            cycle_id = int(cyc["billing_cycle_id"])
        else:
            due = date(month_date.year + (1 if month_date.month == 12 else 0), 1 if month_date.month == 12 else month_date.month + 1, 15)
            cur_c = conn.cursor()
            cur_c.execute(
                "INSERT INTO BillingCycles (billing_month, due_date, status) VALUES (%s, %s, 'OPEN') RETURNING billing_cycle_id",
                (month_date, due),
            )
            cycle_id = int(cur_c.fetchone()[0])
            cur_c.close()

    if not cycle_id:
        raise HTTPException(status_code=400, detail="Vui lòng chọn kỳ ghi chỉ số.")

    room_row = query_one(conn, "SELECT room_id, current_occupants FROM Rooms WHERE room_id = %s AND deleted_at IS NULL", (payload.room_id,))
    if not room_row or int(room_row.get("current_occupants") or 0) <= 0:
        raise HTTPException(status_code=400, detail="Chỉ ghi chỉ số điện/nước cho phòng đang có người ở (SoNguoiHienTai > 0).")

    cyc_row = query_one(conn, "SELECT billing_month FROM BillingCycles WHERE billing_cycle_id = %s", (cycle_id,))
    eff_month = cyc_row["billing_month"] if cyc_row and cyc_row.get("billing_month") else date.today()
    if isinstance(eff_month, str):
        eff_month = date.fromisoformat(eff_month[:10])

    usage = round(payload.current_index - payload.previous_index, 2)
    unit_price = _get_latest_price(conn, payload.service_id, eff_month)
    total_amount = round(usage * unit_price, 2)

    execute(
        conn,
        """
        INSERT INTO MeterReadings (room_id, service_id, billing_cycle_id, previous_index, current_index, total_amount, note, recorded_by)
        VALUES (%s, %s, %s, %s, %s, %s, %s, %s)
        ON CONFLICT (room_id, service_id, billing_cycle_id)
        DO UPDATE SET
            previous_index = EXCLUDED.previous_index,
            current_index = EXCLUDED.current_index,
            total_amount = EXCLUDED.total_amount,
            note = EXCLUDED.note,
            recorded_by = EXCLUDED.recorded_by
        """,
        (
            payload.room_id, payload.service_id, cycle_id,
            payload.previous_index, payload.current_index, total_amount, payload.note, int(admin_user["user_id"]),
        ),
        commit=True,
    )
    return {"message": f"Đã ghi nhận chỉ số thành công (Sản lượng: {usage:g}, Thành tiền: {total_amount:,.0f}đ).", "usage_amount": usage, "total_amount": total_amount}


# ============================================================================
# USER SERVICES
# ============================================================================
def _get_user_active_contract(conn: PgConnection, uid: int) -> dict | None:
    """Trả về hợp đồng HieuLuc còn thời hạn của cư dân (nếu có)."""
    return query_one(
        conn,
        """
        SELECT contract_id, room_id, registration_id, start_date, end_date, status
        FROM Contracts
        WHERE resident_id = %s
          AND status = 'HieuLuc'
          AND end_date >= CURRENT_DATE
        ORDER BY contract_id DESC
        LIMIT 1
        """,
        (uid,),
    )


@router.get("/user/services/stats")
def user_service_stats(current_user: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    uid = int(current_user["user_id"])
    active_contract = _get_user_active_contract(conn, uid)
    if not active_contract:
        return {
            "has_active_contract": False,
            "message": "Bạn chưa có phòng (chưa có hợp đồng có hiệu lực).",
            "total_subscriptions": 0,
            "active_count": 0,
            "pending_count": 0,
            "monthly_cost": 0.0,
            "expiring_count": 0,
            "active_summary": "Chưa có hợp đồng hiệu lực",
            "pending_summary": "Không có yêu cầu chờ",
            "expiring_summary": "Chưa có dịch vụ sắp hết hạn",
        }

    subs = query_all(
        conn,
        """
        SELECT sub.status, sub.quantity, sub.end_date, COALESCE(p.unit_price, 0) AS unit_price
        FROM ServiceSubscriptions sub
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = sub.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        WHERE sub.user_id = %s
        """,
        (uid,),
    )
    fixed = query_all(
        conn,
        """
        SELECT s.service_id, s.is_metered, COALESCE(p.unit_price, 0) AS unit_price
        FROM Services s
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        WHERE s.deleted_at IS NULL AND s.status = 'ACTIVE' AND s.requires_subscription = FALSE
        """,
    )
    today = date.today()
    soon_cutoff = today + timedelta(days=30)
    active_opt = [s for s in subs if s["status"] == "ACTIVE"]
    pending_opt = [s for s in subs if s["status"] in ("PENDING", "PENDING_PAYMENT")]
    expiring = [
        s for s in active_opt
        if s.get("end_date") and date.fromisoformat(str(s["end_date"])[:10]) <= soon_cutoff
    ]
    opt_cost = sum(float(s["unit_price"] or 0) * int(s["quantity"] or 1) for s in active_opt)
    fixed_cost = sum(float(f["unit_price"] or 0) for f in fixed if not f["is_metered"])

    return {
        "has_active_contract": True,
        "message": None,
        "total_subscriptions": len(subs) + len(fixed),
        "active_count": len(active_opt) + len(fixed),
        "pending_count": len(pending_opt),
        "monthly_cost": round(opt_cost + fixed_cost, 2),
        "expiring_count": len(expiring),
        "active_summary": f"{len(fixed)} cố định + {len(active_opt)} tùy chọn",
        "pending_summary": "Đang chờ duyệt / thanh toán" if pending_opt else "Không có yêu cầu chờ",
        "expiring_summary": "Trong 30 ngày tới" if expiring else "Chưa có dịch vụ sắp hết hạn",
    }


@router.get("/user/services/available")
def user_available_services(current_user: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    cleanup_overdue_service_invoices(conn)
    uid = int(current_user["user_id"])
    active_contract = _get_user_active_contract(conn, uid)
    if not active_contract:
        return {
            "has_active_contract": False,
            "message": "Bạn chưa có phòng (chưa có hợp đồng có hiệu lực).",
            "items": [],
        }

    items = query_all(
        conn,
        """
        SELECT s.service_id, s.service_code, s.service_name, s.category, s.service_type, s.billing_unit, s.requires_vehicle_plate,
               s.unit, s.description, s.is_metered, s.requires_subscription,
               COALESCE(s.cho_phep_chon_so_luong, FALSE) AS cho_phep_chon_so_luong,
               s.status,
               COALESCE(p.unit_price, 0) AS unit_price,
               CASE WHEN s.max_slots IS NULL THEN 999
                    ELSE CASE WHEN s.max_slots - COALESCE(act.cnt, 0) < 0 THEN 0 ELSE s.max_slots - COALESCE(act.cnt, 0) END
               END AS available_slots,
               CASE WHEN EXISTS (
                   SELECT 1 FROM ServiceSubscriptions my
                   WHERE my.service_id = s.service_id AND my.user_id = %s AND my.status IN ('ACTIVE', 'PENDING', 'PENDING_PAYMENT')
               ) THEN 1 ELSE 0 END AS is_subscribed
        FROM Services s
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id AND sp.effective_from <= CURRENT_DATE
            ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        LEFT JOIN LATERAL (
            SELECT COUNT(*) AS cnt FROM ServiceSubscriptions sub
            WHERE sub.service_id = s.service_id AND sub.status = 'ACTIVE'
        ) act ON TRUE
        WHERE s.deleted_at IS NULL AND s.status = 'ACTIVE'
        ORDER BY s.service_id ASC
        """,
        (uid,),
    )
    return {
        "has_active_contract": True,
        "message": None,
        "items": items,
    }


@router.get("/user/services/subscriptions")
def user_list_subscriptions(
    status: str | None = None,
    keyword: str | None = None,
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    uid = int(current_user["user_id"])
    active_contract = _get_user_active_contract(conn, uid)
    if not active_contract:
        return []

    ensure_fixed_services_and_monthly_invoices(conn, uid)
    where = ["sub.user_id = %s"]
    params: list = [uid]
    if status and status.upper() != "ALL":
        where.append("sub.status = %s")
        params.append(status.upper())
    if keyword and keyword.strip():
        kw = f"%{keyword.strip()}%"
        where.append("(s.service_name ILIKE %s OR s.service_code ILIKE %s)")
        params.extend([kw, kw])

    optional_rows = query_all(
        conn,
        f"""
        SELECT sub.subscription_id, sub.service_id, s.service_code, s.service_name, s.category, s.service_type, s.billing_unit, s.requires_vehicle_plate, s.unit, s.description,
               COALESCE(p.unit_price, 0) AS unit_price, sub.quantity, COALESCE(sub.duration_value, 1) AS duration_value,
               COALESCE(inv.total_amount, COALESCE(p.unit_price, 0) * sub.quantity * COALESCE(sub.duration_value, 1)) AS total_amount,
               inv.invoice_code, inv.status AS invoice_status,
               sub.status, sub.start_date, sub.end_date, sub.start_at, sub.end_at, sub.renew_count, sub.reject_reason, sub.requested_at, v.license_plate,
               CASE WHEN s.service_type = 'Fixed' OR s.requires_subscription = FALSE THEN TRUE ELSE FALSE END AS is_fixed,
               CASE WHEN sub.status IN ('PENDING', 'PENDING_PAYMENT', 'ACTIVE') AND NOT (s.service_type = 'Fixed' OR s.requires_subscription = FALSE) THEN TRUE ELSE FALSE END AS can_cancel
        FROM ServiceSubscriptions sub
        JOIN Services s ON s.service_id = sub.service_id
        LEFT JOIN Vehicles v ON v.vehicle_id = sub.vehicle_id
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        LEFT JOIN LATERAL (
            SELECT invoice_code, status, total_amount
            FROM Invoices i
            WHERE i.service_subscription_id = sub.subscription_id
            ORDER BY i.invoice_id DESC LIMIT 1
        ) inv ON TRUE
        WHERE {' AND '.join(where)}
        ORDER BY sub.created_at DESC
        """,
        tuple(params),
    )

    # Bổ sung các dịch vụ cố định/bắt buộc theo ngày bắt đầu hợp đồng HieuLuc (nếu chưa có bản ghi ServiceSubscriptions)
    if not status or status.upper() in ("ALL", "ACTIVE"):
        c_start = str(active_contract["start_date"])[:10]
        c_end = str(active_contract["end_date"])[:10] if active_contract.get("end_date") else None
        fixed_where = [
            "s.deleted_at IS NULL",
            "s.status = 'ACTIVE'",
            "s.requires_subscription = FALSE",
            "NOT EXISTS (SELECT 1 FROM ServiceSubscriptions ex WHERE ex.service_id = s.service_id AND ex.user_id = %s AND ex.status = 'ACTIVE')",
        ]
        fixed_params: list = [c_start, c_end, uid]
        if keyword and keyword.strip():
            kw = f"%{keyword.strip()}%"
            fixed_where.append("(s.service_name ILIKE %s OR s.service_code ILIKE %s)")
            fixed_params.extend([kw, kw])
        fixed_rows = query_all(
            conn,
            f"""
            SELECT 0::BIGINT AS subscription_id, s.service_id, s.service_code, s.service_name, s.category, s.service_type, s.billing_unit, s.requires_vehicle_plate, s.unit, s.description,
                   COALESCE(p.unit_price, 0) AS unit_price, 1 AS quantity, 1 AS duration_value, COALESCE(p.unit_price, 0) AS total_amount,
                   NULL AS invoice_code, NULL AS invoice_status, 'ACTIVE' AS status,
                   %s AS start_date, %s AS end_date, NULL AS start_at, NULL AS end_at, 0 AS renew_count, NULL AS reject_reason,
                   NULL AS requested_at, NULL AS license_plate,
                   TRUE AS is_fixed, FALSE AS can_cancel
            FROM Services s
            LEFT JOIN LATERAL (
                SELECT unit_price, effective_from FROM ServicePrices sp
                WHERE sp.service_id = s.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
            ) p ON TRUE
            WHERE {' AND '.join(fixed_where)}
            ORDER BY s.service_id ASC
            """,
            tuple(fixed_params),
        )
        return optional_rows + fixed_rows
    return optional_rows


@router.post("/user/services/subscriptions", status_code=201)
def user_create_subscription(
    payload: SubscriptionCreateRequest,
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    uid = int(current_user["user_id"])
    active_contract = _get_user_active_contract(conn, uid)
    if not active_contract:
        raise HTTPException(status_code=403, detail="Bạn chưa có phòng (chưa có hợp đồng có hiệu lực) để đăng ký dịch vụ.")
    reg = query_one(
        conn,
        "SELECT registration_id, room_id FROM RoomRegistrations WHERE user_id = %s AND status = 'ACTIVE' ORDER BY registration_id DESC LIMIT 1",
        (uid,),
    )
    if not reg:
        raise HTTPException(status_code=403, detail="Bạn chưa có phòng đang ở (ACTIVE) để đăng ký dịch vụ.")

    svc = query_one(
        conn,
        "SELECT service_id, service_name, category, service_type, billing_unit, requires_vehicle_plate, requires_subscription, COALESCE(cho_phep_chon_so_luong, FALSE) AS cho_phep_chon_so_luong, status FROM Services WHERE service_id = %s AND deleted_at IS NULL",
        (payload.service_id,),
    )
    if not svc or svc["status"] != "ACTIVE":
        raise HTTPException(status_code=404, detail="Dịch vụ không tồn tại hoặc đang ngừng cung cấp.")
    if svc["service_type"] == "Fixed" or not svc["requires_subscription"]:
        raise HTTPException(status_code=400, detail="Đây là dịch vụ cố định đã tự động áp dụng cho căn hộ.")

    dup = query_one(
        conn,
        "SELECT subscription_id FROM ServiceSubscriptions WHERE user_id = %s AND service_id = %s AND status IN ('ACTIVE', 'PENDING', 'PENDING_PAYMENT')",
        (uid, payload.service_id),
    )
    if dup:
        raise HTTPException(status_code=409, detail="Bạn đã đăng ký hoặc đang chờ thanh toán dịch vụ này rồi.")

    needs_plate = bool(svc.get("requires_vehicle_plate")) or svc["category"] == "PARKING"
    has_plate = bool(payload.license_plate and payload.license_plate.strip())
    if needs_plate and not has_plate:
        raise HTTPException(status_code=400, detail="Dịch vụ gửi xe yêu cầu nhập biển số xe.")
    if not needs_plate and has_plate:
        raise HTTPException(status_code=400, detail="Dịch vụ này không yêu cầu biển số xe.")

    vehicle_id = None
    if needs_plate and has_plate:
        plate = payload.license_plate.strip().upper()
        veh = query_one(conn, "SELECT vehicle_id FROM Vehicles WHERE license_plate = %s", (plate,))
        if veh:
            vehicle_id = veh["vehicle_id"]
        else:
            cur_v = conn.cursor()
            cur_v.execute(
                "INSERT INTO Vehicles (user_id, license_plate, vehicle_type, status) VALUES (%s, %s, 'MOTORBIKE', 'ACTIVE') RETURNING vehicle_id",
                (uid, plate),
            )
            vehicle_id = int(cur_v.fetchone()[0])
            cur_v.close()

    sig_id = None
    if payload.signature_base64:
        sig_hash = hashlib.sha256(payload.signature_base64.encode("utf-8")).hexdigest()
        cur_s = conn.cursor()
        cur_s.execute(
            "INSERT INTO DigitalSignatures (user_id, purpose, signature_base64, signature_hash) VALUES (%s, 'SERVICE_SUBSCRIPTION', %s, %s) RETURNING signature_id",
            (uid, payload.signature_base64, sig_hash),
        )
        sig_id = int(cur_s.fetchone()[0])
        cur_s.close()

    raw_start = payload.start_at or payload.start_date
    start_dt = _parse_datetime_flex(raw_start) if raw_start else (datetime.now() + timedelta(days=1)).replace(microsecond=0)
    b_unit = svc.get("billing_unit") or "Tháng"
    end_dt = _add_duration(start_dt, b_unit, payload.duration)
    unit_price = _get_latest_price(conn, payload.service_id, start_dt.date())
    qty = int(payload.quantity) if bool(svc.get("cho_phep_chon_so_luong")) else 1
    total_amount = round(payload.duration * unit_price * qty, 2)

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO ServiceSubscriptions (
            service_id, registration_id, user_id, vehicle_id, quantity, status,
            start_date, end_date, start_at, end_at, duration_value, signature_id
        )
        VALUES (%s, %s, %s, %s, %s, 'PENDING_PAYMENT', %s, %s, %s, %s, %s, %s)
        RETURNING subscription_id
        """,
        (payload.service_id, reg["registration_id"], uid, vehicle_id, qty, start_dt.date(), end_dt.date(), start_dt, end_dt, payload.duration, sig_id),
    )
    sub_id = int(cur.fetchone()[0])

    # Tạo hóa đơn dịch vụ (ChuaThanhToan) với HanThanhToan trước ThoiGianBatDau
    b_month = start_dt.date().replace(day=1)
    cur.execute("SELECT billing_cycle_id FROM BillingCycles WHERE billing_month = %s", (b_month,))
    bc_row = cur.fetchone()
    if bc_row:
        cycle_id = int(bc_row[0])
    else:
        cur.execute(
            "INSERT INTO BillingCycles (billing_month, due_date, status) VALUES (%s, %s, 'OPEN') RETURNING billing_cycle_id",
            (b_month, start_dt.date()),
        )
        cycle_id = int(cur.fetchone()[0])

    inv_code = generate_alnum_invoice_code(conn)
    cur.execute(
        """
        INSERT INTO Invoices (
            invoice_code, room_id, registration_id, user_id, billing_cycle_id,
            invoice_type, status, total_amount, paid_amount, is_demo, due_date, payment_deadline,
            service_subscription_id, service_action, note, created_by
        )
        VALUES (%s, %s, %s, %s, %s, 'SERVICE', 'UNPAID', %s, 0, FALSE, %s, %s, %s, 'NEW_SUB', %s, %s)
        RETURNING invoice_id
        """,
        (
            inv_code, reg["room_id"], reg["registration_id"], uid, cycle_id,
            total_amount, start_dt.date(), start_dt, sub_id,
            f"Hóa đơn đăng ký dịch vụ {svc['service_name']} (SL: {qty}, {payload.duration} {b_unit}: {start_dt.strftime('%d/%m/%Y')} - {end_dt.strftime('%d/%m/%Y')})", uid,
        ),
    )
    inv_id = int(cur.fetchone()[0])
    cur.execute(
        """
        INSERT INTO InvoiceItems (invoice_id, subscription_id, fee_type, description, quantity, quantity_label, unit_price, unit)
        VALUES (%s, %s, 'SERVICE', %s, %s, %s, %s, %s)
        """,
        (inv_id, sub_id, f"{svc['service_name']} ({payload.duration} {b_unit})", float(payload.duration * qty), f"{payload.duration} {b_unit}", unit_price, b_unit),
    )
    cur.execute("UPDATE ServiceSubscriptions SET pending_invoice_id = %s WHERE subscription_id = %s", (inv_id, sub_id))
    cur.execute(
        "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (%s, 'REGISTERED', %s, 'Cư dân đăng ký dịch vụ (Chờ thanh toán)')",
        (sub_id, uid),
    )
    cur.close()
    conn.commit()
    return {
        "subscription_id": sub_id,
        "invoice_id": inv_id,
        "invoice_code": inv_code,
        "total_amount": total_amount,
        "start_at": start_dt.isoformat(),
        "end_at": end_dt.isoformat(),
        "payment_deadline": start_dt.isoformat(),
        "status": "PENDING_PAYMENT",
        "message": f"Đã tạo đăng ký dịch vụ (Chờ thanh toán). Vui lòng thanh toán hóa đơn {inv_code} trước {start_dt.strftime('%d/%m/%Y %H:%M')}.",
    }


@router.post("/user/services/subscriptions/{subscription_id}/renew")
def user_renew_subscription(
    subscription_id: int,
    payload: RenewSubscriptionRequest | None = None,
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    uid = int(current_user["user_id"])
    if not _get_user_active_contract(conn, uid):
        raise HTTPException(status_code=403, detail="Bạn chưa có phòng (chưa có hợp đồng có hiệu lực) để gia hạn dịch vụ.")
    row = query_one(
        conn,
        """
        SELECT sub.subscription_id, sub.service_id, sub.registration_id, sub.quantity, sub.end_date, sub.end_at, sub.status,
               sub.pending_invoice_id, rr.room_id, s.service_name, s.billing_unit
        FROM ServiceSubscriptions sub
        JOIN RoomRegistrations rr ON rr.registration_id = sub.registration_id
        JOIN Services s ON s.service_id = sub.service_id
        WHERE sub.subscription_id = %s AND sub.user_id = %s
        """,
        (subscription_id, uid),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy đăng ký dịch vụ.")
    if row["status"] != "ACTIVE":
        raise HTTPException(status_code=400, detail="Chỉ gia hạn được dịch vụ đang sử dụng (ACTIVE).")
    if row.get("pending_invoice_id"):
        raise HTTPException(status_code=409, detail="Dịch vụ này đang có hóa đơn gia hạn chưa thanh toán.")

    raw_end = row.get("end_at")
    if isinstance(raw_end, datetime):
        cur_end = raw_end
    elif raw_end:
        cur_end = _parse_datetime_flex(str(raw_end))
    else:
        cur_end = datetime.combine(date.fromisoformat(str(row["end_date"])[:10]), datetime.min.time())
    renew_start = _parse_datetime_flex(payload.start_at) if (payload and payload.start_at) else cur_end
    if renew_start < cur_end:
        raise HTTPException(status_code=400, detail="Thời gian bắt đầu gia hạn phải lớn hơn hoặc bằng thời gian kết thúc hiện tại.")

    duration = payload.duration if payload else 1
    b_unit = row.get("billing_unit") or "Tháng"
    new_end = _add_duration(renew_start, b_unit, duration)
    unit_price = _get_latest_price(conn, int(row["service_id"]), renew_start.date())
    total_amount = round(duration * unit_price * int(row["quantity"]), 2)

    b_month = renew_start.date().replace(day=1)
    cur = conn.cursor()
    cur.execute("SELECT billing_cycle_id FROM BillingCycles WHERE billing_month = %s", (b_month,))
    bc_row = cur.fetchone()
    if bc_row:
        cycle_id = int(bc_row[0])
    else:
        cur.execute(
            "INSERT INTO BillingCycles (billing_month, due_date, status) VALUES (%s, %s, 'OPEN') RETURNING billing_cycle_id",
            (b_month, renew_start.date()),
        )
        cycle_id = int(cur.fetchone()[0])

    inv_code = generate_alnum_invoice_code(conn)
    cur.execute(
        """
        INSERT INTO Invoices (
            invoice_code, room_id, registration_id, user_id, billing_cycle_id,
            invoice_type, status, total_amount, paid_amount, is_demo, due_date, payment_deadline,
            service_subscription_id, service_action, note, created_by
        )
        VALUES (%s, %s, %s, %s, %s, 'SERVICE', 'UNPAID', %s, 0, FALSE, %s, %s, %s, 'RENEW_SUB', %s, %s)
        RETURNING invoice_id
        """,
        (
            inv_code, row["room_id"], row["registration_id"], uid, cycle_id,
            total_amount, renew_start.date(), renew_start, subscription_id,
            f"Hóa đơn gia hạn dịch vụ {row['service_name']} ({duration} {b_unit})", uid,
        ),
    )
    inv_id = int(cur.fetchone()[0])
    cur.execute(
        """
        INSERT INTO InvoiceItems (invoice_id, subscription_id, fee_type, description, quantity, quantity_label, unit_price, unit)
        VALUES (%s, %s, 'SERVICE', %s, %s, %s, %s, %s)
        """,
        (inv_id, subscription_id, f"Gia hạn {row['service_name']} ({duration} {b_unit})", float(duration * int(row["quantity"])), f"{duration} {b_unit}", unit_price, b_unit),
    )
    cur.execute(
        "UPDATE ServiceSubscriptions SET pending_invoice_id = %s, pending_renew_end_at = %s, updated_at = NOW() WHERE subscription_id = %s",
        (inv_id, new_end, subscription_id),
    )
    cur.execute(
        "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, old_end_date, new_end_date, actor_id, note) VALUES (%s, 'RENEW_PENDING', %s, %s, %s, 'Tạo hóa đơn gia hạn dịch vụ (Chờ thanh toán)')",
        (subscription_id, cur_end.date(), new_end.date(), uid),
    )
    cur.close()
    conn.commit()
    return {
        "subscription_id": subscription_id,
        "invoice_id": inv_id,
        "invoice_code": inv_code,
        "total_amount": total_amount,
        "payment_deadline": renew_start.isoformat(),
        "pending_renew_end_at": new_end.isoformat(),
        "message": f"Đã tạo hóa đơn gia hạn {inv_code}. Thời hạn sẽ được cộng dồn sau khi thanh toán trước {renew_start.strftime('%d/%m/%Y %H:%M')}.",
    }


@router.post("/user/services/subscriptions/{subscription_id}/cancel")
def user_cancel_subscription(
    subscription_id: int,
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    if subscription_id <= 0:
        raise HTTPException(status_code=400, detail="Không thể hủy dịch vụ cố định bắt buộc của tòa nhà.")

    uid = int(current_user["user_id"])
    row = query_one(
        conn,
        """
        SELECT sub.subscription_id, s.requires_subscription
        FROM ServiceSubscriptions sub
        JOIN Services s ON s.service_id = sub.service_id
        WHERE sub.subscription_id = %s AND sub.user_id = %s AND sub.status IN ('PENDING', 'ACTIVE')
        """,
        (subscription_id, uid),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy đăng ký dịch vụ để hủy.")
    if not row["requires_subscription"]:
        raise HTTPException(status_code=400, detail="Dịch vụ bắt buộc/cố định của tòa nhà không thể tự hủy.")

    execute(
        conn,
        """
        UPDATE ServiceSubscriptions
        SET status = 'CANCELLED', cancelled_at = NOW(), updated_at = NOW()
        WHERE subscription_id = %s
        """,
        (subscription_id,),
        commit=True,
    )
    execute(
        conn,
        "INSERT INTO ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (%s, 'CANCELLED', %s, 'Cư dân hủy dịch vụ')",
        (subscription_id, uid),
        commit=True,
    )
    return {"subscription_id": subscription_id, "status": "CANCELLED", "message": "Đã hủy dịch vụ thành công."}


@router.get("/user/services/meter-readings")
def user_meter_readings(current_user: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    uid = int(current_user["user_id"])
    reg = query_one(
        conn,
        "SELECT room_id FROM RoomRegistrations WHERE user_id = %s AND status = 'ACTIVE' ORDER BY registration_id DESC LIMIT 1",
        (uid,),
    )
    if not reg:
        return []
    return query_all(
        conn,
        """
        SELECT mr.reading_id, r.room_code, s.service_code, s.service_name, s.unit,
               TO_CHAR(bc.billing_month, 'MM/YYYY') AS period_label,
               mr.previous_index, mr.current_index, mr.usage_amount,
               COALESCE(p.unit_price, 0) AS unit_price,
               COALESCE(mr.total_amount, mr.usage_amount * COALESCE(p.unit_price, 0)) AS total_amount,
               mr.note, mr.created_at
        FROM MeterReadings mr
        JOIN Rooms r ON r.room_id = mr.room_id
        JOIN Services s ON s.service_id = mr.service_id
        JOIN BillingCycles bc ON bc.billing_cycle_id = mr.billing_cycle_id
        LEFT JOIN LATERAL (
            SELECT unit_price FROM ServicePrices sp
            WHERE sp.service_id = s.service_id ORDER BY sp.effective_from DESC, sp.price_id DESC LIMIT 1
        ) p ON TRUE
        WHERE mr.room_id = %s
        ORDER BY bc.billing_month DESC, s.service_id ASC
        """,
        (reg["room_id"],),
    )
