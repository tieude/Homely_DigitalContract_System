"""Dashboard router for Admin and User overview statistics."""
from fastapi import APIRouter, Depends
import pyodbc

from core.database import get_db, query_all, query_one, query_scalar
from core.security import get_current_user, require_admin

router = APIRouter(prefix="/api", tags=["Dashboard"])


@router.get("/admin/dashboard")
def admin_dashboard(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    total_rooms = query_scalar(conn, "SELECT COUNT_BIG(*) FROM dbo.Rooms WHERE deleted_at IS NULL") or 0
    total_residents = query_scalar(
        conn, "SELECT COUNT_BIG(*) FROM dbo.Users WHERE role = N'USER' AND deleted_at IS NULL"
    ) or 0
    unpaid_invoices = query_scalar(
        conn, "SELECT COUNT_BIG(*) FROM dbo.Invoices WHERE status = N'UNPAID'"
    ) or 0
    pending_requests = query_scalar(
        conn, "SELECT COUNT_BIG(*) FROM dbo.ContractRequests WHERE status = N'Pending'"
    ) or 0

    recent_invoices = query_all(
        conn,
        """
        SELECT TOP (5) i.invoice_id, i.invoice_code, r.room_code, i.total_amount, i.due_date, i.status
        FROM dbo.Invoices i
        JOIN dbo.Rooms r ON r.room_id = i.room_id
        WHERE i.status = N'UNPAID'
        ORDER BY i.due_date ASC, i.invoice_id DESC
        """,
    )
    recent_requests = query_all(
        conn,
        """
        SELECT TOP (5) cr.request_id, r.room_code, u.full_name AS resident_name, cr.request_type, cr.created_at, cr.status
        FROM dbo.ContractRequests cr
        JOIN dbo.Users u ON u.user_id = cr.requester_id
        LEFT JOIN dbo.Rooms r ON r.room_id = cr.room_id
        WHERE cr.status = N'Pending'
        ORDER BY cr.created_at DESC
        """,
    )

    return {
        "total_rooms": total_rooms,
        "total_residents": total_residents,
        "unpaid_invoices": unpaid_invoices,
        "pending_requests": pending_requests,
        "recent_invoices": recent_invoices,
        "recent_requests": recent_requests,
    }


@router.get("/user/dashboard")
def user_dashboard(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    user_id = int(current_user["user_id"])

    room = query_one(
        conn,
        """
        SELECT TOP (1) r.room_id, r.room_code, r.building_block, r.floor_no, r.status, rr.move_in_date
        FROM dbo.RoomRegistrations rr
        JOIN dbo.Rooms r ON r.room_id = rr.room_id
        WHERE rr.user_id = ? AND rr.status = N'ACTIVE'
        ORDER BY rr.registration_id DESC
        """,
        (user_id,),
    )
    inv_stats = query_one(
        conn,
        """
        SELECT COUNT_BIG(*) AS unpaid_count, COALESCE(SUM(total_amount), 0) AS unpaid_total
        FROM dbo.Invoices
        WHERE user_id = ? AND status = N'UNPAID'
        """,
        (user_id,),
    ) or {"unpaid_count": 0, "unpaid_total": 0}

    unread_notifications = query_scalar(
        conn,
        "SELECT COUNT_BIG(*) FROM dbo.NotificationRecipients WHERE user_id = ? AND is_read = 0",
        (user_id,),
    ) or 0

    recent_invoices = query_all(
        conn,
        """
        SELECT TOP (3) i.invoice_id, i.invoice_code, bc.billing_month, i.total_amount, i.due_date, i.status
        FROM dbo.Invoices i
        JOIN dbo.BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.user_id = ? AND i.status <> N'CANCELLED'
        ORDER BY bc.billing_month DESC, i.invoice_id DESC
        """,
        (user_id,),
    )

    recent_notifications = query_all(
        conn,
        """
        SELECT TOP (3) n.notification_id, n.title, n.category, n.event_date, nr.is_read
        FROM dbo.NotificationRecipients nr
        JOIN dbo.Notifications n ON n.notification_id = nr.notification_id
        WHERE nr.user_id = ?
        ORDER BY n.sent_at DESC, n.notification_id DESC
        """,
        (user_id,),
    )

    return {
        "room": room,
        "unpaid_invoices": inv_stats["unpaid_count"],
        "unpaid_total": inv_stats["unpaid_total"],
        "unread_notifications": unread_notifications,
        "recent_invoices": recent_invoices,
        "recent_notifications": recent_notifications,
    }
