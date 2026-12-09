"""Authentication router: JWT login, refresh rotation, logout revocation, register (OTP + CA 5050)."""
from datetime import datetime, timedelta, timezone
from email.message import EmailMessage
import re
import secrets
import smtplib

from fastapi import APIRouter, Depends, HTTPException, Request, status
import httpx
from pydantic import BaseModel, Field
import pyodbc

from core.config import settings
from core.database import execute, get_db, query_one
from core.security import (
    create_access_token,
    create_refresh_token,
    decode_jwt_token,
    get_current_user,
    hash_password,
    hash_token,
    mask_cccd,
    revoke_access_token,
    store_refresh_token,
    verify_password,
)

router = APIRouter(prefix="/api/auth", tags=["Auth"])


class LoginRequest(BaseModel):
    identifier: str = Field(min_length=1, max_length=255)
    password: str = Field(min_length=1, max_length=256)
    device_info: str | None = Field(default=None, max_length=255)


class RefreshRequest(BaseModel):
    refresh_token: str = Field(min_length=10, max_length=2048)


class LogoutRequest(BaseModel):
    refresh_token: str | None = None


class RegisterRequest(BaseModel):
    username: str = Field(default="", max_length=100)
    email: str = Field(default="", max_length=255)
    password: str = Field(default="", max_length=256)
    full_name: str = Field(default="", max_length=150)
    phone: str = Field(default="", max_length=30)
    cccd: str = Field(default="", max_length=20)
    role: str = Field(default="USER")


_EMAIL_RE = re.compile(r"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$")
_USERNAME_RE = re.compile(r"^[A-Za-z0-9._-]{3,100}$")
_PHONE_RE = re.compile(r"^0\d{9,10}$")
_CCCD_RE = re.compile(r"^\d{12}$")


def _validate_strong_password(pw: str) -> None:
    if len(pw) < 8:
        raise HTTPException(status_code=400, detail="Mật khẩu phải có ít nhất 8 ký tự.")
    if not re.search(r"[A-Z]", pw):
        raise HTTPException(status_code=400, detail="Mật khẩu phải có ít nhất 1 chữ cái viết hoa (A-Z).")
    if not re.search(r"[a-z]", pw):
        raise HTTPException(status_code=400, detail="Mật khẩu phải có ít nhất 1 chữ cái viết thường (a-z).")
    if not re.search(r"[0-9]", pw):
        raise HTTPException(status_code=400, detail="Mật khẩu phải có ít nhất 1 chữ số (0-9).")
    if not re.search(r"[^A-Za-z0-9\s]", pw):
        raise HTTPException(status_code=400, detail="Mật khẩu phải có ít nhất 1 ký tự đặc biệt (VD: !@#$%^&*).")


def _send_reset_otp_email(to_email: str, full_name: str, otp: str) -> None:
    msg = EmailMessage()
    msg["Subject"] = "[Homely] Mã OTP khôi phục mật khẩu"
    msg["From"] = settings.SMTP_FROM or settings.SMTP_USER
    msg["To"] = to_email
    msg.set_content(
        f"Xin chào {full_name},\n\n"
        f"Mã OTP khôi phục mật khẩu tài khoản Homely của bạn là: {otp}\n"
        "Mã có hiệu lực trong 5 phút. Tuyệt đối không chia sẻ mã này cho bất kỳ ai.\n\n"
        "Trân trọng,\nBan Quản Lý Homely"
    )
    with smtplib.SMTP(settings.SMTP_HOST, settings.SMTP_PORT, timeout=20) as smtp:
        smtp.ehlo()
        smtp.starttls()
        smtp.ehlo()
        smtp.login(settings.SMTP_USER, settings.SMTP_PASSWORD)
        smtp.send_message(msg)


class VerifyOtpRequest(BaseModel):
    user_id: int
    purpose: str = "REGISTER"
    otp_code: str = Field(min_length=6, max_length=6)


class ResendRegisterOtpRequest(BaseModel):
    user_id: int


class ForgotPasswordRequest(BaseModel):
    identifier: str = Field(min_length=1, max_length=255)


class ResetPasswordRequest(BaseModel):
    identifier: str = Field(min_length=1, max_length=255)
    otp_code: str = Field(min_length=6, max_length=12)
    new_password: str = Field(min_length=8, max_length=256)


def _issue_session_tokens(
    conn: pyodbc.Connection,
    user: dict,
    request: Request,
    device_info: str | None = None,
) -> dict:
    user_id = int(user["user_id"])
    role = str(user["role"]).upper()
    full_name = str(user["full_name"])

    access_token, _, _ = create_access_token(user_id, role, full_name)
    refresh_token, refresh_jti, refresh_exp = create_refresh_token(user_id, role)
    ip_addr = request.client.host if request.client else None
    ua = device_info or request.headers.get("User-Agent", "")[:255]
    store_refresh_token(conn, user_id, refresh_jti, refresh_token, refresh_exp, ua, ip_addr)

    return {
        "access_token": access_token,
        "refresh_token": refresh_token,
        "token_type": "bearer",
        "expires_in": settings.ACCESS_TOKEN_EXPIRE_MINUTES * 60,
        "role": role,
        "full_name": full_name,
        "user": {
            "user_id": user_id,
            "username": user.get("username"),
            "email": user.get("email"),
            "full_name": full_name,
            "phone": user.get("phone"),
            "cccd_masked": user.get("cccd_masked"),
            "role": role,
            "avatar_url": user.get("avatar_url"),
            "certificate_serial": user.get("certificate_serial"),
        },
    }


@router.post("/login")
def login(payload: LoginRequest, request: Request, conn: pyodbc.Connection = Depends(get_db)):
    ident = payload.identifier.strip()
    ident_lower = ident.lower()

    user = query_one(
        conn,
        """
        SELECT user_id, username, email, password_hash, role, full_name, phone,
               cccd_masked, avatar_url, certificate_serial, is_active, status
        FROM dbo.Users
        WHERE deleted_at IS NULL
          AND (LOWER(username) = ? OR LOWER(email) = ? OR phone = ?)
        """,
        (ident_lower, ident_lower, ident),
    )
    if not user or not verify_password(payload.password, user.get("password_hash", "")):
        if user:
            ip_addr = request.client.host if request.client else None
            ua = request.headers.get("User-Agent", "")[:500]
            execute(
                conn,
                "INSERT INTO dbo.SecurityLogs (user_id, event_type, ip_address, user_agent) VALUES (?, N'LOGIN_FAILED', ?, ?)",
                (user["user_id"], ip_addr, ua),
                commit=True,
            )
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Tên đăng nhập hoặc mật khẩu không chính xác.")

    if user.get("status") == "PENDING":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Tài khoản chưa kích hoạt OTP.")
    if not user.get("is_active") or user.get("status") == "LOCKED":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Tài khoản đã bị khóa.")

    execute(
        conn,
        "UPDATE dbo.Users SET last_login_at = SYSDATETIMEOFFSET() WHERE user_id = ?",
        (user["user_id"],),
        commit=True,
    )
    return _issue_session_tokens(conn, user, request, payload.device_info)


@router.post("/refresh")
def refresh_token(payload: RefreshRequest, request: Request, conn: pyodbc.Connection = Depends(get_db)):
    decoded = decode_jwt_token(payload.refresh_token, expected_type="refresh")
    jti = str(decoded["jti"])
    user_id = int(decoded["sub"])

    stored = query_one(
        conn,
        """
        SELECT token_id, user_id, refresh_token_hash, expires_at, revoked_at
        FROM dbo.UserRefreshTokens
        WHERE jti = ? AND user_id = ?
        """,
        (jti, user_id),
    )
    if not stored or stored.get("revoked_at") is not None:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Refresh token không hợp lệ hoặc đã bị thu hồi.")
    if stored["refresh_token_hash"] != hash_token(payload.refresh_token):
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Refresh token không khớp.")

    user = query_one(
        conn,
        """
        SELECT user_id, username, email, role, full_name, phone,
               cccd_masked, avatar_url, certificate_serial, is_active, status
        FROM dbo.Users
        WHERE user_id = ? AND deleted_at IS NULL
        """,
        (user_id,),
    )
    if not user or not user.get("is_active") or user.get("status") != "ACTIVE":
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Tài khoản không còn hoạt động.")

    # Rotate refresh token
    execute(
        conn,
        "UPDATE dbo.UserRefreshTokens SET revoked_at = SYSDATETIMEOFFSET() WHERE token_id = ?",
        (stored["token_id"],),
        commit=True,
    )
    return _issue_session_tokens(conn, user, request)


@router.post("/logout")
def logout(
    payload: LogoutRequest | None = None,
    current_user: dict = Depends(get_current_user),
    conn: pyodbc.Connection = Depends(get_db),
):
    revoke_access_token(conn, current_user["_jti"], int(current_user["user_id"]), current_user["_exp"])
    if payload and payload.refresh_token:
        try:
            decoded = decode_jwt_token(payload.refresh_token, expected_type="refresh")
            execute(
                conn,
                "UPDATE dbo.UserRefreshTokens SET revoked_at = SYSDATETIMEOFFSET() WHERE jti = ? AND user_id = ?",
                (str(decoded["jti"]), int(current_user["user_id"])),
                commit=True,
            )
        except HTTPException:
            pass
    return {"message": "Đã đăng xuất thành công."}


@router.post("/register", status_code=201)
async def register(payload: RegisterRequest, request: Request, conn: pyodbc.Connection = Depends(get_db)):
    email = payload.email.strip().lower()
    username = (payload.username or "").strip()
    full_name = payload.full_name.strip()
    phone = payload.phone.strip()
    cccd = payload.cccd.strip()
    role = "ADMIN" if payload.role.strip().upper() == "ADMIN" else "USER"

    if not _USERNAME_RE.match(username):
        raise HTTPException(status_code=400, detail="Tên đăng nhập phải từ 3–100 ký tự (chỉ gồm chữ, số, '.', '_', '-').")
    if "@" not in email or not _EMAIL_RE.match(email):
        raise HTTPException(status_code=400, detail="Email không hợp lệ (bắt buộc chứa '@' và đúng định dạng email).")
    _validate_strong_password(payload.password)
    if len(full_name) < 2:
        raise HTTPException(status_code=400, detail="Họ tên phải có ít nhất 2 ký tự.")
    if not _PHONE_RE.match(phone):
        raise HTTPException(status_code=400, detail="Số điện thoại không hợp lệ (phải bắt đầu bằng 0 và gồm 10–11 chữ số).")
    if not _CCCD_RE.match(cccd):
        raise HTTPException(status_code=400, detail="Số CCCD không hợp lệ (bắt buộc đúng 12 chữ số).")

    dup = query_one(
        conn,
        "SELECT user_id FROM dbo.Users WHERE deleted_at IS NULL AND (LOWER(email) = ? OR LOWER(username) = ? OR phone = ? OR cccd = ?)",
        (email, username.lower(), phone, cccd),
    )
    if dup:
        raise HTTPException(status_code=409, detail="Email, tên đăng nhập, SĐT hoặc CCCD đã tồn tại trong hệ thống.")

    pw_hash = hash_password(payload.password)
    cccd_masked = mask_cccd(cccd)

    cur = conn.cursor()
    cur.execute(
        """
        INSERT INTO dbo.Users (username, email, password_hash, role, full_name, phone, cccd, cccd_masked, email_verified, is_active, status)
        OUTPUT INSERTED.user_id
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, 0, 0, N'PENDING')
        """,
        (username, email, pw_hash, role, full_name, phone, cccd, cccd_masked),
    )
    new_id = int(cur.fetchone()[0])
    cur.execute(
        "INSERT INTO dbo.UserProfiles (user_id, full_name, email, phone, cccd) VALUES (?, ?, ?, ?, ?)",
        (new_id, full_name, email, phone, cccd),
    )
    conn.commit()

    # Chuyển thông tin định danh sang CA Server (5050) để CA tự gửi 1 email OTP duy nhất
    try:
        async with httpx.AsyncClient(timeout=15) as client:
            ca_res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/send-otp",
                json={"cccd": cccd, "email": email, "purpose": "REGISTER"},
            )
            if ca_res.status_code != 200:
                detail = ca_res.json().get("detail") if "application/json" in ca_res.headers.get("content-type", "") else ca_res.text
                raise HTTPException(status_code=502, detail=f"CA Server từ chối phát hành OTP: {detail}")
            ca_data = ca_res.json()
    except httpx.RequestError as exc:
        execute(conn, "DELETE FROM dbo.UserProfiles WHERE user_id = ?", (new_id,), commit=True)
        execute(conn, "DELETE FROM dbo.Users WHERE user_id = ?", (new_id,), commit=True)
        raise HTTPException(status_code=503, detail=f"Không thể kết nối CA Server ({settings.THIRDPARTY_CA_URL}): {exc}")
    except HTTPException:
        execute(conn, "DELETE FROM dbo.UserProfiles WHERE user_id = ?", (new_id,), commit=True)
        execute(conn, "DELETE FROM dbo.Users WHERE user_id = ?", (new_id,), commit=True)
        raise

    res: dict = {
        "otp_required": True,
        "user_id": new_id,
        "email": email,
        "email_sent": bool(ca_data.get("email_sent", True)),
        "expires_in_seconds": int(ca_data.get("expires_in_seconds", 300)),
        "resend_after_seconds": int(ca_data.get("resend_after_seconds", 60)),
        "message": ca_data.get("message") or f"CA Server đã gửi mã OTP 6 số tới {email}. Vui lòng nhập OTP để hoàn tất đăng ký & cấp chứng thư số.",
    }
    if ca_data.get("debug_otp"):
        res["debug_otp"] = ca_data["debug_otp"]
    return res


@router.post("/register/resend-otp")
async def resend_register_otp(payload: ResendRegisterOtpRequest, conn: pyodbc.Connection = Depends(get_db)):
    user = query_one(
        conn,
        "SELECT user_id, email, cccd, status FROM dbo.Users WHERE user_id = ? AND deleted_at IS NULL",
        (payload.user_id,),
    )
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy tài khoản chờ xác thực.")
    if user.get("status") != "PENDING":
        raise HTTPException(status_code=400, detail="Tài khoản đã được kích hoạt trước đó.")

    try:
        async with httpx.AsyncClient(timeout=15) as client:
            ca_res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/send-otp",
                json={"cccd": user["cccd"], "email": user["email"], "purpose": "REGISTER"},
            )
            if ca_res.status_code != 200:
                detail = ca_res.json().get("detail") if "application/json" in ca_res.headers.get("content-type", "") else ca_res.text
                raise HTTPException(status_code=ca_res.status_code, detail=f"CA Server từ chối gửi lại OTP: {detail}")
            ca_data = ca_res.json()
    except httpx.RequestError as exc:
        raise HTTPException(status_code=503, detail=f"Không thể kết nối CA Server ({settings.THIRDPARTY_CA_URL}): {exc}")

    res: dict = {
        "otp_required": True,
        "user_id": int(user["user_id"]),
        "email": user["email"],
        "email_sent": bool(ca_data.get("email_sent", True)),
        "expires_in_seconds": int(ca_data.get("expires_in_seconds", 300)),
        "resend_after_seconds": int(ca_data.get("resend_after_seconds", 60)),
        "message": ca_data.get("message") or f"CA Server đã gửi lại mã OTP tới {user['email']}.",
    }
    if ca_data.get("debug_otp"):
        res["debug_otp"] = ca_data["debug_otp"]
    return res


@router.post("/verify-otp")
async def verify_otp(payload: VerifyOtpRequest, request: Request, conn: pyodbc.Connection = Depends(get_db)):
    otp_code = payload.otp_code.strip()
    if not re.fullmatch(r"\d{6}", otp_code):
        raise HTTPException(status_code=400, detail="Mã OTP phải gồm đúng 6 chữ số.")

    user = query_one(
        conn,
        """
        SELECT user_id, username, email, role, full_name, phone, cccd, cccd_masked, avatar_url, certificate_serial, status
        FROM dbo.Users WHERE user_id = ? AND deleted_at IS NULL
        """,
        (payload.user_id,),
    )
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy tài khoản chờ xác thực.")
    if user.get("status") != "PENDING":
        raise HTTPException(status_code=400, detail="Tài khoản này đã được kích hoạt trước đó.")

    # Chuyển mã OTP người dùng nhập sang CA Server (5050) đối chiếu & sinh cặp khóa RSA + chứng thư
    ca_role = "Admin" if str(user["role"]).upper() == "ADMIN" else "Resident"
    try:
        async with httpx.AsyncClient(timeout=15) as client:
            reg_res = await client.post(
                f"{settings.THIRDPARTY_CA_URL}/api/ca/register-cert",
                json={
                    "cccd": user["cccd"],
                    "full_name": user["full_name"],
                    "email": user["email"],
                    "phone": user["phone"],
                    "role": ca_role,
                    "pin": "123456",
                    "otp": otp_code,
                },
            )
            if reg_res.status_code != 200:
                detail = reg_res.json().get("detail") if "application/json" in reg_res.headers.get("content-type", "") else reg_res.text
                raise HTTPException(status_code=reg_res.status_code, detail=detail or "Mã OTP không chính xác hoặc đã hết hạn.")
            reg_json = reg_res.json()
            cert_serial = reg_json.get("serial_number")
            cert_pem = reg_json.get("certificate_pem") or reg_json.get("certificate")
            pub_key_pem = reg_json.get("public_key_pem") or reg_json.get("public_key")
    except httpx.RequestError as exc:
        raise HTTPException(status_code=503, detail=f"Không thể kết nối CA Server ({settings.THIRDPARTY_CA_URL}): {exc}")

    execute(
        conn,
        """
        UPDATE dbo.Users
        SET status = N'ACTIVE', is_active = 1, email_verified = 1,
            certificate_serial = ?, certificate_pem = ?, public_key_pem = ?,
            updated_at = SYSDATETIMEOFFSET()
        WHERE user_id = ?
        """,
        (cert_serial, cert_pem, pub_key_pem, payload.user_id),
        commit=True,
    )
    user["certificate_serial"] = cert_serial
    return {
        "verified": True,
        "certificate_serial": cert_serial,
        "message": "Xác thực OTP & cấp chứng thư số CA thành công.",
        **_issue_session_tokens(conn, user, request),
    }


@router.get("/me")
def auth_me(current_user: dict = Depends(get_current_user)):
    return {k: v for k, v in current_user.items() if not k.startswith("_")}


@router.post("/forgot-password")
def forgot_password(payload: ForgotPasswordRequest, conn: pyodbc.Connection = Depends(get_db)):
    ident = payload.identifier.strip().lower()
    user = query_one(
        conn,
        """
        SELECT user_id, email, phone, full_name, status
        FROM dbo.Users
        WHERE deleted_at IS NULL AND (LOWER(email) = ? OR LOWER(username) = ? OR phone = ?)
        """,
        (ident, ident, payload.identifier.strip()),
    )
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy tài khoản với thông tin đã nhập.")
    to_email = (user.get("email") or "").strip()
    if not to_email:
        raise HTTPException(status_code=400, detail="Tài khoản chưa có email để nhận mã OTP.")

    uid = int(user["user_id"])
    recent = query_one(
        conn,
        """
        SELECT TOP (1) DATEDIFF(SECOND, created_at, SYSDATETIMEOFFSET()) AS elapsed
        FROM dbo.OtpVerifications
        WHERE user_id = ? AND purpose = N'RESET_PASSWORD' AND consumed_at IS NULL
        ORDER BY otp_id DESC
        """,
        (uid,),
    )
    if recent and recent.get("elapsed") is not None and int(recent["elapsed"]) < 60:
        remain = 60 - int(recent["elapsed"])
        raise HTTPException(status_code=429, detail=f"Vui lòng chờ {remain} giây trước khi gửi lại mã OTP.")

    execute(
        conn,
        "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND purpose = N'RESET_PASSWORD' AND consumed_at IS NULL",
        (uid,),
        commit=True,
    )
    otp = f"{secrets.randbelow(1000000):06d}"
    expires_at = datetime.now(timezone.utc) + timedelta(minutes=5)
    execute(
        conn,
        """
        INSERT INTO dbo.OtpVerifications (user_id, purpose, channel, destination, code_hash, expires_at)
        VALUES (?, N'RESET_PASSWORD', N'EMAIL', ?, ?, ?)
        """,
        (uid, to_email, hash_token(otp), expires_at),
        commit=True,
    )

    email_sent = False
    send_err: str | None = None
    if settings.SMTP_USER and settings.SMTP_PASSWORD:
        try:
            _send_reset_otp_email(to_email, user.get("full_name") or to_email, otp)
            email_sent = True
        except Exception as exc:
            send_err = str(exc)

    if not email_sent and settings.OTP_ENABLED:
        execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND purpose = N'RESET_PASSWORD' AND consumed_at IS NULL", (uid,), commit=True)
        raise HTTPException(status_code=502, detail=f"Không gửi được email OTP: {send_err or 'Thiếu cấu hình SMTP'}")

    res: dict = {
        "otp_required": True,
        "user_id": uid,
        "email": to_email,
        "email_sent": email_sent,
        "expires_in_seconds": 300,
        "resend_after_seconds": 60,
        "message": f"Đã gửi mã OTP khôi phục mật khẩu tới {to_email} (hiệu lực 5 phút)."
        if email_sent
        else "Chưa gửi được email OTP (test mode). Sử dụng mã debug_otp để xác thực.",
    }
    if not email_sent:
        res["debug_otp"] = otp
    return res


@router.post("/reset-password")
def reset_password(payload: ResetPasswordRequest, conn: pyodbc.Connection = Depends(get_db)):
    ident = payload.identifier.strip().lower()
    user = query_one(
        conn,
        """
        SELECT user_id
        FROM dbo.Users
        WHERE deleted_at IS NULL AND (LOWER(email) = ? OR LOWER(username) = ? OR phone = ?)
        """,
        (ident, ident, payload.identifier.strip()),
    )
    if not user:
        raise HTTPException(status_code=404, detail="Không tìm thấy tài khoản.")
    uid = int(user["user_id"])

    code = payload.otp_code.strip()
    if not re.fullmatch(r"\d{6}", code):
        raise HTTPException(status_code=400, detail="Mã OTP phải gồm đúng 6 chữ số.")

    row = query_one(
        conn,
        """
        SELECT TOP (1) otp_id, code_hash, attempt_count,
               CASE WHEN expires_at > SYSDATETIMEOFFSET() THEN 1 ELSE 0 END AS is_valid
        FROM dbo.OtpVerifications
        WHERE user_id = ? AND purpose = N'RESET_PASSWORD' AND consumed_at IS NULL
        ORDER BY otp_id DESC
        """,
        (uid,),
    )
    if not row:
        raise HTTPException(status_code=400, detail="Chưa có mã OTP hợp lệ. Vui lòng bấm gửi mã OTP.")
    if not row["is_valid"]:
        execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (row["otp_id"],), commit=True)
        raise HTTPException(status_code=400, detail="Mã OTP đã hết hạn. Vui lòng gửi lại mã mới.")
    if int(row["attempt_count"] or 0) >= 5:
        execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (row["otp_id"],), commit=True)
        raise HTTPException(status_code=400, detail="Nhập sai OTP quá 5 lần. Vui lòng gửi lại mã mới.")
    if row["code_hash"] != hash_token(code):
        execute(conn, "UPDATE dbo.OtpVerifications SET attempt_count = attempt_count + 1 WHERE otp_id = ?", (row["otp_id"],), commit=True)
        raise HTTPException(status_code=400, detail="Mã OTP không chính xác.")

    _validate_strong_password(payload.new_password)

    execute(conn, "UPDATE dbo.OtpVerifications SET consumed_at = SYSDATETIMEOFFSET() WHERE otp_id = ?", (row["otp_id"],))
    new_hash = hash_password(payload.new_password)
    # Giữ nguyên public_key_pem, certificate_serial, certificate_pem của user
    execute(conn, "UPDATE dbo.Users SET password_hash = ?, updated_at = SYSDATETIMEOFFSET() WHERE user_id = ?", (new_hash, uid), commit=True)
    execute(conn, "UPDATE dbo.UserRefreshTokens SET revoked_at = SYSDATETIMEOFFSET() WHERE user_id = ? AND revoked_at IS NULL", (uid,), commit=True)
    return {"message": "Đặt lại mật khẩu thành công. Vui lòng đăng nhập lại."}
