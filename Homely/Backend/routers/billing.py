"""Billing, Pricing, Invoices, Period Wizard, Reconciliation, VietQR PNG & SePay Webhook router."""
from datetime import date
from decimal import Decimal, ROUND_HALF_UP
import hmac
import io
import json
import re
import secrets
from urllib.parse import quote

from fastapi import APIRouter, Depends, HTTPException, Query, Request, Response
from pydantic import BaseModel, Field
import pyodbc
import qrcode

from core.config import settings
from core.database import execute, get_db, query_all, query_one
from core.security import get_current_user, require_admin
from routers.services import cleanup_overdue_service_invoices, ensure_fixed_services_and_monthly_invoices

router = APIRouter(prefix="/api", tags=["Billing & Payments"])
MONEY = Decimal("0.01")


class InvoiceItemIn(BaseModel):
    fee_type: str = "OTHER"
    description: str = Field(min_length=1, max_length=255)
    quantity: float = Field(default=1, gt=0)
    quantity_label: str | None = None
    unit_price: float = Field(ge=0)
    unit: str | None = None


class CreateInvoiceRequest(BaseModel):
    room_id: int
    billing_month: str
    due_date: str
    invoice_type: str = "MONTHLY"
    is_demo: bool = False
    note: str | None = None
    items: list[InvoiceItemIn] = Field(min_length=1)


class PeriodIssueRequest(BaseModel):
    room_id: int
    billing_month: str
    due_date: str
    electric_kwh: float = Field(default=0, ge=0)
    water_m3: float = Field(default=0, ge=0)
    include_rent: bool = True
    include_management: bool = True
    note: str | None = None


class UpdateInvoiceRequest(BaseModel):
    due_date: str | None = None
    note: str | None = None
    status: str | None = None
    items: list[InvoiceItemIn] | None = None


class PricingUpsertRequest(BaseModel):
    fee_code: str = Field(min_length=2, max_length=40)
    fee_name: str = Field(min_length=2, max_length=120)
    unit: str = Field(min_length=1, max_length=30)
    unit_price: float = Field(ge=0)


class ReconcileConfirmRequest(BaseModel):
    invoice_id: int


class StartPaymentIn(BaseModel):
    invoice_id: int
    method: str = "VIETQR"
    amount: Decimal | None = Field(default=None, gt=0)


def _on_invoice_paid(cur: pyodbc.Cursor, invoice_id: int) -> None:
    """Kích hoạt hoặc gia hạn dịch vụ Option ngay khi hóa đơn dịch vụ thanh toán đủ."""
    cur.execute(
        "SELECT service_subscription_id, service_action, user_id FROM dbo.Invoices WHERE invoice_id = ?",
        (invoice_id,),
    )
    row = cur.fetchone()
    if not row or not row[0]:
        return
    sub_id, action, uid = int(row[0]), row[1], int(row[2])
    if action == "RENEW_SUB":
        cur.execute(
            """
            UPDATE dbo.ServiceSubscriptions
            SET end_at = COALESCE(pending_renew_end_at, end_at),
                end_date = CAST(COALESCE(pending_renew_end_at, end_date) AS DATE),
                renew_count = renew_count + 1,
                pending_invoice_id = NULL,
                pending_renew_end_at = NULL,
                updated_at = SYSDATETIMEOFFSET()
            WHERE subscription_id = ?
            """,
            (sub_id,),
        )
        cur.execute(
            "INSERT INTO dbo.ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (?, N'RENEWED', ?, N'Gia hạn dịch vụ sau khi thanh toán hóa đơn')",
            (sub_id, uid),
        )
    else:
        cur.execute(
            """
            UPDATE dbo.ServiceSubscriptions
            SET status = N'ACTIVE',
                pending_invoice_id = NULL,
                approved_at = SYSDATETIMEOFFSET(),
                updated_at = SYSDATETIMEOFFSET()
            WHERE subscription_id = ? AND status IN (N'PENDING_PAYMENT', N'PENDING')
            """,
            (sub_id,),
        )
        cur.execute(
            "INSERT INTO dbo.ServiceSubscriptionLogs (subscription_id, action, actor_id, note) VALUES (?, N'ACTIVATED', ?, N'Kích hoạt dịch vụ sau khi thanh toán hóa đơn')",
            (sub_id, uid),
        )


def _ensure_cycle(conn: pyodbc.Connection, billing_month: str, due_date: str) -> int:
    cycle = query_one(conn, "SELECT billing_cycle_id FROM dbo.BillingCycles WHERE billing_month = ?", (billing_month,))
    if cycle:
        return int(cycle["billing_cycle_id"])
    cur = conn.cursor()
    cur.execute(
        "INSERT INTO dbo.BillingCycles (billing_month, due_date, status) OUTPUT INSERTED.billing_cycle_id VALUES (?, ?, N'OPEN')",
        (billing_month, due_date),
    )
    return int(cur.fetchone()[0])


# --- ADMIN OPTIONS & PRICING ---
@router.get("/admin/invoices/options")
def admin_invoice_options(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    rooms = query_all(
        conn,
        """
        SELECT r.room_id, r.room_code, r.rent_price, u.user_id, u.full_name
        FROM dbo.RoomRegistrations rr
        JOIN dbo.Rooms r ON r.room_id = rr.room_id
        JOIN dbo.Users u ON u.user_id = rr.user_id
        WHERE rr.status = N'ACTIVE' AND r.deleted_at IS NULL
        ORDER BY r.room_code ASC
        """,
    )
    pricing = query_all(conn, "SELECT pricing_id, fee_code, fee_name, unit, unit_price, effective_from FROM dbo.PricingConfigs ORDER BY pricing_id ASC")
    periods = query_all(conn, "SELECT DISTINCT CONVERT(VARCHAR(7), billing_month, 120) AS period FROM dbo.BillingCycles ORDER BY period DESC")
    return {"rooms": rooms, "pricing": pricing, "periods": [p["period"] for p in periods]}


@router.get("/admin/pricing")
def admin_list_pricing(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return query_all(conn, "SELECT pricing_id, fee_code, fee_name, unit, unit_price, effective_from, updated_at FROM dbo.PricingConfigs ORDER BY pricing_id ASC")


@router.post("/admin/pricing", status_code=201)
def admin_create_pricing(payload: PricingUpsertRequest, _: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    code = payload.fee_code.strip().upper()
    execute(
        conn,
        """
        MERGE dbo.PricingConfigs AS target
        USING (SELECT ? AS fee_code) AS src ON target.fee_code = src.fee_code
        WHEN MATCHED THEN UPDATE SET fee_name = ?, unit = ?, unit_price = ?, updated_at = SYSDATETIMEOFFSET()
        WHEN NOT MATCHED THEN INSERT (fee_code, fee_name, unit, unit_price) VALUES (?, ?, ?, ?);
        """,
        (code, payload.fee_name.strip(), payload.unit.strip(), payload.unit_price, code, payload.fee_name.strip(), payload.unit.strip(), payload.unit_price),
        commit=True,
    )
    return {"message": "Đã lưu đơn giá."}


@router.put("/admin/pricing/{pricing_id}")
def admin_update_pricing(pricing_id: int, payload: PricingUpsertRequest, _: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    affected = execute(
        conn,
        "UPDATE dbo.PricingConfigs SET fee_name = ?, unit = ?, unit_price = ?, updated_at = SYSDATETIMEOFFSET() WHERE pricing_id = ?",
        (payload.fee_name.strip(), payload.unit.strip(), payload.unit_price, pricing_id),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy cấu hình đơn giá.")
    return {"message": "Đã cập nhật bảng giá."}


# --- ADMIN INVOICES ---
@router.get("/admin/invoices")
def admin_list_invoices(
    q: str | None = None,
    status: str | None = None,
    mode: str = "ALL",
    month: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(15, ge=1, le=1000),
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    ensure_fixed_services_and_monthly_invoices(conn)
    where = ["1=1"]
    params: list = []
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(i.invoice_code LIKE ? OR r.room_code LIKE ? OR u.full_name LIKE ?)")
        params.extend([like, like, like])
    if status:
        where.append("i.status = ?")
        params.append(status.upper())
    if mode.upper() == "REAL":
        where.append("i.is_demo = 0")
    elif mode.upper() == "DEMO":
        where.append("i.is_demo = 1")
    if month and month.strip():
        where.append("CONVERT(VARCHAR(7), bc.billing_month, 120) = ?")
        params.append(month.strip()[:7])

    where_sql = " WHERE " + " AND ".join(where)
    base_from = """
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.Users u ON u.user_id = i.user_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
    """

    summary = query_one(
        conn,
        f"""
        SELECT COUNT_BIG(*) AS total,
               COALESCE(SUM(CASE WHEN i.status IN (N'UNPAID', N'PARTIAL', N'OVERDUE') THEN 1 ELSE 0 END), 0) AS unpaid,
               COALESCE(SUM(CASE WHEN i.status = N'PAID' THEN 1 ELSE 0 END), 0) AS paid,
               COALESCE(SUM(CASE WHEN i.status = N'OVERDUE' THEN 1 ELSE 0 END), 0) AS overdue,
               COALESCE(SUM(CASE WHEN i.status <> N'CANCELLED' THEN i.total_amount ELSE 0 END), 0) AS total_amount,
               COALESCE(SUM(CASE WHEN i.is_demo = 0 AND i.status <> N'CANCELLED' THEN i.paid_amount ELSE 0 END), 0) AS paid_amount,
               COALESCE(SUM(CASE WHEN i.is_demo = 1 AND i.status <> N'CANCELLED' THEN i.paid_amount ELSE 0 END), 0) AS demo_received,
               COALESCE(SUM(i.remaining_amount), 0) AS outstanding
        {base_from}
        {where_sql}
        """,
        tuple(params),
    ) or {}
    summary = {
        "total": int(round(float(summary.get("total") or 0))),
        "unpaid": int(round(float(summary.get("unpaid") or 0))),
        "paid": int(round(float(summary.get("paid") or 0))),
        "overdue": int(round(float(summary.get("overdue") or 0))),
        "total_amount": int(round(float(summary.get("total_amount") or 0))),
        "paid_amount": int(round(float(summary.get("paid_amount") or 0))),
        "demo_received": int(round(float(summary.get("demo_received") or 0))),
        "outstanding": int(round(float(summary.get("outstanding") or 0))),
    }

    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT i.invoice_id, i.invoice_code, i.invoice_type, i.status,
               i.total_amount, i.paid_amount, i.remaining_amount, i.is_demo,
               i.due_date, i.created_at, i.paid_at, i.note, i.room_id, r.room_code,
               bc.billing_month, CONVERT(VARCHAR(7), bc.billing_month, 120) AS billing_period,
               u.user_id, u.full_name
        {base_from}
        {where_sql}
        ORDER BY i.created_at DESC, i.invoice_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )
    return {"items": items, "total": summary["total"] or 0, "page": page, "page_size": page_size, "summary": summary}


@router.get("/admin/invoices/{invoice_id}")
def admin_invoice_detail(invoice_id: int, _: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT i.*, r.room_code, u.full_name, bc.billing_month,
               CONVERT(VARCHAR(7), bc.billing_month, 120) AS billing_period
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.Users u ON u.user_id = i.user_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.invoice_id = ?
        """,
        (invoice_id,),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    row["items"] = query_all(conn, "SELECT * FROM dbo.InvoiceItems WHERE invoice_id = ? ORDER BY item_id ASC", (invoice_id,))
    return row


@router.post("/admin/invoices", status_code=201)
def admin_create_invoice(payload: CreateInvoiceRequest, admin_user: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    reg = query_one(
        conn,
        "SELECT TOP (1) registration_id, user_id FROM dbo.RoomRegistrations WHERE room_id = ? AND status = N'ACTIVE' ORDER BY registration_id DESC",
        (payload.room_id,),
    )
    if not reg:
        raise HTTPException(status_code=400, detail="Phòng chưa có cư dân đang ở (ACTIVE).")

    cycle_id = _ensure_cycle(conn, payload.billing_month, payload.due_date)
    total_amount = sum(Decimal(str(it.quantity)) * Decimal(str(it.unit_price)) for it in payload.items)
    inv_code = f"INV-{date.today().strftime('%Y%m%d')}-{secrets.token_hex(2).upper()}"
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.Invoices (invoice_code, room_id, registration_id, user_id, billing_cycle_id, invoice_type, status, total_amount, paid_amount, is_demo, due_date, note, created_by)
        OUTPUT INSERTED.invoice_id
        VALUES (?, ?, ?, ?, ?, ?, N'UNPAID', ?, 0, ?, ?, ?, ?)
        """,
        (inv_code, payload.room_id, reg["registration_id"], reg["user_id"], cycle_id, payload.invoice_type, total_amount, 1 if payload.is_demo else 0, payload.due_date, payload.note, int(admin_user["user_id"])),
    )
    inv_id = int(cur.fetchone()[0])
    for it in payload.items:
        q_label = it.quantity_label or f"{int(it.quantity) if it.quantity == int(it.quantity) else it.quantity} {it.unit or ''}".strip()
        cur.execute(
            "INSERT INTO dbo.InvoiceItems (invoice_id, fee_type, description, quantity, quantity_label, unit_price, unit) VALUES (?, ?, ?, ?, ?, ?, ?)",
            (inv_id, it.fee_type, it.description, it.quantity, q_label, it.unit_price, it.unit),
        )
    conn.commit()
    return admin_invoice_detail(inv_id, admin_user, conn)


@router.post("/admin/invoices/period-issue", status_code=201)
def admin_period_issue(payload: PeriodIssueRequest, admin_user: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    reg = query_one(
        conn,
        """
        SELECT TOP (1) rr.registration_id, rr.user_id, r.room_code, r.rent_price
        FROM dbo.RoomRegistrations rr
        JOIN dbo.Rooms r ON r.room_id = rr.room_id
        WHERE rr.room_id = ? AND rr.status = N'ACTIVE'
        ORDER BY rr.registration_id DESC
        """,
        (payload.room_id,),
    )
    if not reg:
        raise HTTPException(status_code=400, detail="Phòng chưa có cư dân đang ở.")

    pricing_rows = query_all(conn, "SELECT fee_code, unit_price FROM dbo.PricingConfigs")
    prices = {p["fee_code"]: float(p["unit_price"]) for p in pricing_rows}

    items: list[InvoiceItemIn] = []
    if payload.include_rent:
        items.append(InvoiceItemIn(fee_type="RENT", description="Tiền thuê căn hộ theo kỳ", quantity=1, quantity_label="1 tháng", unit_price=float(reg["rent_price"]), unit="tháng"))
    if payload.include_management:
        mgmt = prices.get("MANAGEMENT", 250000.0)
        items.append(InvoiceItemIn(fee_type="MANAGEMENT", description="Phí quản lý & vệ sinh", quantity=1, quantity_label="1 tháng", unit_price=mgmt, unit="tháng"))
    if payload.electric_kwh > 0:
        e_price = prices.get("ELECTRICITY", 3500.0)
        items.append(InvoiceItemIn(fee_type="ELECTRICITY", description="Tiền điện sinh hoạt", quantity=payload.electric_kwh, quantity_label=f"{payload.electric_kwh:g} kWh", unit_price=e_price, unit="kWh"))
    if payload.water_m3 > 0:
        w_price = prices.get("WATER", 15000.0)
        items.append(InvoiceItemIn(fee_type="WATER", description="Tiền nước sinh hoạt", quantity=payload.water_m3, quantity_label=f"{payload.water_m3:g} m3", unit_price=w_price, unit="m3"))

    if not items:
        raise HTTPException(status_code=400, detail="Hóa đơn phải có ít nhất 1 khoản phí.")

    return admin_create_invoice(
        CreateInvoiceRequest(
            room_id=payload.room_id,
            billing_month=payload.billing_month,
            due_date=payload.due_date,
            invoice_type="MONTHLY",
            is_demo=False,
            note=payload.note or f"Lập hóa đơn định kỳ cho phòng {reg['room_code']}",
            items=items,
        ),
        admin_user,
        conn,
    )


@router.put("/admin/invoices/{invoice_id}")
def admin_update_invoice(invoice_id: int, payload: UpdateInvoiceRequest, admin_user: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    inv = query_one(conn, "SELECT status, paid_amount FROM dbo.Invoices WHERE invoice_id = ?", (invoice_id,))
    if not inv:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    if inv["status"] == "PAID":
        raise HTTPException(status_code=400, detail="Không thể điều chỉnh hóa đơn đã thanh toán đủ.")

    updates = []
    params = []
    if payload.due_date is not None:
        updates.append("due_date = ?")
        params.append(payload.due_date)
    if payload.note is not None:
        updates.append("note = ?")
        params.append(payload.note)
    if payload.status is not None and payload.status.upper() in ("UNPAID", "PARTIAL", "OVERDUE", "CANCELLED"):
        updates.append("status = ?")
        params.append(payload.status.upper())

    if payload.items is not None and len(payload.items) > 0:
        execute(conn, "DELETE FROM dbo.InvoiceItems WHERE invoice_id = ?", (invoice_id,))
        cur = conn.cursor()
        total_amount = Decimal("0")
        for it in payload.items:
            total_amount += Decimal(str(it.quantity)) * Decimal(str(it.unit_price))
            q_label = it.quantity_label or f"{int(it.quantity) if it.quantity == int(it.quantity) else it.quantity} {it.unit or ''}".strip()
            cur.execute(
                "INSERT INTO dbo.InvoiceItems (invoice_id, fee_type, description, quantity, quantity_label, unit_price, unit) VALUES (?, ?, ?, ?, ?, ?, ?)",
                (invoice_id, it.fee_type, it.description, it.quantity, q_label, it.unit_price, it.unit),
            )
        updates.append("total_amount = ?")
        params.append(total_amount)

    if updates:
        params.append(invoice_id)
        execute(conn, f"UPDATE dbo.Invoices SET {', '.join(updates)} WHERE invoice_id = ?", tuple(params))
    conn.commit()
    return admin_invoice_detail(invoice_id, admin_user, conn)


@router.patch("/admin/invoices/{invoice_id}/cancel")
@router.post("/admin/invoices/{invoice_id}/cancel")
@router.delete("/admin/invoices/{invoice_id}")
def admin_cancel_invoice(invoice_id: int, _: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    affected = execute(
        conn,
        "UPDATE dbo.Invoices SET status = N'CANCELLED' WHERE invoice_id = ? AND status IN (N'UNPAID', N'PARTIAL', N'OVERDUE')",
        (invoice_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=400, detail="Chỉ hủy được hóa đơn chưa thanh toán đủ.")
    return {"invoice_id": invoice_id, "status": "CANCELLED", "message": "Đã hủy hóa đơn."}


@router.get("/admin/reconciliation")
def admin_reconciliation(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    sepay = query_all(
        conn,
        """
        SELECT TOP (200) st.sepay_record_id, st.payment_code, st.sepay_tx_id, st.transfer_amount,
               st.content, st.status, st.received_at, pa.invoice_id, i.invoice_code, r.room_code
        FROM dbo.SepayTransactions st
        LEFT JOIN dbo.PaymentAttempts pa ON pa.payment_id = st.payment_id
        LEFT JOIN dbo.Invoices i ON i.invoice_id = pa.invoice_id
        LEFT JOIN dbo.Rooms r ON r.room_id = i.room_id
        ORDER BY st.received_at DESC
        """,
    )
    attempts = query_all(
        conn,
        """
        SELECT TOP (200) pa.payment_id, pa.payment_code, pa.invoice_id, i.invoice_code, r.room_code,
               u.full_name, pa.method, pa.total_amount, pa.status, pa.created_at, pa.paid_at
        FROM dbo.PaymentAttempts pa
        JOIN dbo.Invoices i ON i.invoice_id = pa.invoice_id
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.Users u ON u.user_id = pa.user_id
        ORDER BY pa.created_at DESC
        """,
    )
    return {"sepay_transactions": sepay, "payment_attempts": attempts}


@router.post("/admin/reconciliation/confirm")
@router.post("/admin/invoices/{invoice_id}/mark-paid-cash")
def admin_confirm_cash(
    payload: ReconcileConfirmRequest | None = None,
    invoice_id: int | None = None,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    target_id = invoice_id or (payload.invoice_id if payload else 0)
    inv = query_one(conn, "SELECT invoice_id, user_id, total_amount, paid_amount, remaining_amount, status FROM dbo.Invoices WHERE invoice_id = ?", (target_id,))
    if not inv:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    if inv["status"] == "PAID" or Decimal(str(inv["remaining_amount"])) <= 0:
        raise HTTPException(status_code=409, detail="Hóa đơn đã thanh toán đủ.")
    if inv["status"] == "CANCELLED":
        raise HTTPException(status_code=400, detail="Không thể thu tiền hóa đơn đã hủy.")

    rem = Decimal(str(inv["remaining_amount"]))
    tx_code = f"CASH{target_id}{secrets.token_hex(2).upper()}"
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.PaymentAttempts (transaction_code, payment_code, user_id, invoice_id, method, total_amount, status, paid_at)
        OUTPUT INSERTED.payment_id
        VALUES (?, ?, ?, ?, N'CASH', ?, N'SUCCESS', SYSDATETIMEOFFSET())
        """,
        (tx_code, tx_code, inv["user_id"], target_id, rem),
    )
    pa_id = int(cur.fetchone()[0])
    cur.execute(
        "UPDATE dbo.Invoices SET paid_amount = total_amount, status = N'PAID', paid_payment_id = ?, paid_at = SYSDATETIMEOFFSET() WHERE invoice_id = ?",
        (pa_id, target_id),
    )
    _on_invoice_paid(cur, target_id)
    conn.commit()
    return {"invoice_id": target_id, "payment_id": pa_id, "status": "PAID", "message": "Đã xác nhận thu tiền mặt thành công."}


@router.get("/admin/debts/by-room")
def admin_debts_by_room(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    items = query_all(
        conn,
        """
        SELECT r.room_code,
               COUNT_BIG(*) AS unpaid_count,
               COALESCE(SUM(i.remaining_amount), 0) AS outstanding
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        WHERE i.status IN (N'UNPAID', N'PARTIAL', N'OVERDUE') AND i.remaining_amount > 0
        GROUP BY r.room_code
        ORDER BY outstanding DESC, r.room_code ASC
        """,
    )
    return {"items": items}


# --- USER INVOICES ---
@router.get("/user/invoices")
@router.get("/me/invoices")
def user_invoices(
    status: str | None = None,
    month: str | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(15, ge=1, le=1000),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    cleanup_overdue_service_invoices(conn)
    ensure_fixed_services_and_monthly_invoices(conn)
    uid = int(current_user["user_id"])
    where = ["i.user_id = ?", "i.status <> N'CANCELLED'"]
    params: list = [uid]
    if status:
        where.append("i.status = ?")
        params.append(status.upper())
    if month and month.strip():
        where.append("CONVERT(VARCHAR(7), bc.billing_month, 120) = ?")
        params.append(month.strip()[:7])
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(i.invoice_code LIKE ? OR i.note LIKE ?)")
        params.extend([like, like])

    where_sql = " WHERE " + " AND ".join(where)
    base_from = """
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
    """

    total = query_one(conn, f"SELECT COUNT_BIG(*) AS cnt {base_from} {where_sql}", tuple(params))["cnt"] or 0
    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT i.invoice_id, i.invoice_code, i.invoice_type, i.status,
               i.total_amount, i.paid_amount, i.remaining_amount, i.is_demo,
               i.due_date, i.created_at, i.paid_at, i.note, r.room_code, bc.billing_month,
               CONVERT(VARCHAR(7), bc.billing_month, 120) AS billing_period
        {base_from}
        {where_sql}
        ORDER BY i.created_at DESC, i.invoice_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )

    stats = query_one(
        conn,
        """
        SELECT COALESCE(SUM(CASE WHEN status IN (N'UNPAID', N'PARTIAL', N'OVERDUE') THEN 1 ELSE 0 END), 0) AS unpaid,
               COALESCE(SUM(CASE WHEN status = N'PAID' THEN 1 ELSE 0 END), 0) AS paid,
               COALESCE(SUM(remaining_amount), 0) AS outstanding,
               MIN(CASE WHEN status IN (N'UNPAID', N'PARTIAL', N'OVERDUE') THEN due_date ELSE NULL END) AS nearest_due
        FROM dbo.Invoices
        WHERE user_id = ? AND status <> N'CANCELLED'
        """,
        (uid,),
    ) or {}
    stats = {
        "unpaid": int(round(float(stats.get("unpaid") or 0))),
        "paid": int(round(float(stats.get("paid") or 0))),
        "outstanding": int(round(float(stats.get("outstanding") or 0))),
        "nearest_due": stats.get("nearest_due"),
    }

    periods = query_all(
        conn,
        "SELECT DISTINCT CONVERT(VARCHAR(7), bc.billing_month, 120) AS period FROM dbo.Invoices i JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id WHERE i.user_id = ? ORDER BY period DESC",
        (uid,),
    )
    return {"items": items, "total": total, "page": page, "page_size": page_size, "stats": stats, "periods": [p["period"] for p in periods]}


@router.get("/user/invoices/{invoice_id}")
@router.get("/me/invoices/{invoice_id}")
def user_invoice_detail(invoice_id: int, current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT i.*, r.room_code, bc.billing_month,
               CONVERT(VARCHAR(7), bc.billing_month, 120) AS billing_period
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.invoice_id = ? AND i.user_id = ? AND i.status <> N'CANCELLED'
        """,
        (invoice_id, int(current_user["user_id"])),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    row["items"] = query_all(conn, "SELECT * FROM dbo.InvoiceItems WHERE invoice_id = ? ORDER BY item_id ASC", (invoice_id,))
    return row


# --- VIETQR & SEPAY PAYMENTS ---
def _vietqr_settings() -> tuple[str, str, str, str]:
    bank_id = settings.BANK_ID
    account_no = settings.BANK_ACCOUNT_NO
    account_name = settings.BANK_ACCOUNT_NAME
    prefix = re.sub(r"[^A-Z0-9]", "", settings.PAYMENT_CODE_PREFIX.upper()) or "HOMELY"
    if not bank_id or not account_no:
        raise HTTPException(status_code=503, detail="Chưa cấu hình BANK_ID hoặc BANK_ACCOUNT_NO trong Backend/.env.")
    return bank_id, account_no, account_name, prefix


def _generate_payment_code(conn: pyodbc.Connection, prefix: str, invoice_id: int) -> str:
    candidate = f"{prefix}{invoice_id}"
    for _ in range(10):
        exists = query_one(conn, "SELECT TOP (1) payment_id FROM dbo.PaymentAttempts WHERE transaction_code = ? OR payment_code = ?", (candidate, candidate))
        if not exists:
            return candidate
        candidate = f"{prefix}{invoice_id}{secrets.token_hex(2).upper()}"
    return f"{prefix}{invoice_id}{secrets.token_hex(4).upper()}"


def _local_qr_url(bank_id: str, account_no: str, amount: Decimal, payment_code: str) -> str:
    return f"/api/payments/qr-image?bank_id={quote(bank_id)}&account_no={quote(account_no)}&amount={int(amount)}&content={quote(payment_code)}"


@router.get("/invoices/{ma_hd}/qr")
def get_invoice_vietqr(ma_hd: str, current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    bank_id, account_no, account_name, _ = _vietqr_settings()
    key = ma_hd.strip()
    inv = query_one(
        conn,
        """
        SELECT TOP (1) i.invoice_id, i.invoice_code, i.status, i.total_amount, i.paid_amount, i.remaining_amount, i.user_id
        FROM dbo.Invoices i
        WHERE i.invoice_code = ? OR (TRY_CAST(? AS BIGINT) IS NOT NULL AND i.invoice_id = TRY_CAST(? AS BIGINT))
        """,
        (key, key, key),
    )
    if not inv:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    if str(current_user["role"]).upper() != "ADMIN" and int(inv["user_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền truy cập hóa đơn này.")
    if inv["status"] == "PAID" or Decimal(str(inv["remaining_amount"] or 0)) <= 0:
        raise HTTPException(status_code=409, detail="Hóa đơn đã thanh toán đủ.")
    amt = int(round(float(inv["remaining_amount"] or inv["total_amount"] or 0)))
    encoded_name = quote(account_name, safe="")
    qr_url = f"https://img.vietqr.io/image/{bank_id}-{account_no}-compact2.png?amount={amt}&addInfo={inv['invoice_code']}&accountName={encoded_name}"
    return {
        "invoice_id": inv["invoice_id"],
        "invoice_code": inv["invoice_code"],
        "qr_url": qr_url,
        "bank_id": bank_id,
        "account_no": account_no,
        "account_name": account_name,
        "amount": amt,
        "transfer_content": inv["invoice_code"],
    }


@router.get("/invoices/{ma_hd}/status")
def get_invoice_status(ma_hd: str, current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    key = ma_hd.strip()
    inv = query_one(
        conn,
        """
        SELECT TOP (1) invoice_id, invoice_code, status, total_amount, paid_amount, remaining_amount, paid_at, user_id
        FROM dbo.Invoices
        WHERE invoice_code = ? OR (TRY_CAST(? AS BIGINT) IS NOT NULL AND invoice_id = TRY_CAST(? AS BIGINT))
        """,
        (key, key, key),
    )
    if not inv:
        raise HTTPException(status_code=404, detail="Không tìm thấy hóa đơn.")
    if str(current_user["role"]).upper() != "ADMIN" and int(inv["user_id"]) != int(current_user["user_id"]):
        raise HTTPException(status_code=403, detail="Bạn không có quyền truy cập hóa đơn này.")
    return inv


@router.post("/payments/create-qr", status_code=201)
@router.post("/me/payment-attempts", status_code=201)
@router.post("/me/payments", status_code=201)
def create_vietqr_payment(payload: StartPaymentIn, current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    uid = int(current_user["user_id"])
    bank_id, account_no, account_name, prefix = _vietqr_settings()
    inv = query_one(
        conn,
        """
        SELECT i.invoice_id, i.invoice_code, i.status, i.total_amount, i.paid_amount, i.remaining_amount,
               i.due_date, r.room_code, CONVERT(VARCHAR(7), bc.billing_month, 120) AS billing_period
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.invoice_id = ? AND i.user_id = ?
        """,
        (payload.invoice_id, uid),
    )
    if not inv:
        raise HTTPException(status_code=404, detail="Hóa đơn không tồn tại hoặc không thuộc tài khoản của bạn.")
    if inv["status"] == "PAID" or Decimal(str(inv["remaining_amount"])) <= 0:
        raise HTTPException(status_code=409, detail="Hóa đơn đã thanh toán đủ.")
    if inv["status"] not in ("UNPAID", "PARTIAL", "OVERDUE"):
        raise HTTPException(status_code=409, detail="Trạng thái hóa đơn không hợp lệ.")

    rem = Decimal(str(inv["remaining_amount"]))
    amount = (payload.amount if payload.amount is not None else rem).quantize(MONEY, rounding=ROUND_HALF_UP)
    if amount <= 0 or amount > rem:
        raise HTTPException(status_code=409, detail=f"Số tiền thanh toán phải từ 1đ đến {int(rem):,}đ.")

    existing = query_one(
        conn,
        "SELECT TOP (1) payment_id, payment_code FROM dbo.PaymentAttempts WHERE invoice_id = ? AND status = N'PENDING' AND total_amount = ? ORDER BY payment_id DESC",
        (payload.invoice_id, amount),
    )
    if existing:
        payment_id = int(existing["payment_id"])
        payment_code = str(existing["payment_code"])
        qr_url = _local_qr_url(bank_id, account_no, amount, payment_code)
        execute(conn, "UPDATE dbo.PaymentAttempts SET qr_url = ? WHERE payment_id = ?", (qr_url, payment_id), commit=True)
    else:
        payment_code = _generate_payment_code(conn, prefix, payload.invoice_id)
        qr_url = _local_qr_url(bank_id, account_no, amount, payment_code)
        cur = conn.cursor()
        cur.execute(
            """
            INSERT INTO dbo.PaymentAttempts (transaction_code, payment_code, user_id, invoice_id, method, total_amount, qr_url, status)
            OUTPUT INSERTED.payment_id
            VALUES (?, ?, ?, ?, N'VIETQR', ?, ?, N'PENDING')
            """,
            (payment_code, payment_code, uid, payload.invoice_id, amount, qr_url),
        )
        payment_id = int(cur.fetchone()[0])
        conn.commit()

    return {
        "payment_id": payment_id,
        "payment_code": payment_code,
        "invoice_id": payload.invoice_id,
        "invoice_code": inv["invoice_code"],
        "room_code": inv["room_code"],
        "billing_period": inv["billing_period"],
        "due_date": inv["due_date"],
        "total_amount": inv["total_amount"],
        "paid_amount": inv["paid_amount"],
        "remaining_amount": inv["remaining_amount"],
        "amount": str(amount),
        "status": "PENDING",
        "qr_url": qr_url,
        "bank_id": bank_id,
        "bank_account_no": account_no,
        "bank_account_name": account_name,
    }


@router.get("/payments/status/{payment_code}")
def payment_status_by_code(payment_code: str, _: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT pa.payment_id, pa.payment_code, pa.status, pa.total_amount, pa.paid_at, pa.qr_url,
               i.status AS invoice_status, i.paid_amount AS invoice_paid_amount, i.remaining_amount AS invoice_remaining_amount,
               st.sepay_tx_id
        FROM dbo.PaymentAttempts pa
        JOIN dbo.Invoices i ON i.invoice_id = pa.invoice_id
        LEFT JOIN dbo.SepayTransactions st ON st.payment_id = pa.payment_id
        WHERE pa.payment_code = ?
        ORDER BY pa.payment_id DESC
        """,
        (payment_code.strip().upper(),),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy phiên thanh toán.")
    normalized = "PAID" if row["status"] in ("PAID", "SUCCESS") else row["status"]
    return {**row, "status": normalized}


@router.get("/payments/{payment_id}/status")
def payment_status(payment_id: int, _: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT pa.payment_id, pa.payment_code, pa.status, pa.total_amount, pa.paid_at, pa.qr_url, st.sepay_tx_id
        FROM dbo.PaymentAttempts pa
        LEFT JOIN dbo.SepayTransactions st ON st.payment_id = pa.payment_id
        WHERE pa.payment_id = ?
        """,
        (payment_id,),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy giao dịch thanh toán.")
    normalized = "PAID" if row["status"] in ("PAID", "SUCCESS") else row["status"]
    return {**row, "status": normalized}


@router.get("/payments/history")
@router.get("/me/payment-attempts")
def my_payment_history(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    items = query_all(
        conn,
        """
        SELECT TOP (100) pa.payment_id, pa.payment_code AS reference, pa.invoice_id, i.invoice_code,
               pa.method AS provider, pa.total_amount AS expected_amount, pa.status, pa.created_at, pa.paid_at
        FROM dbo.PaymentAttempts pa
        JOIN dbo.Invoices i ON i.invoice_id = pa.invoice_id
        WHERE pa.user_id = ?
        ORDER BY pa.created_at DESC
        """,
        (int(current_user["user_id"]),),
    )
    return {"items": items}


# --- LOCAL EMVCo VIETQR PNG GENERATOR ---
_VIETQR_BINS = {
    "MB": "970422", "MBBANK": "970422", "VCB": "970436", "VIETCOMBANK": "970436",
    "TCB": "970407", "TECHCOMBANK": "970407", "ACB": "970416", "BIDV": "970418",
    "CTG": "970415", "VIETINBANK": "970415", "VPB": "970432", "VPBANK": "970432",
    "TPB": "970423", "TPBANK": "970423", "STB": "970403", "SACOMBANK": "970403",
    "VIB": "970441", "HDB": "970437", "HDBANK": "970437", "OCB": "970448",
    "MSB": "970426", "SHB": "970443", "EIB": "970431", "LPB": "970449",
    "NAB": "970428", "SEAB": "970440",
}


def _vqr_tlv(tag: str, val: str) -> str:
    return f"{tag}{len(val):02d}{val}"


def _vqr_crc16(data: str) -> str:
    crc = 0xFFFF
    for b in data.encode("utf-8"):
        crc ^= b << 8
        for _ in range(8):
            crc = ((crc << 1) ^ 0x1021) if (crc & 0x8000) else (crc << 1)
            crc &= 0xFFFF
    return f"{crc:04X}"


def _vqr_payload(bank_id: str, account_no: str, amount: int, content: str) -> str:
    raw = (bank_id or "MB").strip().upper()
    b_bin = raw if raw.isdigit() else _VIETQR_BINS.get(raw, "970422")
    beneficiary = _vqr_tlv("00", b_bin) + _vqr_tlv("01", account_no.strip())
    merchant = _vqr_tlv("00", "A000000727") + _vqr_tlv("01", beneficiary) + _vqr_tlv("02", "QRIBFTTA")
    body = (
        _vqr_tlv("00", "01") + _vqr_tlv("01", "12") + _vqr_tlv("38", merchant)
        + _vqr_tlv("53", "704")
        + (_vqr_tlv("54", str(int(amount))) if amount and int(amount) > 0 else "")
        + _vqr_tlv("58", "VN")
        + (_vqr_tlv("62", _vqr_tlv("08", content.strip())) if content and content.strip() else "")
        + "6304"
    )
    return body + _vqr_crc16(body)


@router.get("/payments/qr-image")
def local_vietqr_png(bank_id: str = "MB", account_no: str = "", amount: int = 0, content: str = ""):
    payload = _vqr_payload(bank_id, account_no, amount, content)
    qr = qrcode.QRCode(error_correction=qrcode.constants.ERROR_CORRECT_M, box_size=10, border=2)
    qr.add_data(payload)
    qr.make(fit=True)
    buf = io.BytesIO()
    qr.make_image(fill_color="black", back_color="white").save(buf, format="PNG")
    return Response(content=buf.getvalue(), media_type="image/png")


@router.post("/webhooks/sepay")
@router.post("/payments/sepay-webhook")
async def sepay_webhook(request: Request, conn: pyodbc.Connection = Depends(get_db)):
    expected_key = settings.SEPAY_API_KEY
    if expected_key:
        auth_header = request.headers.get("Authorization", "").strip()
        if not hmac.compare_digest(auth_header, f"Apikey {expected_key}"):
            raise HTTPException(status_code=401, detail="Unauthorized SePay webhook")

    try:
        payload = await request.json()
    except Exception:
        raise HTTPException(status_code=400, detail="Invalid JSON payload") from None

    if not isinstance(payload, dict):
        raise HTTPException(status_code=400, detail="Invalid JSON object")

    if str(payload.get("transferType") or "").strip().lower() != "in":
        return {"success": True}

    sepay_raw_id = payload.get("id")
    sepay_tx_id = str(sepay_raw_id).strip() if sepay_raw_id is not None else None
    if sepay_tx_id:
        dup = query_one(conn, "SELECT sepay_record_id FROM dbo.SepayTransactions WHERE sepay_tx_id = ?", (sepay_tx_id,))
        if dup:
            return {"success": True}

    content = str(payload.get("content") or "").upper()
    norm_content = re.sub(r"[^A-Z0-9]", "", content)
    try:
        transfer_amount = Decimal(str(payload.get("transferAmount") or "0"))
    except Exception:
        return {"success": True}

    if transfer_amount <= 0:
        return {"success": True}

    pending_rows = query_all(
        conn,
        """
        SELECT pa.payment_id, pa.payment_code, pa.total_amount, pa.invoice_id,
               i.total_amount AS inv_total, i.paid_amount AS inv_paid
        FROM dbo.PaymentAttempts pa
        JOIN dbo.Invoices i ON i.invoice_id = pa.invoice_id
        WHERE pa.status = N'PENDING'
        ORDER BY LEN(pa.payment_code) DESC, pa.payment_id DESC
        """,
    )

    matched = None
    for candidate in pending_rows:
        code = str(candidate.get("payment_code") or "").strip().upper()
        norm_code = re.sub(r"[^A-Z0-9]", "", code)
        if norm_code and norm_code in norm_content:
            matched = candidate
            break

    if matched is None:
        # Fallback: đối soát trực tiếp theo invoice_code (bỏ dấu gạch ngang/ký tự đặc biệt)
        open_invoices = query_all(
            conn,
            """
            SELECT invoice_id, invoice_code, user_id, status, total_amount, paid_amount
            FROM dbo.Invoices
            WHERE status IN (N'UNPAID', N'PARTIAL', N'OVERDUE')
            ORDER BY LEN(invoice_code) DESC, invoice_id DESC
            """,
        )
        inv_matched = None
        for inv_candidate in open_invoices:
            inv_code = str(inv_candidate.get("invoice_code") or "").strip().upper()
            norm_inv = re.sub(r"[^A-Z0-9]", "", inv_code)
            if norm_inv and norm_inv in norm_content:
                inv_matched = inv_candidate
                break

        if inv_matched is not None:
            inv_id = int(inv_matched["invoice_id"])
            inv_code_found = str(inv_matched["invoice_code"])
            inv_total = Decimal(str(inv_matched["total_amount"]))
            new_paid = Decimal(str(inv_matched["paid_amount"] or 0)) + transfer_amount
            new_status = "PAID" if new_paid >= inv_total else "PARTIAL"
            cur = conn.cursor()
            cur.execute(
                """
                INSERT INTO dbo.SepayTransactions (payment_id, payment_code, sepay_tx_id, transfer_amount, content, status, raw_payload)
                VALUES (NULL, ?, ?, ?, ?, N'MATCHED', ?)
                """,
                (inv_code_found, sepay_tx_id, transfer_amount, content[:500], json.dumps(payload, ensure_ascii=False)),
            )
            cur.execute(
                """
                UPDATE dbo.Invoices
                SET paid_amount = ?,
                    status = ?,
                    paid_at = CASE WHEN ? = N'PAID' THEN SYSDATETIMEOFFSET() ELSE paid_at END
                WHERE invoice_id = ? AND status IN (N'UNPAID', N'PARTIAL', N'OVERDUE')
                """,
                (new_paid, new_status, new_status, inv_id),
            )
            if new_status == "PAID":
                _on_invoice_paid(cur, inv_id)
            conn.commit()
            return {"success": True, "message": f"Đã cập nhật hóa đơn {inv_code_found} -> {new_status}."}
        return {"success": True, "message": "Không khớp mã hóa đơn hoặc mã thanh toán."}

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.SepayTransactions (payment_id, payment_code, sepay_tx_id, transfer_amount, content, status, raw_payload)
        VALUES (?, ?, ?, ?, ?, N'MATCHED', ?)
        """,
        (matched["payment_id"], matched["payment_code"], sepay_tx_id, transfer_amount, content[:500], json.dumps(payload, ensure_ascii=False)),
    )
    cur.execute(
        "UPDATE dbo.PaymentAttempts SET status = N'PAID', paid_at = SYSDATETIMEOFFSET() WHERE payment_id = ? AND status = N'PENDING'",
        (matched["payment_id"],),
    )

    new_paid = Decimal(str(matched["inv_paid"])) + transfer_amount
    inv_total = Decimal(str(matched["inv_total"]))
    new_status = "PAID" if new_paid >= inv_total else "PARTIAL"
    cur.execute(
        """
        UPDATE dbo.Invoices
        SET paid_amount = ?,
            status = ?,
            paid_payment_id = ?,
            paid_at = CASE WHEN ? = N'PAID' THEN SYSDATETIMEOFFSET() ELSE paid_at END
        WHERE invoice_id = ? AND status IN (N'UNPAID', N'PARTIAL', N'OVERDUE')
        """,
        (new_paid, new_status, matched["payment_id"], new_status, matched["invoice_id"]),
    )
    if new_status == "PAID":
        _on_invoice_paid(cur, int(matched["invoice_id"]))
    conn.commit()
    return {"success": True}


def _query_paid_history(
    conn: pyodbc.Connection,
    *,
    user_id: int | None = None,
    building_block: str | None = None,
    room_code: str | None = None,
    category: str | None = None,
    from_date: str | None = None,
    to_date: str | None = None,
) -> list[dict]:
    cleanup_overdue_service_invoices(conn)
    ensure_fixed_services_and_monthly_invoices(conn)
    where = ["i.status = N'PAID'"]
    params: list = []
    if user_id is not None:
        where.append("i.user_id = ?")
        params.append(user_id)
    if building_block and building_block.upper() != "ALL":
        where.append("r.building_block = ?")
        params.append(building_block.strip())
    if room_code and room_code.strip():
        where.append("r.room_code LIKE ?")
        params.append(f"%{room_code.strip()}%")
    if from_date and from_date.strip():
        where.append("CAST(i.paid_at AS DATE) >= ?")
        params.append(from_date.strip()[:10])
    if to_date and to_date.strip():
        where.append("CAST(i.paid_at AS DATE) <= ?")
        params.append(to_date.strip()[:10])

    rows = query_all(
        conn,
        f"""
        SELECT i.invoice_id, i.invoice_code, i.invoice_type, i.service_action,
               i.total_amount AS invoice_total, i.paid_amount, i.paid_at,
               r.building_block, r.room_code, u.full_name AS resident_name,
               FORMAT(bc.billing_month, 'MM/yyyy') AS period_label,
               pa.payment_code, stx.sepay_tx_id,
               ii.item_id, ii.fee_type, ii.description AS item_description,
               ii.quantity, ii.quantity_label, ii.unit_price, ii.amount AS item_amount, ii.unit,
               sub.subscription_id, sub.start_at, sub.end_at, sub.start_date, sub.end_date,
               sub.duration_value, s.service_name, s.service_code, s.service_type, s.billing_unit, s.is_metered,
               v.license_plate,
               mr.previous_index, mr.current_index, mr.usage_amount
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        JOIN dbo.Users u ON u.user_id = i.user_id
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        LEFT JOIN dbo.PaymentAttempts pa ON pa.payment_id = i.paid_payment_id
        LEFT JOIN dbo.SepayTransactions stx ON stx.payment_id = pa.payment_id
        LEFT JOIN dbo.InvoiceItems ii ON ii.invoice_id = i.invoice_id
        LEFT JOIN dbo.ServiceSubscriptions sub ON sub.subscription_id = COALESCE(ii.subscription_id, i.service_subscription_id)
        LEFT JOIN dbo.Services s ON s.service_id = sub.service_id
            OR (s.service_code = ii.fee_type)
        LEFT JOIN dbo.Vehicles v ON v.vehicle_id = sub.vehicle_id
        LEFT JOIN dbo.MeterReadings mr ON mr.room_id = i.room_id
            AND mr.billing_cycle_id = i.billing_cycle_id
            AND mr.service_id = s.service_id
        WHERE {' AND '.join(where)}
        ORDER BY i.paid_at DESC, i.invoice_id DESC, ii.item_id ASC
        """,
        tuple(params),
    )

    result: list[dict] = []
    for row in rows:
        fee_type = str(row.get("fee_type") or "").upper()
        svc_action = str(row.get("service_action") or "").upper()
        is_metered = bool(row.get("is_metered")) or fee_type in ("ELECTRICITY", "WATER")
        if fee_type == "RENT":
            cat_label = "Tiền phòng"
        elif is_metered:
            cat_label = "Điện nước"
        elif svc_action == "RENEW_SUB" or (row.get("item_description") or "").startswith("Gia hạn"):
            cat_label = "Tùy chọn - Gia hạn"
        elif row.get("service_type") == "Option" or i_is_opt(row):
            cat_label = "Tùy chọn - Đăng ký mới"
        else:
            cat_label = "Cố định"

        if category and category != "Tất cả" and cat_label != category:
            continue

        svc_name = row.get("service_name") or row.get("item_description") or "Tiền phòng / Dịch vụ"
        tx_ref = row.get("sepay_tx_id") or row.get("payment_code") or row.get("invoice_code")
        paid_val = row.get("item_amount") if row.get("item_amount") is not None else row.get("paid_amount")
        result.append({
            "invoice_id": row["invoice_id"],
            "invoice_code": row["invoice_code"],
            "transaction_ref": tx_ref,
            "paid_at": row["paid_at"],
            "service_name": svc_name,
            "category_label": cat_label,
            "building_block": row["building_block"],
            "room_code": row["room_code"],
            "resident_name": row["resident_name"],
            "total_paid": float(paid_val or 0),
            "period_label": row.get("period_label"),
            "previous_index": row.get("previous_index"),
            "current_index": row.get("current_index"),
            "usage_amount": row.get("usage_amount"),
            "unit_price": float(row.get("unit_price") or 0),
            "unit": row.get("unit") or row.get("billing_unit"),
            "start_at": row.get("start_at") or row.get("start_date"),
            "end_at": row.get("end_at") or row.get("end_date"),
            "duration_label": row.get("quantity_label") or (f"{row.get('duration_value') or 1} {row.get('billing_unit') or 'Tháng'}"),
            "license_plate": row.get("license_plate"),
        })
    return result


def i_is_opt(row: dict) -> bool:
    return str(row.get("invoice_type") or "").upper() == "SERVICE"


@router.get("/user/paid-history")
def user_paid_history(
    category: str | None = None,
    from_date: str | None = None,
    to_date: str | None = None,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    items = _query_paid_history(
        conn,
        user_id=int(current_user["user_id"]),
        category=category,
        from_date=from_date,
        to_date=to_date,
    )
    return {"items": items, "total": len(items)}


@router.get("/admin/paid-history")
def admin_paid_history(
    building_block: str | None = None,
    room_code: str | None = None,
    category: str | None = None,
    from_date: str | None = None,
    to_date: str | None = None,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    items = _query_paid_history(
        conn,
        building_block=building_block,
        room_code=room_code,
        category=category,
        from_date=from_date,
        to_date=to_date,
    )
    return {"items": items, "total": len(items)}
