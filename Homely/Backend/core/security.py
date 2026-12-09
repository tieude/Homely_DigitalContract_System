"""JWT authentication, password hashing, token revocation & RBAC dependencies."""
from datetime import datetime, timedelta, timezone
import hashlib
import hmac
import secrets
import uuid
from typing import Any

from fastapi import Depends, HTTPException, status
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer
import jwt
import pyodbc

from core.config import settings
from core.database import execute, get_db, query_one

bearer_scheme = HTTPBearer(auto_error=False)


def hash_password(password: str) -> str:
    """Hash password with PBKDF2-HMAC-SHA256."""
    salt = secrets.token_hex(16)
    dk = hashlib.pbkdf2_hmac("sha256", password.encode("utf-8"), salt.encode("utf-8"), 120_000)
    return f"pbkdf2_sha256$120000${salt}${dk.hex()}"


def verify_password(plain_password: str, stored_hash: str) -> bool:
    """Verify password against PBKDF2-SHA256 or legacy SHA-256 hex digest."""
    if not stored_hash:
        return False
    if stored_hash.startswith("pbkdf2_sha256$"):
        try:
            _, iters_str, salt, expected_hex = stored_hash.split("$", 3)
            dk = hashlib.pbkdf2_hmac(
                "sha256",
                plain_password.encode("utf-8"),
                salt.encode("utf-8"),
                int(iters_str),
            )
            return hmac.compare_digest(dk.hex(), expected_hex)
        except Exception:
            return False
    legacy_sha256 = hashlib.sha256(plain_password.encode("utf-8")).hexdigest().lower()
    return hmac.compare_digest(legacy_sha256, stored_hash.strip().lower())


def hash_token(token: str) -> str:
    return hashlib.sha256(token.encode("utf-8")).hexdigest()


def mask_cccd(cccd: str | None) -> str | None:
    if not cccd:
        return None
    clean = cccd.strip()
    if len(clean) <= 4:
        return "*" * len(clean)
    return f"{clean[:4]}****{clean[-2:]}" if len(clean) >= 8 else f"{clean[:2]}****{clean[-2:]}"


def create_access_token(user_id: int, role: str, full_name: str) -> tuple[str, str, datetime]:
    now = datetime.now(timezone.utc)
    expires_at = now + timedelta(minutes=settings.ACCESS_TOKEN_EXPIRE_MINUTES)
    jti = uuid.uuid4().hex
    payload = {
        "sub": str(user_id),
        "role": role,
        "name": full_name,
        "type": "access",
        "jti": jti,
        "iat": int(now.timestamp()),
        "exp": int(expires_at.timestamp()),
    }
    token = jwt.encode(payload, settings.JWT_SECRET, algorithm=settings.JWT_ALGORITHM)
    return token, jti, expires_at


def create_refresh_token(user_id: int, role: str) -> tuple[str, str, datetime]:
    now = datetime.now(timezone.utc)
    expires_at = now + timedelta(days=settings.REFRESH_TOKEN_EXPIRE_DAYS)
    jti = uuid.uuid4().hex
    payload = {
        "sub": str(user_id),
        "role": role,
        "type": "refresh",
        "jti": jti,
        "iat": int(now.timestamp()),
        "exp": int(expires_at.timestamp()),
    }
    token = jwt.encode(payload, settings.JWT_SECRET, algorithm=settings.JWT_ALGORITHM)
    return token, jti, expires_at


def decode_jwt_token(token: str, expected_type: str = "access") -> dict[str, Any]:
    try:
        payload = jwt.decode(token, settings.JWT_SECRET, algorithms=[settings.JWT_ALGORITHM])
    except jwt.ExpiredSignatureError:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Token đã hết hạn.")
    except jwt.InvalidTokenError:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Token không hợp lệ.")

    if payload.get("type") != expected_type:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Loại token không hợp lệ.")
    if not payload.get("sub") or not payload.get("jti"):
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Token thiếu thông tin định danh.")
    return payload


def store_refresh_token(
    conn: pyodbc.Connection,
    user_id: int,
    jti: str,
    refresh_token: str,
    expires_at: datetime,
    device_info: str | None = None,
    ip_address: str | None = None,
) -> None:
    execute(
        conn,
        """
        INSERT INTO dbo.UserRefreshTokens (user_id, jti, refresh_token_hash, device_info, ip_address, expires_at)
        VALUES (?, ?, ?, ?, ?, ?)
        """,
        (user_id, jti, hash_token(refresh_token), device_info, ip_address, expires_at),
        commit=True,
    )


def revoke_access_token(conn: pyodbc.Connection, jti: str, user_id: int, expires_at: datetime) -> None:
    execute(
        conn,
        """
        IF NOT EXISTS (SELECT 1 FROM dbo.RevokedAccessTokens WHERE jti = ?)
            INSERT INTO dbo.RevokedAccessTokens (jti, user_id, expires_at) VALUES (?, ?, ?)
        """,
        (jti, jti, user_id, expires_at),
        commit=True,
    )


def revoke_all_refresh_tokens(conn: pyodbc.Connection, user_id: int) -> None:
    execute(
        conn,
        """
        UPDATE dbo.UserRefreshTokens
        SET revoked_at = SYSDATETIMEOFFSET()
        WHERE user_id = ? AND revoked_at IS NULL
        """,
        (user_id,),
        commit=True,
    )


def get_current_user(
    credentials: HTTPAuthorizationCredentials | None = Depends(bearer_scheme),
    conn: pyodbc.Connection = Depends(get_db),
) -> dict[str, Any]:
    if not credentials or not credentials.credentials:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Thiếu Authorization Bearer token.")

    payload = decode_jwt_token(credentials.credentials, expected_type="access")
    jti = str(payload["jti"])
    user_id = int(payload["sub"])

    revoked = query_one(conn, "SELECT jti FROM dbo.RevokedAccessTokens WHERE jti = ?", (jti,))
    if revoked:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Phiên đăng nhập đã bị thu hồi.")

    user = query_one(
        conn,
        """
        SELECT user_id, username, email, role, full_name, phone, cccd_masked,
               date_of_birth, gender, address, avatar_url, certificate_serial,
               is_active, status, last_login_at, created_at
        FROM dbo.Users
        WHERE user_id = ? AND deleted_at IS NULL
        """,
        (user_id,),
    )
    if not user:
        raise HTTPException(status_code=status.HTTP_401_UNAUTHORIZED, detail="Tài khoản không tồn tại.")
    if not user.get("is_active") or user.get("status") != "ACTIVE":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Tài khoản đã bị khóa hoặc chưa kích hoạt.")

    user["_jti"] = jti
    user["_exp"] = datetime.fromtimestamp(int(payload["exp"]), tz=timezone.utc)
    return user


def require_admin(current_user: dict[str, Any] = Depends(get_current_user)) -> dict[str, Any]:
    if str(current_user.get("role", "")).upper() != "ADMIN":
        raise HTTPException(status_code=status.HTTP_403_FORBIDDEN, detail="Yêu cầu quyền Quản trị viên (ADMIN).")
    return current_user
