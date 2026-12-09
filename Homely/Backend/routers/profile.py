"""Profile router dùng chung cho ADMIN & USER (JWT).

Endpoints chính:
  GET  /api/profile/me                               -> Hồ sơ chi tiết (Users + UserProfiles)
  PUT  /api/profile/me                               -> Cập nhật toàn bộ hồ sơ
  POST /api/profile/me/upload-image                  -> Upload ảnh giấy tờ (multipart/form-data)
  GET  /api/profile/images/{user_id}/{filename}      -> Tải ảnh giấy tờ (PictureBox WinForms)
  POST /api/profile/change-password/request-otp      -> Kiểm tra mật khẩu cũ + gửi OTP qua email
  POST /api/profile/change-password/confirm          -> Xác thực OTP + đổi mật khẩu
Giữ tương thích: GET/PUT /api/profile, POST /api/profile/change-password, sessions, cccd/upload.
"""
import base64
from datetime import date, datetime, timedelta, timezone
from email.message import EmailMessage
from pathlib import Path
import re
import secrets
import smtplib
import uuid

from fastapi import APIRouter, Depends, File, Form, HTTPException, Request, UploadFile
from fastapi.responses import FileResponse
from pydantic import BaseModel, Field
import pyodbc

from core.config import settings
from core.database import execute, get_db, query_all, query_one
from core.security import (
    create_access_token,
    create_refresh_token,
    get_current_user,
    hash_password,
    hash_token,
    mask_cccd,
    revoke_access_token,
    revoke_all_refresh_tokens,
    store_refresh_token,
    verify_password,
)

router = APIRouter(prefix="/api/profile", tags=["Profile"])

PROFILE_UPLOAD_DIR: Path = settings.UPLOAD_DIR / "profiles"
OTP_TTL_MINUTES = 5
OTP_MAX_ATTEMPTS = 5
ALLOWED_IMAGE_EXT = {".jpg", ".jpeg", ".png"}
MAX_IMAGE_BYTES = 8 * 1024 * 1024

DOC_TYPE_COLUMNS = {
    "cccd_front": "cccd_front_image",
    "cccd_back": "cccd_back_image",
    "driver_license": "driver_license_image",
    "vehicle_plate": "vehicle_plate_image",
}

GENDER_TO_VI = {"MALE": "Nam", "FEMALE": "Nữ", "OTHER": "Khác"}
GENDER_TO_CODE = {"nam": "MALE", "nữ": "FEMALE", "nu": "FEMALE", "khác": "OTHER", "khac": "OTHER"}

PROFILE_TEXT_FIELDS: dict[str, int] = {
    "full_name": 150,
    "gender": 20,
    "ethnicity": 50,
    "religion": 50,
    "nationality": 80,
    "marital_status": 40,
    "email": 150,
    "phone": 20,
    "place_of_birth": 150,
    "perm_country": 80,
    "perm_province": 100,
    "perm_ward": 100,
    "perm_street": 200,
    "temp_address": 300,
    "cccd": 20,
    "driver_license_no": 30,
    "license_plate": 30,
    "bank_account_no": 50,
    "bank_name": 100,
    "bank_branch": 150,
}


# ============================================================================
# Schemas
# ============================================================================
class ProfileUpdateRequest(BaseModel):
    full_name: str | None = Field(default=None, max_length=150)
    date_of_birth: str | None = None
    gender: str | None = Field(default=None, max_length=20)
    ethnicity: str | None = Field(default=None, max_length=50)
    religion: str | None = Field(default=None, max_length=50)
    nationality: str | None = Field(default=None, max_length=80)
    marital_status: str | None = Field(default=None, max_length=40)
    email: str | None = Field(default=None, max_length=150)
    phone: str | None = Field(default=None, max_length=20)
    place_of_birth: str | None = Field(default=None, max_length=150)
    perm_country: str | None = Field(default=None, max_length=80)
    perm_province: str | None = Field(default=None, max_length=100)
    perm_ward: str | None = Field(default=None, max_length=100)
    perm_street: str | None = Field(default=None, max_length=200)
    temp_address: str | None = Field(default=None, max_length=300)
    cccd: str | None = Field(default=None, max_length=20)
    driver_license_no: str | None = Field(default=None, max_length=30)
    license_plate: str | None = Field(default=None, max_length=30)
    bank_account_no: str | None = Field(default=None, max_length=50)
    bank_name: str | None = Field(default=None, max_length=100)
    bank_branch: str | None = Field(default=None, max_length=150)
    # Trường cũ (tương thích ngược)
    address: str | None = Field(default=None, max_length=300)
    avatar_url: str | None = Field(default=None, max_length=500)


class ChangePasswordRequest(BaseModel):
    current_password: str = Field(min_length=1, max_length=256)
    new_password: str = Field(min_length=6, max_length=256)


class RequestOtpRequest(BaseModel):
    old_password: str = Field(min_length=1, max_length=256)


class ConfirmChangePasswordRequest(BaseModel):
    old_password: str = Field(min_length=1, max_length=256)
    new_password: str = Field(min_length=1, max_length=256)
    otp_code: str = Field(min_length=6, max_length=6)


class CccdUploadRequest(BaseModel):
    side: str = Field(pattern="^(front|back|truoc|sau)$")
    image_base64: str
    file_name: str = "cccd.png"


# ============================================================================
# Helpers
# ============================================================================
def _ensure_profile_row(conn: pyodbc.Connection, user_id: int) -> None:
    """Tạo bản ghi UserProfiles (1-1) từ dữ liệu Users nếu chưa có."""
    execute(
        conn,
        """
        IF NOT EXISTS (SELECT 1 FROM dbo.UserProfiles WHERE user_id = ?)
            INSERT INTO dbo.UserProfiles (user_id, full_name, date_of_birth, gender, email, phone, cccd, temp_address, nationality, perm_country)
            SELECT u.user_id, u.full_name, u.date_of_birth,
                   CASE u.gender WHEN N'MALE' THEN N'Nam' WHEN N'FEMALE' THEN N'Nữ' WHEN N'OTHER' THEN N'Khác' ELSE NULL END,
                   u.email, LEFT(u.phone, 20), u.cccd, u.address, N'Việt Nam', N'Việt Nam'
            FROM dbo.Users u WHERE u.user_id = ?
        """,
        (user_id, user_id),
        commit=True,
    )


def _clean(value: str | None) -> str | None:
    if value is None:
        return None
    v = value.strip()
    return v or None


def _normalize_gender(value: str | None) -> str | None:
    v = _clean(value)
    if v is None:
        return None
    upper = v.upper()
    if upper in GENDER_TO_VI:
        return GENDER_TO_VI[upper]
    lower = v.lower()
    if lower in ("nam",):
        return "Nam"
    if lower in ("nữ", "nu"):
        return "Nữ"
    if lower in ("khác", "khac"):
        return "Khác"
    raise HTTPException(status_code=400, detail="Giới tính phải là Nam, Nữ hoặc Khác.")


def _parse_date(value: str | None) -> date | None:
    v = _clean(value)
    if v is None:
        return None
    for fmt in ("%Y-%m-%d", "%d/%m/%Y", "%Y-%m-%dT%H:%M:%S"):
        try:
            return datetime.strptime(v[:19] if "T" in v else v, fmt).date()
        except ValueError:
            continue
    raise HTTPException(status_code=400, detail="Ngày sinh không hợp lệ (định dạng yyyy-MM-dd).")


def _validate_password_strength(pw: str) -> None:
    errors = []
    if len(pw) < 8:
        errors.append("tối thiểu 8 ký tự")
    if not re.search(r"[A-Z]", pw):
        errors.append("ít nhất 1 chữ hoa")
    if not re.search(r"[a-z]", pw):
        errors.append("ít nhất 1 chữ thường")
    if not re.search(r"\d", pw):
        errors.append("ít nhất 1 chữ số")
    if not re.search(r"[^A-Za-z0-9]", pw):
        errors.append("ít nhất 1 ký tự đặc biệt")
    if errors:
        raise HTTPException(status_code=400, detail="Mật khẩu mới chưa đủ mạnh: " + ", ".join(errors) + ".")


def _mask_email(email: str) -> str:
    if "@" not in email:
        return email
    name, domain = email.split("@", 1)
    visible = name[:3] if len(name) > 3 else name[:1]
    return f"{visible}{'*' * max(len(name) - len(visible), 2)}@{domain}"


def _send_otp_email(to_email: str, full_name: str, otp: str) -> None:
    msg = EmailMessage()
    msg["Subject"] = "[Homely] Mã OTP xác nhận đổi mật khẩu"
    msg["From"] = settings.SMTP_FROM or settings.SMTP_USER
    msg["To"] = to_email
    msg.set_content(
        f"Xin chào {full_name},\n\n"
        f"Mã OTP xác nhận đổi mật khẩu tài khoản Homely của bạn là: {otp}\n"
        f"Mã có hiệu lực trong {OTP_TTL_MINUTES} phút. Tuyệt đối không chia sẻ mã này cho bất kỳ ai.\n\n"
        "Nếu bạn không yêu cầu đổi mật khẩu, vui lòng bỏ qua email này.\n\n"
        "Trân trọng,\nBan Quản Lý Homely"
    )
    with smtplib.SMTP(settings.SMTP_HOST, settings.SMTP_PORT, timeout=20) as smtp:
        smtp.ehlo()
        smtp.starttls()
        smtp.ehlo()
        smtp.login(settings.SMTP_USER, settings.SMTP_PASSWORD)
        smtp.send_message(msg)


def _load_profile(conn: pyodbc.Connection, user_id: int) -> dict:
    _ensure_profile_row(conn, user_id)
    profile = query_one(
        conn,
        """
        SELECT u.user_id, u.username, u.email AS account_email, u.role, u.cccd_masked,
               u.address, u.avatar_url, u.cccd_front_url, u.cccd_back_url,
               u.certificate_serial, u.is_active, u.status, u.last_login_at, u.created_at,
               COALESCE(p.full_name, u.full_name) AS full_name,
               COALESCE(p.date_of_birth, u.date_of_birth) AS date_of_birth,
               p.gender, p.ethnicity, p.religion, p.nationality, p.marital_status,
               COALESCE(p.email, u.email) AS email,
               COALESCE(p.phone, u.phone) AS phone,
               p.place_of_birth,
               p.perm_country, p.perm_province, p.perm_ward, p.perm_street, p.temp_address,
               COALESCE(p.cccd, u.cccd) AS cccd,
               p.cccd_front_image, p.cccd_back_image,
               p.driver_license_no, p.driver_license_image,
               p.license_plate, p.vehicle_plate_image,
               p.bank_account_no, p.bank_name, p.bank_branch,
               p.updated_at
        FROM dbo.Users u
        LEFT JOIN dbo.UserProfiles p ON p.user_id = u.user_id
        WHERE u.user_id = ? AND u.deleted_at IS NULL
        """,
        (user_id,),
    )
    if not profile:
        raise HTTPException(status_code=404, detail="Không tìm thấy hồ sơ.")

    active_room = query_one(
        conn,
        """
        SELECT TOP (1) r.room_id, r.room_code, r.building_block, r.floor_no, rr.move_in_date
        FROM dbo.RoomRegistrations rr
        JOIN dbo.Rooms r ON r.room_id = rr.room_id
        WHERE rr.user_id = ? AND rr.status = N'ACTIVE'
        ORDER BY rr.registration_id DESC
        """,
        (user_id,),
    )
    profile["current_room"] = active_room
    return profile


# ============================================================================
# Hồ sơ cá nhân
# ============================================================================
@router.get("")
@router.get("/me")
def get_my_profile(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    return _load_profile(conn, int(current_user["user_id"]))


@router.put("")
@router.put("/me")
def update_my_profile(
    payload: ProfileUpdateRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    user_id = int(current_user["user_id"])
    _ensure_profile_row(conn, user_id)
    data = payload.model_dump(exclude_unset=True)

    # Tương thích ngược: "address" cũ -> temp_address
    if "address" in data and "temp_address" not in data:
        data["temp_address"] = data["address"]

    if "full_name" in data:
        fn = _clean(data["full_name"])
        if not fn or len(fn) < 2:
            raise HTTPException(status_code=400, detail="Họ tên phải có ít nhất 2 ký tự.")
    if "email" in data and _clean(data["email"]):
        if not re.fullmatch(r"[^@\s]+@[^@\s]+\.[^@\s]+", data["email"].strip()):
            raise HTTPException(status_code=400, detail="Mail cá nhân không hợp lệ.")
    if "phone" in data and _clean(data["phone"]):
        if not re.fullmatch(r"[0-9+\-\s().]{8,20}", data["phone"].strip()):
            raise HTTPException(status_code=400, detail="Số điện thoại không hợp lệ.")
    if "cccd" in data and _clean(data["cccd"]):
        if not re.fullmatch(r"\d{9,12}", data["cccd"].strip()):
            raise HTTPException(status_code=400, detail="Số CCCD phải gồm 9-12 chữ số.")

    sets: list[str] = []
    params: list = []
    for field, max_len in PROFILE_TEXT_FIELDS.items():
        if field not in data:
            continue
        value = _normalize_gender(data[field]) if field == "gender" else _clean(data[field])
        if value is not None and len(value) > max_len:
            raise HTTPException(status_code=400, detail=f"Trường {field} vượt quá {max_len} ký tự.")
        sets.append(f"{field} = ?")
        params.append(value)
    dob = None
    if "date_of_birth" in data:
        dob = _parse_date(data["date_of_birth"])
        if dob and dob > date.today():
            raise HTTPException(status_code=400, detail="Ngày sinh không được lớn hơn ngày hiện tại.")
        sets.append("date_of_birth = ?")
        params.append(dob)

    try:
        if sets:
            sets.append("updated_at = SYSDATETIMEOFFSET()")
            execute(conn, f"UPDATE dbo.UserProfiles SET {', '.join(sets)} WHERE user_id = ?", tuple(params + [user_id]))

        # Đồng bộ các trường cốt lõi sang dbo.Users (để các module khác hiển thị thống nhất)
        u_sets: list[str] = []
        u_params: list = []
        if "full_name" in data:
            u_sets.append("full_name = ?")
            u_params.append(_clean(data["full_name"]))
        if "date_of_birth" in data:
            u_sets.append("date_of_birth = ?")
            u_params.append(dob)
        if "gender" in data:
            g = _normalize_gender(data["gender"])
            u_sets.append("gender = ?")
            u_params.append(GENDER_TO_CODE.get(g.lower()) if g else None)
        if "phone" in data:
            u_sets.append("phone = ?")
            u_params.append(_clean(data["phone"]))
        if "cccd" in data:
            c = _clean(data["cccd"])
            u_sets.append("cccd = ?")
            u_params.append(c)
            u_sets.append("cccd_masked = ?")
            u_params.append(mask_cccd(c))
        if "temp_address" in data:
            u_sets.append("address = ?")
            u_params.append(_clean(data["temp_address"]))
        if "avatar_url" in data:
            u_sets.append("avatar_url = ?")
            u_params.append(_clean(data["avatar_url"]))
        if u_sets:
            u_sets.append("updated_at = SYSDATETIMEOFFSET()")
            execute(conn, f"UPDATE dbo.Users SET {', '.join(u_sets)} WHERE user_id = ?", tuple(u_params + [user_id]))
        conn.commit()
    except pyodbc.IntegrityError as exc:
        conn.rollback()
        if "UX_Users_phone" in str(exc):
            raise HTTPException(status_code=409, detail="Số điện thoại đã được sử dụng bởi tài khoản khác.")
        raise HTTPException(status_code=400, detail=f"Dữ liệu không hợp lệ: {exc}")

    return _load_profile(conn, user_id)


@router.post("/me/upload-image")
async def upload_profile_image(
    doc_type: str = Form(...),
    file: UploadFile = File(...),
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    user_id = int(current_user["user_id"])
    doc_type = (doc_type or "").strip().lower()
    column = DOC_TYPE_COLUMNS.get(doc_type)
    if not column:
        raise HTTPException(status_code=400, detail="doc_type phải thuộc {cccd_front, cccd_back, driver_license, vehicle_plate}.")

    ext = Path(file.filename or "").suffix.lower()
    if ext not in ALLOWED_IMAGE_EXT:
        raise HTTPException(status_code=400, detail="Chỉ chấp nhận ảnh .jpg, .jpeg hoặc .png.")
    raw = await file.read()
    if not raw:
        raise HTTPException(status_code=400, detail="File ảnh rỗng.")
    if len(raw) > MAX_IMAGE_BYTES:
        raise HTTPException(status_code=413, detail="Ảnh vượt quá dung lượng tối đa 8MB.")
    is_png = raw[:8] == b"\x89PNG\r\n\x1a\n"
    is_jpg = raw[:3] == b"\xff\xd8\xff"
    if not (is_png or is_jpg):
        raise HTTPException(status_code=400, detail="Nội dung file không phải ảnh JPG/PNG hợp lệ.")

    _ensure_profile_row(conn, user_id)
    old = query_one(conn, f"SELECT {column} AS path FROM dbo.UserProfiles WHERE user_id = ?", (user_id,))

    user_dir = PROFILE_UPLOAD_DIR / str(user_id)
    user_dir.mkdir(parents=True, exist_ok=True)
    filename = f"{doc_type}_{uuid.uuid4().hex[:10]}{'.png' if is_png else '.jpg'}"
    (user_dir / filename).write_bytes(raw)
    url = f"/api/profile/images/{user_id}/{filename}"

    execute(
        conn,
        f"UPDATE dbo.UserProfiles SET {column} = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?",
        (url, user_id),
        commit=True,
    )
    if doc_type in ("cccd_front", "cccd_back"):
        legacy_col = "cccd_front_url" if doc_type == "cccd_front" else "cccd_back_url"
        execute(conn, f"UPDATE dbo.Users SET {legacy_col} = ? WHERE user_id = ?", (url, user_id), commit=True)

    # Xóa ảnh cũ (không xóa ảnh mẫu *_sample.*)
    old_path = (old or {}).get("path") or ""
    prefix = f"/api/profile/images/{user_id}/"
    if old_path.startswith(prefix):
        old_name = old_path[len(prefix):]
        if "_sample" not in old_name and "/" not in old_name and "\\" not in old_name:
            try:
                (user_dir / old_name).unlink(missing_ok=True)
            except OSError:
                pass

    return {"doc_type": doc_type, "column": column, "url": url, "message": "Đã tải ảnh lên thành công."}


@router.get("/images/{user_id}/{filename}")
def get_profile_image(user_id: int, filename: str):
    """Trả ảnh giấy tờ cho PictureBox WinForms (tên file được kiểm tra chống path traversal)."""
    if not re.fullmatch(r"[A-Za-z0-9_\-]+\.(png|jpg|jpeg)", filename, flags=re.IGNORECASE):
        raise HTTPException(status_code=400, detail="Tên file không hợp lệ.")
    base = (PROFILE_UPLOAD_DIR / str(user_id)).resolve()
    path = (base / filename).resolve()
    if base not in path.parents or not path.is_file():
        raise HTTPException(status_code=404, detail="Không tìm thấy ảnh.")
    media = "image/png" if path.suffix.lower() == ".png" else "image/jpeg"
    return FileResponse(str(path), media_type=media)


# ============================================================================
# Đổi mật khẩu có OTP
# ============================================================================
@router.post("/change-password/request-otp")
def request_change_password_otp(
    payload: RequestOtpRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    user_id = int(current_user["user_id"])
    row = query_one(conn, "SELECT password_hash, email, full_name FROM dbo.Users WHERE user_id = ?", (user_id,))
    if not row or not verify_password(payload.old_password, row["password_hash"]):
        raise HTTPException(status_code=400, detail="Mật khẩu hiện tại không chính xác.")
    to_email = (row.get("email") or "").strip()
    if not to_email:
        raise HTTPException(status_code=400, detail="Tài khoản chưa có email để nhận mã OTP.")

    # Chống spam: tối thiểu 60 giây giữa 2 lần gửi
    last = query_one(
        conn,
        """
        SELECT TOP (1) DATEDIFF(SECOND, created_at, SYSDATETIMEOFFSET()) AS age_sec
        FROM dbo.OtpVerifications
        WHERE user_id = ? AND purpose = N'CHANGE_PASSWORD'
        ORDER BY otp_id DESC
        """,
        (user_id,),
    )
    if last and last.get("age_sec") is not None and int(last["age_sec"]) < 60:
        wait = 60 - int(last["age_sec"])
        raise HTTPException(status_code=429, detail=f"Vui lòng chờ {wait} giây trước khi gửi lại mã OTP.")

    otp = f"{secrets.randbelow(1_000_000):06d}"
    expires_at = datetime.now(timezone.utc) + timedelta(minutes=OTP_TTL_MINUTES)

    # Vô hiệu các OTP cũ chưa dùng
    execute(
        conn,
        "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND purpose = N'CHANGE_PASSWORD' AND consumed_at IS NULL",
        (user_id,),
    )
    execute(
        conn,
        """
        INSERT INTO dbo.OtpVerifications (user_id, purpose, channel, destination, code_hash, expires_at)
        VALUES (?, N'CHANGE_PASSWORD', N'EMAIL', ?, ?, ?)
        """,
        (user_id, to_email, hash_token(otp), expires_at),
        commit=True,
    )

    result = {
        "message": "",
        "email": to_email,
        "email_masked": _mask_email(to_email),
        "expires_in_seconds": OTP_TTL_MINUTES * 60,
        "resend_after_seconds": 60,
        "email_sent": False,
    }

    smtp_ready = bool(settings.SMTP_USER and settings.SMTP_PASSWORD)
    send_error = None
    if smtp_ready:
        try:
            _send_otp_email(to_email, row.get("full_name") or to_email, otp)
            result["email_sent"] = True
        except Exception as exc:  # noqa: BLE001
            send_error = str(exc)

    if result["email_sent"]:
        result["message"] = f"Đã gửi mã OTP tới {to_email}. Mã có hiệu lực {OTP_TTL_MINUTES} phút."
        return result

    # Không gửi được email
    if not settings.OTP_ENABLED:
        result["debug_otp"] = otp
        reason = (
            "SMTP_PASSWORD đang để trống - vui lòng cấu hình Gmail App Password trong Backend/.env."
            if not smtp_ready
            else f"Gửi email thất bại ({send_error})."
        )
        result["message"] = f"{reason} Chế độ test (OTP_ENABLED=false): mã OTP được trả về trong trường debug_otp."
        return result

    execute(
        conn,
        "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND purpose = N'CHANGE_PASSWORD' AND consumed_at IS NULL",
        (user_id,),
        commit=True,
    )
    if not smtp_ready:
        raise HTTPException(status_code=503, detail="Máy chủ chưa cấu hình SMTP (SMTP_USER/SMTP_PASSWORD - Gmail App Password) trong Backend/.env.")
    raise HTTPException(status_code=502, detail=f"Không gửi được email OTP: {send_error}")


@router.post("/change-password/confirm")
def confirm_change_password(
    payload: ConfirmChangePasswordRequest,
    request: Request,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    user_id = int(current_user["user_id"])
    row = query_one(conn, "SELECT password_hash, role, full_name FROM dbo.Users WHERE user_id = ?", (user_id,))
    if not row or not verify_password(payload.old_password, row["password_hash"]):
        raise HTTPException(status_code=400, detail="Mật khẩu hiện tại không chính xác.")

    code = payload.otp_code.strip()
    if not re.fullmatch(r"\d{6}", code):
        raise HTTPException(status_code=400, detail="Mã OTP phải gồm 6 chữ số.")

    otp_row = query_one(
        conn,
        """
        SELECT TOP (1) otp_id, code_hash, attempt_count,
               CASE WHEN expires_at > SYSDATETIMEOFFSET() THEN 1 ELSE 0 END AS is_valid
        FROM dbo.OtpVerifications
        WHERE user_id = ? AND purpose = N'CHANGE_PASSWORD' AND consumed_at IS NULL
        ORDER BY otp_id DESC
        """,
        (user_id,),
    )
    if not otp_row:
        raise HTTPException(status_code=400, detail="Chưa có mã OTP hợp lệ. Vui lòng bấm 'Gửi mã OTP'.")
    if not otp_row["is_valid"]:
        execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (otp_row["otp_id"],), commit=True)
        raise HTTPException(status_code=400, detail="Mã OTP đã hết hạn. Vui lòng gửi lại mã mới.")
    if int(otp_row["attempt_count"] or 0) >= OTP_MAX_ATTEMPTS:
        execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (otp_row["otp_id"],), commit=True)
        raise HTTPException(status_code=400, detail="Nhập sai OTP quá số lần cho phép. Vui lòng gửi lại mã mới.")
    if otp_row["code_hash"] != hash_token(code):
        execute(conn, "UPDATE dbo.OtpVerifications SET attempt_count = attempt_count + 1 WHERE otp_id = ?", (otp_row["otp_id"],), commit=True)
        remain = OTP_MAX_ATTEMPTS - int(otp_row["attempt_count"] or 0) - 1
        raise HTTPException(status_code=400, detail=f"Mã OTP không chính xác. Còn {max(remain, 0)} lần thử.")

    if payload.new_password == payload.old_password:
        raise HTTPException(status_code=400, detail="Mật khẩu mới phải khác mật khẩu hiện tại.")
    _validate_password_strength(payload.new_password)

    execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (otp_row["otp_id"],))
    execute(
        conn,
        "UPDATE dbo.Users SET password_hash = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?",
        (hash_password(payload.new_password), user_id),
        commit=True,
    )

    revoke_access_token(conn, current_user["_jti"], user_id, current_user["_exp"])
    revoke_all_refresh_tokens(conn, user_id)

    ip_addr = request.client.host if request.client else None
    ua = request.headers.get("User-Agent", "")[:500]
    execute(
        conn,
        "INSERT INTO dbo.SecurityLogs (user_id, event_type, ip_address, user_agent) VALUES (?, N'PASSWORD_CHANGED_OTP', ?, ?)",
        (user_id, ip_addr, ua),
        commit=True,
    )

    access_token, _, _ = create_access_token(user_id, row["role"], row["full_name"])
    refresh_token, refresh_jti, refresh_exp = create_refresh_token(user_id, row["role"])
    store_refresh_token(conn, user_id, refresh_jti, refresh_token, refresh_exp, ua[:255], ip_addr)

    return {
        "message": "Đổi mật khẩu thành công. Các phiên đăng nhập cũ đã được thu hồi.",
        "access_token": access_token,
        "refresh_token": refresh_token,
        "token_type": "bearer",
    }


# ============================================================================
# Endpoint cũ (giữ tương thích)
# ============================================================================
@router.post("/change-password")
def change_password(
    payload: ChangePasswordRequest,
    request: Request,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    user_id = int(current_user["user_id"])
    row = query_one(conn, "SELECT password_hash, role, full_name FROM dbo.Users WHERE user_id = ?", (user_id,))
    if not row or not verify_password(payload.current_password, row["password_hash"]):
        raise HTTPException(status_code=400, detail="Mật khẩu hiện tại không chính xác.")

    execute(
        conn,
        "UPDATE dbo.Users SET password_hash = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?",
        (hash_password(payload.new_password), user_id),
        commit=True,
    )
    revoke_access_token(conn, current_user["_jti"], user_id, current_user["_exp"])
    revoke_all_refresh_tokens(conn, user_id)

    ip_addr = request.client.host if request.client else None
    ua = request.headers.get("User-Agent", "")[:500]
    execute(
        conn,
        "INSERT INTO dbo.SecurityLogs (user_id, event_type, ip_address, user_agent) VALUES (?, N'PASSWORD_CHANGED', ?, ?)",
        (user_id, ip_addr, ua),
        commit=True,
    )

    access_token, _, _ = create_access_token(user_id, row["role"], row["full_name"])
    refresh_token, refresh_jti, refresh_exp = create_refresh_token(user_id, row["role"])
    store_refresh_token(conn, user_id, refresh_jti, refresh_token, refresh_exp, ua[:255], ip_addr)

    return {
        "message": "Đổi mật khẩu thành công. Các phiên đăng nhập cũ đã được thu hồi.",
        "access_token": access_token,
        "refresh_token": refresh_token,
        "token_type": "bearer",
    }


@router.get("/sessions")
def list_sessions(current_user: dict = Depends(get_current_user), conn: pyodbc.Connection = Depends(get_db)):
    items = query_all(
        conn,
        """
        SELECT token_id, jti, device_info, ip_address, expires_at, revoked_at, created_at
        FROM dbo.UserRefreshTokens
        WHERE user_id = ?
        ORDER BY created_at DESC
        """,
        (int(current_user["user_id"]),),
    )
    return {"items": items}


@router.delete("/sessions/{token_id}")
def revoke_session(
    token_id: int,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    affected = execute(
        conn,
        """
        UPDATE dbo.UserRefreshTokens
        SET revoked_at = SYSDATETIMEOFFSET()
        WHERE token_id = ? AND user_id = ? AND revoked_at IS NULL
        """,
        (token_id, int(current_user["user_id"])),
        commit=True,
    )
    if not affected:
        raise HTTPException(status_code=404, detail="Không tìm thấy phiên đăng nhập đang hoạt động.")
    return {"message": "Đã thu hồi phiên đăng nhập."}


@router.post("/cccd/upload")
def upload_cccd(
    payload: CccdUploadRequest,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    """Upload CCCD bằng base64 (tương thích cũ) - lưu chung thư mục uploads/profiles/{user_id}/."""
    user_id = int(current_user["user_id"])
    b64 = payload.image_base64.split(",", 1)[1] if "," in payload.image_base64 else payload.image_base64
    try:
        raw = base64.b64decode(b64, validate=True)
    except Exception:
        raise HTTPException(status_code=400, detail="Chuỗi base64 ảnh CCCD không hợp lệ.")

    ext = Path(payload.file_name).suffix.lower()
    if ext not in ALLOWED_IMAGE_EXT:
        ext = ".png"
    doc_type = "cccd_front" if payload.side in ("front", "truoc") else "cccd_back"
    user_dir = PROFILE_UPLOAD_DIR / str(user_id)
    user_dir.mkdir(parents=True, exist_ok=True)
    filename = f"{doc_type}_{uuid.uuid4().hex[:10]}{ext}"
    (user_dir / filename).write_bytes(raw)
    url = f"/api/profile/images/{user_id}/{filename}"

    _ensure_profile_row(conn, user_id)
    execute(conn, f"UPDATE dbo.UserProfiles SET {DOC_TYPE_COLUMNS[doc_type]} = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?", (url, user_id))
    legacy_col = "cccd_front_url" if doc_type == "cccd_front" else "cccd_back_url"
    execute(conn, f"UPDATE dbo.Users SET {legacy_col} = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?", (url, user_id), commit=True)
    return {"side": payload.side, "url": url, "message": "Đã tải ảnh CCCD thành công."}
