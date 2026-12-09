"""Admin Users management router (8 full endpoints + KPI stats)."""
from fastapi import APIRouter, Depends, HTTPException, Query
from pydantic import BaseModel, Field
import pyodbc

from core.database import execute, get_db, query_all, query_one, query_scalar
from core.security import hash_password, mask_cccd, require_admin, revoke_all_refresh_tokens

router = APIRouter(prefix="/api/admin/users", tags=["Admin - Users"])


class AdminCreateUserRequest(BaseModel):
    full_name: str = Field(min_length=2, max_length=150)
    email: str = Field(min_length=3, max_length=255)
    password: str = Field(default="Password@123", min_length=6, max_length=256)
    phone: str | None = Field(default=None, max_length=30)
    cccd: str | None = Field(default=None, max_length=20)
    date_of_birth: str | None = None
    gender: str | None = None
    address: str | None = Field(default=None, max_length=300)
    room_id: int | None = None


class AdminUpdateUserRequest(BaseModel):
    full_name: str | None = Field(default=None, min_length=2, max_length=150)
    email: str | None = Field(default=None, max_length=255)
    phone: str | None = Field(default=None, max_length=30)
    cccd: str | None = Field(default=None, max_length=20)
    date_of_birth: str | None = None
    gender: str | None = None
    address: str | None = Field(default=None, max_length=300)


class AssignResidencyRequest(BaseModel):
    room_id: int | None = None


class BulkActionRequest(BaseModel):
    user_ids: list[int] = Field(min_length=1)
    action: str = Field(pattern="^(LOCK|UNLOCK|DELETE)$")


def _fetch_kpi_stats(conn: pyodbc.Connection) -> dict:
    row = query_one(
        conn,
        """
        SELECT COUNT_BIG(*) AS total,
               SUM(CASE WHEN status = N'ACTIVE' THEN 1 ELSE 0 END) AS active,
               SUM(CASE WHEN status = N'LOCKED' THEN 1 ELSE 0 END) AS locked,
               SUM(CASE WHEN YEAR(created_at) = YEAR(SYSDATETIMEOFFSET())
                         AND MONTH(created_at) = MONTH(SYSDATETIMEOFFSET()) THEN 1 ELSE 0 END) AS created_month
        FROM dbo.Users
        WHERE role = N'USER' AND is_deleted = 0
        """,
    )
    return row or {"total": 0, "active": 0, "locked": 0, "created_month": 0}


@router.get("")
def list_users(
    room_id: int | None = None,
    status: str | None = None,
    include_deleted: bool = False,
    search: str | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(20, ge=1, le=1000),
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    where = ["u.role = N'USER'"]
    params: list = []

    if include_deleted:
        where.append("u.is_deleted = 1")
    else:
        where.append("u.is_deleted = 0")

    kw = (search if search is not None else q) or ""
    if kw.strip():
        like = f"%{kw.strip()}%"
        where.append("(u.full_name LIKE ? OR u.email LIKE ? OR u.phone LIKE ? OR u.cccd LIKE ?)")
        params.extend([like, like, like, like])

    if status and not include_deleted:
        where.append("u.status = ?")
        params.append(status.upper())

    if room_id is not None:
        where.append("r.room_id = ?")
        params.append(room_id)

    where_sql = " WHERE " + " AND ".join(where)
    total = query_scalar(
        conn,
        f"""
        SELECT COUNT_BIG(*)
        FROM dbo.Users u
        LEFT JOIN dbo.RoomRegistrations rr ON rr.user_id = u.user_id AND rr.status = N'ACTIVE'
        LEFT JOIN dbo.Rooms r ON r.room_id = rr.room_id
        {where_sql}
        """,
        tuple(params),
    ) or 0

    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT u.user_id, u.username, u.role, u.full_name, u.phone, u.email,
               u.cccd, u.cccd_masked, u.date_of_birth, u.gender, u.address,
               u.email_verified, u.is_active, u.is_deleted, u.status, u.created_at, u.deleted_at,
               r.room_id, r.room_code, rr.move_in_date
        FROM dbo.Users u
        LEFT JOIN dbo.RoomRegistrations rr ON rr.user_id = u.user_id AND rr.status = N'ACTIVE'
        LEFT JOIN dbo.Rooms r ON r.room_id = rr.room_id
        {where_sql}
        ORDER BY u.user_id DESC
        OFFSET ? ROWS FETCH NEXT ? ROWS ONLY
        """,
        tuple(params + [skip, page_size]),
    )
    return {
        "items": items,
        "total": total,
        "page": page,
        "page_size": page_size,
        "stats": _fetch_kpi_stats(conn),
    }


@router.get("/stats")
def user_stats(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return _fetch_kpi_stats(conn)


@router.get("/rooms")
def user_rooms(_: dict = Depends(require_admin), conn: pyodbc.Connection = Depends(get_db)):
    return query_all(
        conn,
        "SELECT room_id, room_code, status FROM dbo.Rooms WHERE deleted_at IS NULL ORDER BY room_code ASC",
    )


@router.post("", status_code=201)
def create_user(
    payload: AdminCreateUserRequest,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    email = payload.email.strip().lower()
    dup = query_one(conn, "SELECT user_id FROM dbo.Users WHERE LOWER(email) = ? AND is_deleted = 0", (email,))
    if dup:
        raise HTTPException(status_code=409, detail="Email đã tồn tại trên hệ thống.")

    username = email.split("@")[0]
    pw_hash = hash_password(payload.password)
    cccd_clean = payload.cccd.strip() if payload.cccd else None
    cccd_masked = mask_cccd(cccd_clean)

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.Users (
            username, email, password_hash, role, full_name, phone, cccd, cccd_masked,
            date_of_birth, gender, address, email_verified, is_active, is_deleted, status
        )
        OUTPUT INSERTED.user_id
        VALUES (?, ?, ?, N'USER', ?, ?, ?, ?, ?, ?, ?, 1, 1, 0, N'ACTIVE')
        """,
        (
            username,
            email,
            pw_hash,
            payload.full_name.strip(),
            payload.phone.strip() if payload.phone else None,
            cccd_clean,
            cccd_masked,
            payload.date_of_birth or None,
            payload.gender.upper() if payload.gender else None,
            payload.address.strip() if payload.address else None,
        ),
    )
    user_id = int(cur.fetchone()[0])

    if payload.room_id:
        _assign_residency_internal(conn, user_id, payload.room_id)
    conn.commit()
    return get_user_detail(user_id, _, conn)


@router.get("/{user_id}")
def get_user_detail(
    user_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    row = query_one(
        conn,
        """
        SELECT u.user_id, u.username, u.role, u.full_name, u.phone, u.email,
               u.cccd, u.cccd_masked, u.date_of_birth, u.gender, u.address, u.avatar_url,
               u.email_verified, u.is_active, u.is_deleted, u.status, u.last_login_at, u.created_at,
               r.room_id, r.room_code, rr.move_in_date
        FROM dbo.Users u
        LEFT JOIN dbo.RoomRegistrations rr ON rr.user_id = u.user_id AND rr.status = N'ACTIVE'
        LEFT JOIN dbo.Rooms r ON r.room_id = rr.room_id
        WHERE u.user_id = ?
        """,
        (user_id,),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")
    return row


@router.put("/{user_id}")
def update_user(
    user_id: int,
    payload: AdminUpdateUserRequest,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    existing = query_one(conn, "SELECT user_id FROM dbo.Users WHERE user_id = ? AND is_deleted = 0", (user_id,))
    if not existing:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")

    updates = []
    params = []
    if payload.full_name is not None:
        updates.append("full_name = ?")
        params.append(payload.full_name.strip())
    if payload.email is not None:
        updates.append("email = ?")
        params.append(payload.email.strip().lower())
    if payload.phone is not None:
        updates.append("phone = ?")
        params.append(payload.phone.strip() or None)
    if payload.cccd is not None:
        cccd_clean = payload.cccd.strip() or None
        updates.append("cccd = ?")
        params.append(cccd_clean)
        updates.append("cccd_masked = ?")
        params.append(mask_cccd(cccd_clean))
    if payload.date_of_birth is not None:
        updates.append("date_of_birth = ?")
        params.append(payload.date_of_birth or None)
    if payload.gender is not None:
        updates.append("gender = ?")
        params.append(payload.gender.strip().upper() or None)
    if payload.address is not None:
        updates.append("address = ?")
        params.append(payload.address.strip() or None)

    if updates:
        updates.append("updated_at = SYSDATETIMEOFFSET()")
        params.append(user_id)
        execute(conn, f"UPDATE dbo.Users SET {', '.join(updates)} WHERE user_id = ?", tuple(params), commit=True)

    return get_user_detail(user_id, _, conn)


def _assign_residency_internal(conn: pyodbc.Connection, user_id: int, room_id: int | None) -> str:
    user = query_one(
        conn,
        "SELECT user_id, full_name, phone, cccd_masked FROM dbo.Users WHERE user_id = ? AND is_deleted = 0",
        (user_id,),
    )
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")

    if room_id is not None:
        room = query_one(conn, "SELECT room_id, room_code FROM dbo.Rooms WHERE room_id = ? AND deleted_at IS NULL", (room_id,))
    else:
        room = query_one(
            conn,
            "SELECT TOP (1) room_id, room_code FROM dbo.Rooms WHERE deleted_at IS NULL ORDER BY CASE WHEN status = N'AVAILABLE' THEN 0 ELSE 1 END, room_id ASC",
        )
    if not room:
        raise HTTPException(status_code=404, detail="Không tìm thấy phòng phù hợp để gán cư trú.")

    # End previous active registration for this user or room
    execute(
        conn,
        "UPDATE dbo.RoomRegistrations SET status = N'ENDED', move_out_date = CAST(GETDATE() AS DATE) WHERE (user_id = ? OR room_id = ?) AND status IN (N'PENDING', N'ACTIVE')",
        (user_id, room["room_id"]),
    )
    execute(
        conn,
        """
        INSERT INTO dbo.RoomRegistrations (room_id, user_id, full_name, phone, cccd_masked, move_in_date, lease_months, status)
        VALUES (?, ?, ?, ?, ?, CAST(GETDATE() AS DATE), 12, N'ACTIVE')
        """,
        (room["room_id"], user_id, user["full_name"], user.get("phone"), user.get("cccd_masked")),
    )
    execute(conn, "UPDATE dbo.Rooms SET status = N'REGISTERED', updated_at = SYSDATETIMEOFFSET() WHERE room_id = ?", (room["room_id"],))
    return str(room["room_code"])


@router.post("/{user_id}/assign-test-residency")
def assign_test_residency(
    user_id: int,
    payload: AssignResidencyRequest | None = None,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    room_code = _assign_residency_internal(conn, user_id, payload.room_id if payload else None)
    conn.commit()
    return {"user_id": user_id, "room_code": room_code, "message": f"Đã thiết lập cư trú phòng {room_code} cho cư dân."}


@router.patch("/{user_id}/toggle-lock")
def toggle_lock_user(
    user_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    user = query_one(conn, "SELECT status FROM dbo.Users WHERE user_id = ? AND is_deleted = 0", (user_id,))
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")

    new_status = "LOCKED" if user["status"] == "ACTIVE" else "ACTIVE"
    is_active = 1 if new_status == "ACTIVE" else 0
    execute(
        conn,
        "UPDATE dbo.Users SET status = ?, is_active = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?",
        (new_status, is_active, user_id),
        commit=True,
    )
    if new_status == "LOCKED":
        revoke_all_refresh_tokens(conn, user_id)
    return {"user_id": user_id, "status": new_status, "message": f"Đã chuyển trạng thái sang {new_status}."}


@router.patch("/{user_id}/verify-email")
def verify_user_email(
    user_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE dbo.Users
        SET email_verified = 1,
            status = CASE WHEN status = N'PENDING' THEN N'ACTIVE' ELSE status END,
            is_active = CASE WHEN status = N'PENDING' THEN 1 ELSE is_active END,
            updated_at = SYSDATETIMEOFFSET()
        WHERE user_id = ? AND is_deleted = 0
        """,
        (user_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân.")
    return {"user_id": user_id, "email_verified": True, "message": "Đã xác minh email cho cư dân."}


@router.delete("/{user_id}")
def delete_user(
    user_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE dbo.Users
        SET status = N'DELETED', is_active = 0, is_deleted = 1,
            deleted_at = SYSDATETIMEOFFSET(), updated_at = SYSDATETIMEOFFSET()
        WHERE user_id = ? AND role = N'USER' AND is_deleted = 0
        """,
        (user_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân để xóa.")
    revoke_all_refresh_tokens(conn, user_id)
    return {"user_id": user_id, "message": "Đã xóa mềm tài khoản cư dân."}


@router.patch("/{user_id}/restore")
def restore_user(
    user_id: int,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE dbo.Users
        SET status = N'ACTIVE', is_active = 1, is_deleted = 0,
            deleted_at = NULL, updated_at = SYSDATETIMEOFFSET()
        WHERE user_id = ? AND role = N'USER' AND is_deleted = 1
        """,
        (user_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy cư dân trong danh sách đã xóa.")
    return {"user_id": user_id, "status": "ACTIVE", "message": "Đã khôi phục tài khoản cư dân."}


@router.post("/bulk-action")
def bulk_action_users(
    payload: BulkActionRequest,
    _: dict = Depends(require_admin),
    conn: pyodbc.Connection = Depends(get_db),
):
    ids = sorted({int(x) for x in payload.user_ids})
    placeholders = ",".join("?" for _ in ids)
    action = payload.action.upper()

    if action == "LOCK":
        affected = execute(
            conn,
            f"UPDATE dbo.Users SET status = N'LOCKED', is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE user_id IN ({placeholders}) AND role = N'USER' AND is_deleted = 0",
            tuple(ids),
            commit=True,
        )
        for uid in ids:
            revoke_all_refresh_tokens(conn, uid)
    elif action == "UNLOCK":
        affected = execute(
            conn,
            f"UPDATE dbo.Users SET status = N'ACTIVE', is_active = 1, updated_at = SYSDATETIMEOFFSET() WHERE user_id IN ({placeholders}) AND role = N'USER' AND is_deleted = 0",
            tuple(ids),
            commit=True,
        )
    else:
        affected = execute(
            conn,
            f"UPDATE dbo.Users SET status = N'DELETED', is_active = 0, is_deleted = 1, deleted_at = SYSDATETIMEOFFSET(), updated_at = SYSDATETIMEOFFSET() WHERE user_id IN ({placeholders}) AND role = N'USER' AND is_deleted = 0",
            tuple(ids),
            commit=True,
        )
        for uid in ids:
            revoke_all_refresh_tokens(conn, uid)

    return {"affected": affected, "action": action, "message": f"Đã thực hiện {action} trên {affected} tài khoản."}
