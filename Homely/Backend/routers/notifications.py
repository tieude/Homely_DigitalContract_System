"""Notifications & Resident Feedbacks router (Admin <-> User 2-way)."""
import base64
from datetime import date
import json
import os
import uuid
from fastapi import APIRouter, Depends, HTTPException, Query
from fastapi.responses import FileResponse
from pydantic import BaseModel, Field
import pyodbc

from core.database import execute, get_db, query_all, query_one, query_scalar
from core.security import get_current_user, require_admin

router = APIRouter(prefix="/api", tags=["Notifications"])

UPLOAD_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "uploads", "feedbacks")
os.makedirs(UPLOAD_DIR, exist_ok=True)
MAX_IMAGE_BYTES = 2 * 1024 * 1024
ALLOWED_IMAGE_EXTS = {".jpg", ".jpeg", ".png"}


def _normalize_target_type(target_type: str | None) -> str:
    val = (target_type or "").strip()
    mapping = {
        "ALL": "Toàn bộ",
        "TOÀN BỘ": "Toàn bộ",
        "BLOCK": "Theo khu",
        "THEO KHU": "Theo khu",
        "ROOM": "Theo phòng",
        "THEO PHÒNG": "Theo phòng",
    }
    return mapping.get(val.upper(), val or "Toàn bộ")


def _resolve_recipients(conn: pyodbc.Connection, target_type: str, target_list: list[str]) -> list[dict]:
    tt = _normalize_target_type(target_type)
    if tt == "Theo phòng" and target_list:
        placeholders = ",".join("?" for _ in target_list)
        return query_all(
            conn,
            f"""
            SELECT DISTINCT rr.user_id
            FROM dbo.RoomRegistrations rr
            JOIN dbo.Rooms r ON r.room_id = rr.room_id
            WHERE rr.status = N'ACTIVE' AND r.room_code IN ({placeholders})
            """,
            tuple(target_list),
        )
    if tt == "Theo khu" and target_list:
        placeholders = ",".join("?" for _ in target_list)
        return query_all(
            conn,
            f"""
            SELECT DISTINCT rr.user_id
            FROM dbo.RoomRegistrations rr
            JOIN dbo.Rooms r ON r.room_id = rr.room_id
            WHERE rr.status = N'ACTIVE' AND r.building_block IN ({placeholders})
            """,
            tuple(target_list),
        )
    return query_all(conn, "SELECT user_id FROM dbo.Users WHERE role = N'USER' AND is_deleted = 0 AND is_active = 1")


class NotificationCreateRequest(BaseModel):
    title: str = Field(min_length=3, max_length=200)
    content: str = Field(min_length=5, max_length=4000)
    category: str = Field(min_length=2, max_length=50)
    event_date: str | None = None
    target_type: str = Field(default="Toàn bộ")
    target_list: list[str] = Field(default_factory=list)
    send_now: bool = False


class NotificationUpdateRequest(BaseModel):
    title: str | None = Field(default=None, min_length=3, max_length=200)
    content: str | None = Field(default=None, min_length=5, max_length=4000)
    category: str | None = None
    event_date: str | None = None
    target_type: str | None = None
    target_list: list[str] | None = None


class SendNotificationRequest(BaseModel):
    target_type: str = Field(default="Toàn bộ")
    target_list: list[str] = Field(default_factory=list)


class FeedbackCreateRequest(BaseModel):
    notification_id: int | None = None
    title: str = Field(min_length=3, max_length=200)
    description: str = Field(min_length=5, max_length=4000)
    room_code: str = Field(min_length=1, max_length=30)
    image_name: str | None = None
    image_base64: str | None = None


class FeedbackRespondRequest(BaseModel):
    status: str = Field(pattern="^(PENDING|IN_PROGRESS|RESOLVED)$")
    admin_reply: str | None = Field(default=None, max_length=4000)


def _admin_stats(conn: pyodbc.Connection) -> dict:
    row = query_one(
        conn,
        """
        SELECT COUNT_BIG(*) AS total,
               ISNULL(SUM(CASE WHEN status = N'SENT' THEN 1 ELSE 0 END), 0) AS sent,
               ISNULL(SUM(CASE WHEN status = N'DRAFT' THEN 1 ELSE 0 END), 0) AS draft,
               ISNULL(SUM(CASE WHEN status = N'SENT' AND YEAR(sent_at) = YEAR(SYSDATETIMEOFFSET())
                         AND MONTH(sent_at) = MONTH(SYSDATETIMEOFFSET()) THEN 1 ELSE 0 END), 0) AS sent_this_month
        FROM dbo.Notifications
        """,
    )
    return row or {"total": 0, "sent": 0, "draft": 0, "sent_this_month": 0}


@router.get("/admin/notifications/stats")
def admin_notification_stats(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return _admin_stats(conn)


@router.get("/admin/notifications/targets/blocks")
def admin_notification_target_blocks(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return query_all(
        conn,
        """
        SELECT r.building_block AS block_name,
               COUNT(DISTINCT rr.user_id) AS resident_count,
               COUNT(DISTINCT r.room_id) AS room_count
        FROM dbo.Rooms r
        LEFT JOIN dbo.RoomRegistrations rr ON rr.room_id = r.room_id AND rr.status = N'ACTIVE'
        WHERE r.deleted_at IS NULL AND r.building_block IS NOT NULL
        GROUP BY r.building_block
        ORDER BY r.building_block ASC
        """,
    )


@router.get("/admin/notifications/targets/rooms")
def admin_notification_target_rooms(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return query_all(
        conn,
        """
        SELECT r.room_code, r.building_block, u.full_name AS resident_name
        FROM dbo.Rooms r
        LEFT JOIN dbo.RoomRegistrations rr ON rr.room_id = r.room_id AND rr.status = N'ACTIVE'
        LEFT JOIN dbo.Users u ON u.user_id = rr.user_id
        WHERE r.deleted_at IS NULL
        ORDER BY r.room_code ASC
        """,
    )


@router.get("/admin/notifications")
def admin_list_notifications(
    category: str | None = None,
    target_type: str | None = None,
    status: str | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(10, ge=1, le=1000),
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    where = ["1=1"]
    params: list = []
    if category:
        where.append("n.category = ?")
        params.append(category)
    if target_type:
        where.append("n.target_type = ?")
        params.append(_normalize_target_type(target_type))
    if status:
        where.append("n.status = ?")
        params.append(status.upper())
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(n.title LIKE ? OR n.content LIKE ?)")
        params.extend([like, like])

    where_sql = " WHERE " + " AND ".join(where)
    total = query_scalar(conn, f"SELECT COUNT_BIG(*) FROM dbo.Notifications n {where_sql}", tuple(params)) or 0
    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT n.notification_id, n.title, n.content, n.category, n.event_date, n.target_type,
               n.target_list, n.status, n.sent_at, n.created_at,
               ISNULL(u.full_name, N'Ban quản lý') AS sender_name
        FROM dbo.Notifications n
        LEFT JOIN dbo.Users u ON u.user_id = n.sender_id
        {where_sql}
        ORDER BY n.notification_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )
    return {"items": items, "total": total, "page": page, "page_size": page_size, "stats": _admin_stats(conn)}


@router.get("/admin/notifications/{notification_id}")
def admin_notification_detail(
    notification_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(
        conn,
        """
        SELECT n.*, ISNULL(u.full_name, N'Ban quản lý') AS sender_name,
               (SELECT COUNT_BIG(*) FROM dbo.NotificationRecipients nr WHERE nr.notification_id = n.notification_id) AS recipient_count
        FROM dbo.Notifications n
        LEFT JOIN dbo.Users u ON u.user_id = n.sender_id
        WHERE n.notification_id = ?
        """,
        (notification_id,),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy thông báo.")
    return row


@router.post("/admin/notifications", status_code=201)
def admin_create_notification(
    payload: NotificationCreateRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    ev_date = payload.event_date or date.today().isoformat()
    norm_tt = _normalize_target_type(payload.target_type)
    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.Notifications (title, content, category, event_date, target_type, target_list, status, sender_id)
        OUTPUT INSERTED.notification_id
        VALUES (?, ?, ?, ?, ?, ?, N'DRAFT', ?)
        """,
        (
            payload.title.strip(),
            payload.content.strip(),
            payload.category.strip(),
            ev_date,
            norm_tt,
            json.dumps(payload.target_list, ensure_ascii=False),
            int(admin_user["user_id"]),
        ),
    )
    nid = int(cur.fetchone()[0])
    conn.commit()
    if payload.send_now:
        return admin_send_notification(
            nid,
            SendNotificationRequest(target_type=norm_tt, target_list=payload.target_list),
            admin_user,
            conn,
        )
    return {"notification_id": nid, "status": "DRAFT", "message": "Đã lưu bản nháp thông báo."}


@router.put("/admin/notifications/{notification_id}")
def admin_update_notification(
    notification_id: int,
    payload: NotificationUpdateRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    notif = query_one(conn, "SELECT status FROM dbo.Notifications WHERE notification_id = ?", (notification_id,))
    if not notif:
        raise HTTPException(status_code=404, detail="Không tìm thấy thông báo.")

    updates = []
    params = []
    if payload.title is not None:
        updates.append("title = ?")
        params.append(payload.title.strip())
    if payload.content is not None:
        updates.append("content = ?")
        params.append(payload.content.strip())
    if payload.category is not None:
        updates.append("category = ?")
        params.append(payload.category.strip())
    if payload.event_date is not None:
        updates.append("event_date = ?")
        params.append(payload.event_date)
    if notif["status"] != "SENT":
        if payload.target_type is not None:
            updates.append("target_type = ?")
            params.append(_normalize_target_type(payload.target_type))
        if payload.target_list is not None:
            updates.append("target_list = ?")
            params.append(json.dumps(payload.target_list, ensure_ascii=False))

    if updates:
        params.append(notification_id)
        execute(conn, f"UPDATE dbo.Notifications SET {', '.join(updates)} WHERE notification_id = ?", tuple(params), commit=True)
    return admin_notification_detail(notification_id, admin_user, conn)


@router.post("/admin/notifications/{notification_id}/send")
def admin_send_notification(
    notification_id: int,
    payload: SendNotificationRequest,
    admin_user: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    notif = query_one(conn, "SELECT notification_id, status FROM dbo.Notifications WHERE notification_id = ?", (notification_id,))
    if not notif:
        raise HTTPException(status_code=404, detail="Không tìm thấy thông báo.")
    if notif["status"] == "SENT":
        raise HTTPException(status_code=409, detail="Thông báo đã được gửi trước đó.")

    norm_tt = _normalize_target_type(payload.target_type)
    if norm_tt in ("Theo khu", "Theo phòng") and not payload.target_list:
        raise HTTPException(status_code=400, detail="Vui lòng chọn ít nhất 1 khu hoặc phòng nhận thông báo.")

    recipients = _resolve_recipients(conn, norm_tt, payload.target_list)
    cur = conn.cursor()
    for r in recipients:
        cur.execute(
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.NotificationRecipients WHERE notification_id = ? AND user_id = ?)
                INSERT INTO dbo.NotificationRecipients (notification_id, user_id, is_read) VALUES (?, ?, 0)
            """,
            (notification_id, r["user_id"], notification_id, r["user_id"]),
        )
    cur.execute(
        """
        UPDATE dbo.Notifications
        SET status = N'SENT', sent_at = SYSDATETIMEOFFSET(), target_type = ?, target_list = ?, sender_id = ?
        WHERE notification_id = ?
        """,
        (norm_tt, json.dumps(payload.target_list, ensure_ascii=False), int(admin_user["user_id"]), notification_id),
    )
    conn.commit()
    return {
        "notification_id": notification_id,
        "status": "SENT",
        "recipient_count": len(recipients),
        "message": f"Đã gửi thông báo tới {len(recipients)} cư dân.",
    }


@router.delete("/admin/notifications/{notification_id}")
def admin_delete_notification(notification_id: int, _: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    notif = query_one(conn, "SELECT status FROM dbo.Notifications WHERE notification_id = ?", (notification_id,))
    if not notif:
        raise HTTPException(status_code=404, detail="Không tìm thấy thông báo.")
    if notif["status"] == "SENT":
        raise HTTPException(status_code=409, detail="Không thể xóa thông báo đã gửi tới cư dân.")
    execute(conn, "DELETE FROM dbo.Notifications WHERE notification_id = ?", (notification_id,), commit=True)
    return {"message": "Đã xóa bản nháp thông báo."}


# --- ADMIN FEEDBACKS (USER -> ADMIN) ---
@router.get("/admin/feedbacks")
def admin_list_feedbacks(
    status: str | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(10, ge=1, le=1000),
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    where = ["1=1"]
    params: list = []
    if status:
        where.append("rf.status = ?")
        params.append(status.upper())
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(rf.title LIKE ? OR rf.description LIKE ? OR rf.room_code LIKE ? OR u.full_name LIKE ?)")
        params.extend([like, like, like, like])

    where_sql = " WHERE " + " AND ".join(where)
    total = query_scalar(
        conn,
        f"SELECT COUNT_BIG(*) FROM dbo.ResidentFeedbacks rf JOIN dbo.Users u ON u.user_id = rf.user_id {where_sql}",
        tuple(params),
    ) or 0
    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT rf.feedback_id, rf.user_id, rf.room_id, rf.notification_id,
               rf.title, rf.description, rf.room_code, rf.image_url, rf.status,
               rf.admin_reply, rf.created_at, rf.updated_at, rf.resolved_at,
               u.full_name AS resident_name, u.phone AS resident_phone, u.email AS resident_email
        FROM dbo.ResidentFeedbacks rf
        JOIN dbo.Users u ON u.user_id = rf.user_id
        {where_sql}
        ORDER BY CASE WHEN rf.status = N'PENDING' THEN 0 WHEN rf.status = N'IN_PROGRESS' THEN 1 ELSE 2 END,
                 rf.feedback_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )
    pending_count = query_scalar(
        conn, "SELECT COUNT_BIG(*) FROM dbo.ResidentFeedbacks WHERE status IN (N'PENDING', N'IN_PROGRESS')"
    ) or 0
    return {"items": items, "total": total, "page": page, "page_size": page_size, "pending_count": pending_count}


@router.patch("/admin/feedbacks/{feedback_id}/respond")
def admin_respond_feedback(
    feedback_id: int,
    payload: FeedbackRespondRequest,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    fb = query_one(conn, "SELECT feedback_id FROM dbo.ResidentFeedbacks WHERE feedback_id = ?", (feedback_id,))
    if not fb:
        raise HTTPException(status_code=404, detail="Không tìm thấy phản ánh.")
    reply_val = payload.admin_reply.strip() if payload.admin_reply else None
    execute(
        conn,
        """
        UPDATE dbo.ResidentFeedbacks
        SET status = ?,
            admin_reply = ?,
            updated_at = SYSDATETIMEOFFSET(),
            resolved_at = CASE WHEN ? = N'RESOLVED' THEN SYSDATETIMEOFFSET() ELSE NULL END
        WHERE feedback_id = ?
        """,
        (payload.status, reply_val, payload.status, feedback_id),
        commit=True,
    )
    return {"feedback_id": feedback_id, "status": payload.status, "message": "Đã cập nhật trạng thái và phản hồi cư dân."}


# --- USER NOTIFICATIONS & FEEDBACKS ---
def _user_stats(conn: pyodbc.Connection, uid: int) -> dict:
    unread = query_scalar(conn, "SELECT COUNT_BIG(*) FROM dbo.NotificationRecipients WHERE user_id = ? AND is_read = 0", (uid,)) or 0
    total = query_scalar(conn, "SELECT COUNT_BIG(*) FROM dbo.NotificationRecipients WHERE user_id = ?", (uid,)) or 0
    feedback_total = query_scalar(conn, "SELECT COUNT_BIG(*) FROM dbo.ResidentFeedbacks WHERE user_id = ?", (uid,)) or 0
    feedback_pending = query_scalar(
        conn,
        "SELECT COUNT_BIG(*) FROM dbo.ResidentFeedbacks WHERE user_id = ? AND status IN (N'PENDING', N'IN_PROGRESS')",
        (uid,),
    ) or 0
    return {
        "unread": unread,
        "total": total,
        "feedback_total": feedback_total,
        "feedback_pending": feedback_pending,
    }


@router.get("/user/notifications/stats")
def user_notification_stats(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    return _user_stats(conn, int(current_user["user_id"]))


@router.get("/user/notifications")
def user_list_notifications(
    category: str | None = None,
    is_read: bool | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(10, ge=1, le=1000),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    uid = int(current_user["user_id"])
    where = ["nr.user_id = ?"]
    params: list = [uid]
    if category:
        where.append("n.category = ?")
        params.append(category)
    if is_read is not None:
        where.append("nr.is_read = ?")
        params.append(1 if is_read else 0)
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(n.title LIKE ? OR n.content LIKE ?)")
        params.extend([like, like])

    where_sql = " WHERE " + " AND ".join(where)
    total = query_scalar(
        conn,
        f"SELECT COUNT_BIG(*) FROM dbo.NotificationRecipients nr JOIN dbo.Notifications n ON n.notification_id = nr.notification_id {where_sql}",
        tuple(params),
    ) or 0
    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT n.notification_id, n.title, n.content, n.category, n.event_date,
               n.target_type, n.target_list, n.sent_at,
               ISNULL(u.full_name, N'Ban quản lý') AS sender_name,
               nr.is_read, nr.read_at
        FROM dbo.NotificationRecipients nr
        JOIN dbo.Notifications n ON n.notification_id = nr.notification_id
        LEFT JOIN dbo.Users u ON u.user_id = n.sender_id
        {where_sql}
        ORDER BY n.sent_at DESC, n.notification_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )
    return {"items": items, "total": total, "page": page, "page_size": page_size, "stats": _user_stats(conn, uid)}


@router.get("/user/notifications/{notification_id}")
def user_notification_detail(
    notification_id: int,
    mark_read: bool = True,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    uid = int(current_user["user_id"])
    row = query_one(
        conn,
        """
        SELECT n.notification_id, n.title, n.content, n.category, n.event_date,
               n.target_type, n.target_list, n.sent_at,
               ISNULL(u.full_name, N'Ban quản lý') AS sender_name,
               nr.is_read, nr.read_at
        FROM dbo.NotificationRecipients nr
        JOIN dbo.Notifications n ON n.notification_id = nr.notification_id
        LEFT JOIN dbo.Users u ON u.user_id = n.sender_id
        WHERE nr.user_id = ? AND n.notification_id = ?
        """,
        (uid, notification_id),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Thông báo không tồn tại.")
    if mark_read and not row["is_read"]:
        execute(
            conn,
            "UPDATE dbo.NotificationRecipients SET is_read = 1, read_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND notification_id = ?",
            (uid, notification_id),
            commit=True,
        )
        row["is_read"] = True
    return row


@router.patch("/user/notifications/{notification_id}/read")
def user_mark_notification_read(
    notification_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    return user_notification_detail(notification_id, True, current_user, conn)


@router.post("/user/notifications/mark-all-read")
def user_mark_all_read(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    uid = int(current_user["user_id"])
    affected = execute(
        conn,
        "UPDATE dbo.NotificationRecipients SET is_read = 1, read_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND is_read = 0",
        (uid,),
        commit=True,
    )
    return {"marked": affected, "message": f"Đã đánh dấu đã đọc {affected} thông báo."}


@router.post("/user/feedbacks", status_code=201)
def create_feedback(
    payload: FeedbackCreateRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    image_url: str | None = None
    if payload.image_base64:
        ext = os.path.splitext(payload.image_name or ".png")[1].lower()
        if ext not in ALLOWED_IMAGE_EXTS:
            raise HTTPException(status_code=400, detail="Ảnh đính kèm phải có định dạng .jpg, .jpeg hoặc .png.")
        try:
            raw = base64.b64decode(payload.image_base64, validate=True)
        except Exception:
            raise HTTPException(status_code=400, detail="Dữ liệu ảnh base64 không hợp lệ.")
        if not raw or len(raw) > MAX_IMAGE_BYTES:
            raise HTTPException(status_code=400, detail="Ảnh đính kèm phải nhỏ hơn 2 MB.")
        filename = f"fb_{uuid.uuid4().hex[:12]}{ext}"
        with open(os.path.join(UPLOAD_DIR, filename), "wb") as f:
            f.write(raw)
        image_url = f"/api/feedbacks/image/{filename}"

    room_row = query_one(conn, "SELECT room_id FROM dbo.Rooms WHERE room_code = ? AND deleted_at IS NULL", (payload.room_code.strip(),))
    room_id = int(room_row["room_id"]) if room_row else None

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.ResidentFeedbacks (user_id, room_id, notification_id, title, description, room_code, image_url, status)
        OUTPUT INSERTED.feedback_id
        VALUES (?, ?, ?, ?, ?, ?, ?, N'PENDING')
        """,
        (
            int(current_user["user_id"]),
            room_id,
            payload.notification_id,
            payload.title.strip(),
            payload.description.strip(),
            payload.room_code.strip(),
            image_url,
        ),
    )
    fid = int(cur.fetchone()[0])
    conn.commit()
    return {"feedback_id": fid, "status": "PENDING", "image_url": image_url, "message": "Đã gửi phản ánh tới Ban Quản Lý."}


@router.get("/user/feedbacks")
def list_my_feedbacks(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    return query_all(
        conn,
        """
        SELECT feedback_id, user_id, room_id, notification_id, title, description,
               room_code, image_url, status, admin_reply, created_at, updated_at, resolved_at
        FROM dbo.ResidentFeedbacks
        WHERE user_id = ?
        ORDER BY feedback_id DESC
        """,
        (int(current_user["user_id"]),),
    )


@router.get("/feedbacks/image/{filename}")
def get_feedback_image(filename: str):
    safe_name = os.path.basename(filename)
    path = os.path.join(UPLOAD_DIR, safe_name)
    if not os.path.isfile(path):
        raise HTTPException(status_code=404, detail="Không tìm thấy ảnh.")
    return FileResponse(path)
