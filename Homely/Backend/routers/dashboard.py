"""Dashboard router for Admin and User overview statistics."""
from fastapi import APIRouter, Depends
from psycopg2.extensions import connection as PgConnection

from core.database import get_db, query_all, query_one, query_scalar
from core.security import get_current_user, require_admin

router = APIRouter(prefix="/api", tags=["Dashboard"])


@router.get("/admin/dashboard")
def admin_dashboard(_: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    total_rooms = query_scalar(conn, "SELECT COUNT(*) FROM Rooms WHERE deleted_at IS NULL") or 0
    total_residents = query_scalar(
        conn, "SELECT COUNT(*) FROM Users WHERE role = 'USER' AND deleted_at IS NULL"
    ) or 0
    unpaid_invoices = query_scalar(
        conn, "SELECT COUNT(*) FROM Invoices WHERE status = 'UNPAID'"
    ) or 0
    pending_requests = query_scalar(
        conn, "SELECT COUNT(*) FROM ContractRequests WHERE status = 'Pending'"
    ) or 0

    recent_invoices = query_all(
        conn,
        """
        SELECT i.invoice_id, i.invoice_code, r.room_code, i.total_amount, i.due_date, i.status
        FROM Invoices i
        JOIN Rooms r ON r.room_id = i.room_id
        WHERE i.status = 'UNPAID'
        ORDER BY i.due_date ASC, i.invoice_id DESC
        LIMIT 5
        """,
    )
    recent_requests = query_all(
        conn,
        """
        SELECT cr.request_id, r.room_code, u.full_name AS resident_name, cr.request_type, cr.created_at, cr.status
        FROM ContractRequests cr
        JOIN Users u ON u.user_id = cr.requester_id
        LEFT JOIN Rooms r ON r.room_id = cr.room_id
        WHERE cr.status = 'Pending'
        ORDER BY cr.created_at DESC
        LIMIT 5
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
def user_dashboard(current_user: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    user_id = int(current_user["user_id"])

    room = query_one(
        conn,
        """
        SELECT r.room_id, r.room_code, r.building_block, r.floor_no, r.status, rr.move_in_date
        FROM RoomRegistrations rr
        JOIN Rooms r ON r.room_id = rr.room_id
        WHERE rr.user_id = %s AND rr.status = 'ACTIVE'
        ORDER BY rr.registration_id DESC
        LIMIT 1
        """,
        (user_id,),
    )
    inv_stats = query_one(
        conn,
        """
        SELECT COUNT(*) AS unpaid_count, COALESCE(SUM(total_amount), 0) AS unpaid_total
        FROM Invoices
        WHERE user_id = %s AND status = 'UNPAID'
        """,
        (user_id,),
    ) or {"unpaid_count": 0, "unpaid_total": 0}

    unread_notifications = query_scalar(
        conn,
        "SELECT COUNT(*) FROM NotificationRecipients WHERE user_id = %s AND is_read = FALSE",
        (user_id,),
    ) or 0

    recent_invoices = query_all(
        conn,
        """
        SELECT i.invoice_id, i.invoice_code, bc.billing_month, i.total_amount, i.due_date, i.status
        FROM Invoices i
        JOIN BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.user_id = %s AND i.status <> 'CANCELLED'
        ORDER BY bc.billing_month DESC, i.invoice_id DESC
        LIMIT 3
        """,
        (user_id,),
    )

    recent_notifications = query_all(
        conn,
        """
        SELECT n.notification_id, n.title, n.category, n.event_date, nr.is_read
        FROM NotificationRecipients nr
        JOIN Notifications n ON n.notification_id = nr.notification_id
        WHERE nr.user_id = %s
        ORDER BY n.sent_at DESC, n.notification_id DESC
        LIMIT 3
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
