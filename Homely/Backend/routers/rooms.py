"""Rooms & resident room occupancy router (Admin & User)."""
from datetime import date, datetime
import calendar

from fastapi import APIRouter, Depends, HTTPException, Query
from pydantic import BaseModel, Field
from psycopg2.extensions import connection as PgConnection

from core.database import execute, get_db, query_all, query_one, query_scalar
from core.security import get_current_user, require_admin
from routers.contracts import _check_resident_has_other_contract, expire_overdue_contracts

router = APIRouter(prefix="/api/rooms", tags=["Rooms"])


class RoomCreateRequest(BaseModel):
    room_code: str = Field(min_length=1, max_length=30)
    room_name: str | None = Field(default=None, max_length=100)
    building_block: str = Field(default="A", max_length=50)
    floor_no: int = Field(default=1, ge=1)
    area_m2: float = Field(default=45.0, gt=0)
    rent_price: float = Field(default=5000000.0, ge=0)
    deposit_amount: float = Field(default=5000000.0, ge=0)
    max_occupants: int = Field(default=2, ge=1, le=20)
    amenities: str | None = Field(default=None, max_length=500)
    description: str | None = None


class RoomUpdateRequest(BaseModel):
    room_name: str | None = Field(default=None, max_length=100)
    building_block: str | None = None
    floor_no: int | None = Field(default=None, ge=1)
    area_m2: float | None = Field(default=None, gt=0)
    rent_price: float | None = Field(default=None, ge=0)
    deposit_amount: float | None = Field(default=None, ge=0)
    max_occupants: int | None = Field(default=None, ge=1, le=20)
    amenities: str | None = Field(default=None, max_length=500)
    description: str | None = None


class RoomStatusRequest(BaseModel):
    status: str


@router.get("")
def list_rooms(
    building_block: str | None = None,
    floor_no: int | None = None,
    status: str | None = None,
    q: str | None = None,
    page: int = Query(1, ge=1),
    page_size: int = Query(20, ge=1, le=1000),
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    expire_overdue_contracts(conn)
    where = ["r.deleted_at IS NULL"]
    params: list = []
    if str(current_user["role"]).upper() != "ADMIN":
        where.append("r.current_occupants < r.max_occupants AND r.status <> 'MAINTENANCE'")
    if building_block:
        where.append("r.building_block = %s")
        params.append(building_block)
    if floor_no is not None:
        where.append("r.floor_no = %s")
        params.append(floor_no)
    if status:
        where.append("r.status = %s")
        params.append(status.upper())
    if q and q.strip():
        like = f"%{q.strip()}%"
        where.append("(r.room_code ILIKE %s OR r.room_name ILIKE %s OR r.description ILIKE %s)")
        params.extend([like, like, like])

    where_sql = " WHERE " + " AND ".join(where)
    total = query_scalar(conn, f"SELECT COUNT(*) FROM Rooms r {where_sql}", tuple(params)) or 0
    skip = (page - 1) * page_size
    items = query_all(
        conn,
        f"""
        SELECT r.room_id, r.room_code, r.room_name, r.building_id, r.building_block, r.floor_no,
               r.area_m2, r.rent_price, r.deposit_amount, r.max_occupants, r.current_occupants, r.amenities, r.description,
               r.status, r.created_at, r.updated_at
        FROM Rooms r
        {where_sql}
        ORDER BY r.building_block ASC, r.floor_no ASC, r.room_code ASC
        OFFSET %s LIMIT %s
        """,
        tuple(params + [skip, page_size]),
    )
    return {"items": items, "total": total, "page": page, "page_size": page_size}


@router.get("/stats")
def room_stats(_: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    expire_overdue_contracts(conn)
    row = query_one(
        conn,
        """
        SELECT COUNT(*) AS total_rooms,
               COALESCE(SUM(CASE WHEN status = 'AVAILABLE' THEN 1 ELSE 0 END), 0) AS available_rooms,
               COALESCE(SUM(CASE WHEN status = 'REGISTERED' THEN 1 ELSE 0 END), 0) AS registered_rooms,
               COALESCE(SUM(CASE WHEN status = 'MAINTENANCE' THEN 1 ELSE 0 END), 0) AS maintenance_rooms
        FROM Rooms
        WHERE deleted_at IS NULL
        """,
    )
    return row or {"total_rooms": 0, "available_rooms": 0, "registered_rooms": 0, "maintenance_rooms": 0}


@router.get("/filters")
def room_filters(_: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    blocks = query_all(conn, "SELECT DISTINCT building_block FROM Rooms WHERE deleted_at IS NULL ORDER BY building_block")
    floors = query_all(conn, "SELECT DISTINCT floor_no FROM Rooms WHERE deleted_at IS NULL ORDER BY floor_no")
    return {
        "building_blocks": [b["building_block"] for b in blocks],
        "floors": [f["floor_no"] for f in floors],
    }


@router.get("/me")
def get_my_room(current_user: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    expire_overdue_contracts(conn)
    user_id = int(current_user["user_id"])
    active_contract = query_one(
        conn,
        """
        SELECT contract_id, contract_code, status
        FROM Contracts
        WHERE resident_id = %s
          AND status IN ('Pending_Approval', 'Draft', 'Pending_User_Sign', 'Pending_Admin_Sign', 'Completed', 'Active', 'Expiring_Soon')
        ORDER BY contract_id DESC
        LIMIT 1
        """,
        (user_id,),
    )
    reg = query_one(
        conn,
        """
        SELECT rr.registration_id, rr.room_id, rr.move_in_date, rr.lease_months, rr.status,
               r.room_code, r.room_name, r.building_block, r.floor_no, r.area_m2, r.rent_price,
               r.deposit_amount, r.max_occupants, r.current_occupants, r.amenities, r.description
        FROM RoomRegistrations rr
        JOIN Rooms r ON r.room_id = rr.room_id
        WHERE rr.user_id = %s AND rr.status = 'ACTIVE' AND r.deleted_at IS NULL
        ORDER BY rr.registration_id DESC
        LIMIT 1
        """,
        (user_id,),
    )
    if not reg:
        return {
            "has_room": False,
            "has_active_or_pending_contract": active_contract is not None,
            "active_contract_code": active_contract["contract_code"] if active_contract else None,
            "room": None,
            "members": [],
            "recent_invoices": [],
            "contracts": [],
        }

    members = query_all(
        conn,
        """
        SELECT member_id, full_name, cccd_masked, date_of_birth, relationship
        FROM RegistrationMembers
        WHERE registration_id = %s AND moved_out_at IS NULL
        ORDER BY member_id ASC
        """,
        (reg["registration_id"],),
    )
    recent_invoices = query_all(
        conn,
        """
        SELECT i.invoice_id, i.invoice_code, bc.billing_month, i.total_amount, i.due_date, i.status, i.note
        FROM Invoices i
        JOIN BillingCycles bc ON bc.billing_cycle_id = i.billing_cycle_id
        WHERE i.room_id = %s AND i.user_id = %s AND i.status <> 'CANCELLED'
        ORDER BY i.created_at DESC
        LIMIT 3
        """,
        (reg["room_id"], user_id),
    )
    contracts = query_all(
        conn,
        """
        SELECT contract_id, contract_code, title, start_date, end_date, monthly_price, status
        FROM Contracts
        WHERE room_id = %s AND resident_id = %s
        ORDER BY contract_id DESC
        """,
        (reg["room_id"], user_id),
    )
    return {
        "has_room": True,
        "has_active_or_pending_contract": active_contract is not None,
        "active_contract_code": active_contract["contract_code"] if active_contract else None,
        "room": reg,
        "members": members,
        "recent_invoices": recent_invoices,
        "contracts": contracts,
    }


@router.get("/{room_id}")
def get_room_detail(room_id: int, _: dict = Depends(get_current_user), conn: PgConnection = Depends(get_db)):
    row = query_one(
        conn,
        """
        SELECT room_id, room_code, room_name, building_id, building_block, floor_no,
               area_m2, rent_price, deposit_amount, max_occupants, current_occupants, amenities, description,
               status, created_at, updated_at
        FROM Rooms
        WHERE room_id = %s AND deleted_at IS NULL
        """,
        (room_id,),
    )
    if not row:
        raise HTTPException(status_code=404, detail="Không tìm thấy phòng.")
    return row


@router.post("", status_code=201)
def create_room(payload: RoomCreateRequest, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    code = payload.room_code.strip().upper()
    dup = query_one(conn, "SELECT room_id FROM Rooms WHERE room_code = %s AND deleted_at IS NULL", (code,))
    if dup:
        raise HTTPException(status_code=409, detail=f"Mã phòng {code} đã tồn tại.")

    bld = query_one(conn, "SELECT building_id FROM Buildings WHERE building_code = %s LIMIT 1", (payload.building_block.strip(),))
    bld_id = bld["building_id"] if bld else None

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO Rooms (room_code, room_name, building_id, building_block, floor_no, area_m2, rent_price, deposit_amount, max_occupants, amenities, description, status)
        VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s, 'AVAILABLE')
        RETURNING room_id
        """,
        (
            code,
            payload.room_name.strip() if payload.room_name else f"Phòng {code}",
            bld_id,
            payload.building_block.strip(),
            payload.floor_no,
            payload.area_m2,
            payload.rent_price,
            payload.deposit_amount,
            payload.max_occupants,
            payload.amenities.strip() if payload.amenities else None,
            payload.description,
        ),
    )
    room_id = int(cur.fetchone()[0])
    conn.commit()
    return get_room_detail(room_id, _, conn)


@router.put("/{room_id}")
def update_room(
    room_id: int,
    payload: RoomUpdateRequest,
    _: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    updates = []
    params = []
    for field in ("room_name", "building_block", "floor_no", "area_m2", "rent_price", "deposit_amount", "max_occupants", "amenities", "description"):
        val = getattr(payload, field)
        if val is not None:
            updates.append(f"{field} = %s")
            params.append(val)

    if updates:
        updates.append("updated_at = NOW()")
        params.append(room_id)
        affected = execute(
            conn,
            f"UPDATE Rooms SET {', '.join(updates)} WHERE room_id = %s AND deleted_at IS NULL",
            tuple(params),
            commit=True,
        )
        if not affected:
            raise HTTPException(status_code=404, detail="Không tìm thấy phòng.")
    return get_room_detail(room_id, _, conn)


@router.patch("/{room_id}/status")
def update_room_status(
    room_id: int,
    payload: RoomStatusRequest,
    _: dict = Depends(require_admin),
    conn: PgConnection = Depends(get_db),
):
    st = payload.status.strip().upper()
    if st not in ("AVAILABLE", "REGISTERED", "MAINTENANCE"):
        raise HTTPException(status_code=400, detail="Trạng thái phòng phải là AVAILABLE, REGISTERED hoặc MAINTENANCE.")
    affected = execute(
        conn,
        "UPDATE Rooms SET status = %s, updated_at = NOW() WHERE room_id = %s AND deleted_at IS NULL",
        (st, room_id),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy phòng.")
    return {"room_id": room_id, "status": st, "message": f"Đã chuyển trạng thái phòng sang {st}."}


@router.delete("/{room_id}")
def delete_room(room_id: int, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    active_reg = query_one(
        conn,
        "SELECT registration_id FROM RoomRegistrations WHERE room_id = %s AND status IN ('PENDING', 'ACTIVE')",
        (room_id,),
    )
    if active_reg:
        raise HTTPException(status_code=409, detail="Không thể xóa phòng đang có cư dân ở hoặc đang chờ duyệt.")
    affected = execute(
        conn,
        "UPDATE Rooms SET deleted_at = NOW(), updated_at = NOW() WHERE room_id = %s AND deleted_at IS NULL",
        (room_id,),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy phòng.")
    return {"message": "Đã xóa phòng."}


@router.get("/{room_id}/residents")
def get_room_residents(room_id: int, _: dict = Depends(require_admin), conn: PgConnection = Depends(get_db)):
    residents = query_all(
        conn,
        """
        SELECT rr.registration_id, rr.user_id, u.full_name, u.email, u.phone, u.cccd_masked, rr.move_in_date, rr.status
        FROM RoomRegistrations rr
        JOIN Users u ON u.user_id = rr.user_id
        WHERE rr.room_id = %s AND rr.status = 'ACTIVE'
        """,
        (room_id,),
    )
    contracts = query_all(
        conn,
        """
        SELECT c.contract_id, c.contract_code, c.title, u.full_name AS resident_name, c.start_date, c.end_date, c.status
        FROM Contracts c
        JOIN Users u ON u.user_id = c.resident_id
        WHERE c.room_id = %s
        ORDER BY c.contract_id DESC
        """,
        (room_id,),
    )
    return {"items": residents, "total": len(residents), "contracts": contracts}


class RegisterRoomRequest(BaseModel):
    lease_months: int = 6
    move_in_date: str | None = None


@router.post("/{room_id}/register", status_code=201)
def register_room_for_user(
    room_id: int,
    payload: RegisterRoomRequest,
    current_user: dict = Depends(get_current_user),
    conn: PgConnection = Depends(get_db),
):
    """Cư dân gửi yêu cầu thuê phòng còn trống (6–24 tháng, chờ Admin duyệt tạo hợp đồng)."""
    expire_overdue_contracts(conn)
    if payload.lease_months < 6 or payload.lease_months > 24:
        raise HTTPException(status_code=400, detail="Số tháng thuê phải từ 6 đến 24 tháng (tối thiểu 6 tháng, tối đa 24 tháng).")
    user_id = int(current_user["user_id"])

    _check_resident_has_other_contract(conn, user_id)

    existing_reg = query_one(
        conn,
        "SELECT registration_id FROM RoomRegistrations WHERE user_id = %s AND status IN ('PENDING', 'ACTIVE') LIMIT 1",
        (user_id,),
    )
    if existing_reg:
        raise HTTPException(status_code=409, detail="Bạn đã có đăng ký phòng đang hoạt động hoặc chờ duyệt. Mỗi cư dân chỉ được thuê 1 phòng.")

    room = query_one(
        conn,
        "SELECT room_id, room_code, rent_price, deposit_amount, max_occupants, current_occupants, status FROM Rooms WHERE room_id = %s AND deleted_at IS NULL",
        (room_id,),
    )
    if not room:
        raise HTTPException(status_code=404, detail="Không tìm thấy phòng.")
    if room["status"] == "MAINTENANCE" or int(room["current_occupants"]) >= int(room["max_occupants"]):
        raise HTTPException(status_code=409, detail="Phòng đã đủ số người tối đa hoặc đang bảo trì.")

    move_in = date.today()
    if payload.move_in_date:
        try:
            move_in = datetime.strptime(payload.move_in_date.strip()[:10], "%Y-%m-%d").date()
        except ValueError:
            raise HTTPException(status_code=400, detail="Ngày dọn vào không hợp lệ (YYYY-MM-DD).")

    m = move_in.month - 1 + payload.lease_months
    end_y = move_in.year + m // 12
    end_m = m % 12 + 1
    end_d = date(end_y, end_m, min(move_in.day, calendar.monthrange(end_y, end_m)[1]))

    admin_row = query_one(conn, "SELECT user_id FROM Users WHERE role = 'ADMIN' AND deleted_at IS NULL ORDER BY user_id ASC LIMIT 1")
    if not admin_row:
        raise HTTPException(status_code=500, detail="Không tìm thấy tài khoản Admin để tạo hợp đồng.")
    admin_id = int(admin_row["user_id"])

    u_row = query_one(conn, "SELECT full_name, phone, cccd_masked FROM Users WHERE user_id = %s", (user_id,))
    cur = conn.cursor()
    contract_code = f"HD-{datetime.now().strftime('%Y%m%d%H%M%S')}"
    terms = (
        f"Điều 1: Bên A (Ban Quản Lý) cho Bên B ({u_row['full_name']}) thuê phòng {room['room_code']}.\n"
        f"Điều 2: Thời hạn thuê {payload.lease_months} tháng từ {move_in.isoformat()} đến {end_d.isoformat()}.\n"
        f"Điều 3: Giá thuê {int(float(room['rent_price'])):,} VNĐ/tháng."
    )
    cur.execute(
        """
        INSERT INTO Contracts (
            contract_code, title, contract_type, room_id, registration_id, admin_id, resident_id,
            start_date, end_date, lease_months, monthly_price, deposit_amount, payment_cycle_months, terms_content, status
        )
        VALUES (%s, %s, 'LEASE', %s, NULL, %s, %s, %s, %s, %s, %s, %s, 1, %s, 'Pending_Approval')
        RETURNING contract_id
        """,
        (
            contract_code,
            f"Yêu cầu thuê phòng {room['room_code']} ({payload.lease_months} tháng)",
            room_id,
            admin_id,
            user_id,
            move_in,
            end_d,
            payload.lease_months,
            room["rent_price"],
            room["deposit_amount"],
            terms,
        ),
    )
    contract_id = int(cur.fetchone()[0])
    conn.commit()
    return {
        "message": f"Đã gửi yêu cầu thuê phòng {room['room_code']} ({payload.lease_months} tháng). Vui lòng chờ Admin duyệt tạo hợp đồng.",
        "contract_id": contract_id,
        "contract_code": contract_code,
    }
