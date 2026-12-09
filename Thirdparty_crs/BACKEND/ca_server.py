# -*- coding: utf-8 -*-
"""
==============================================================================================
DỰ ÁN: HỆ THỐNG QUẢN LÝ CHO THUÊ CĂN HỘ & HỢP ĐỒNG ĐIỆN TỬ HOMELY
PHÂN HỆ: BÊN THỨ 3 CHỨNG THỰC CHỮ KÝ SỐ ĐỘC LẬP (EXTERNAL CA - THIRDPARTY_CRS)
FILE: ca_server.py
MỤC ĐÍCH: Dịch vụ chạy ngầm (Headless Service - Cổng 5050 - Tuyệt đối không có UI).
          Cung cấp đầy đủ 5 chức năng REST API theo đúng quy chuẩn mật mã của .antigravityrules.
==============================================================================================
"""

import os
import re
import gc
import json
import secrets
import smtplib
import hashlib
import base64
from pathlib import Path
from datetime import datetime, timezone, timedelta
from typing import Optional, Dict, Any, Union
from contextlib import asynccontextmanager
from email.mime.text import MIMEText
from email.mime.multipart import MIMEMultipart

import pyodbc
from fastapi import FastAPI, HTTPException, status, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import PlainTextResponse, FileResponse
from pydantic import BaseModel, Field

from cryptography import x509
from cryptography.x509.oid import NameOID
from cryptography.hazmat.backends import default_backend
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa, padding
from cryptography.hazmat.primitives.asymmetric.utils import Prehashed

import config

BASE_DIR = Path(__file__).resolve().parent
CA_KEYS_DIR = BASE_DIR / "ca_keys"
ROOT_KEY_PATH = CA_KEYS_DIR / "ca_root.key"
ROOT_CRT_PATH = CA_KEYS_DIR / "ca_root.crt"

ROOT_PRIVATE_KEY: Optional[rsa.RSAPrivateKey] = None
ROOT_CERTIFICATE: Optional[x509.Certificate] = None

def get_db_connection() -> pyodbc.Connection:
    drivers_to_try = [
        "ODBC Driver 17 for SQL Server",
        "ODBC Driver 18 for SQL Server",
        "SQL Server"
    ]
    last_err = None
    for drv in drivers_to_try:
        try:
            extra_flags = ";TrustServerCertificate=yes" if "18" in drv else ""
            conn_str = (
                f"Driver={{{drv}}};"
                f"Server={config.DB_SERVER};"
                f"Database={config.DB_NAME};"
                f"Trusted_Connection=yes;{extra_flags}"
            )
            conn = pyodbc.connect(conn_str, timeout=5)
            return conn
        except Exception as e:
            last_err = e
            continue
    raise RuntimeError(f"Không thể kết nối SQL Server '{config.DB_NAME}' trên '{config.DB_SERVER}': {last_err}")

def log_audit_event(action: str, performed_by: Optional[str], status_str: str, details: Optional[Dict[str, Any]] = None, client_ip: Optional[str] = None):
    try:
        conn = get_db_connection()
        cur = conn.cursor()
        detail_json = json.dumps(details, ensure_ascii=False) if details else None
        cur.execute(
            """
            INSERT INTO dbo.ca_audit_logs (action, performed_by, client_ip, status, details, created_at)
            VALUES (?, ?, ?, ?, ?, SYSUTCDATETIME())
            """,
            (action, performed_by, client_ip, status_str, detail_json)
        )
        conn.commit()
        conn.close()
    except Exception as ex:
        print(f"[AUDIT LOG ERROR] {ex}")

def init_root_ca() -> None:
    global ROOT_PRIVATE_KEY, ROOT_CERTIFICATE
    CA_KEYS_DIR.mkdir(parents=True, exist_ok=True)
    
    if ROOT_KEY_PATH.exists() and ROOT_CRT_PATH.exists():
        try:
            with open(ROOT_KEY_PATH, "rb") as f:
                ROOT_PRIVATE_KEY = serialization.load_pem_private_key(f.read(), password=None)
            with open(ROOT_CRT_PATH, "rb") as f:
                ROOT_CERTIFICATE = x509.load_pem_x509_certificate(f.read())
            print(f"[ROOT CA] Đã nạp thành công Root CA từ đĩa: {ROOT_CRT_PATH}")
            return
        except Exception as ex:
            print(f"[ROOT CA WARNING] Nạp thất bại, tạo mới: {ex}")

    print("[ROOT CA] Đang sinh mới Root CA RSA-4096 (hạn 10 năm)...")
    ROOT_PRIVATE_KEY = rsa.generate_private_key(
        public_exponent=65537,
        key_size=4096,
        backend=default_backend()
    )

    root_name = x509.Name([
        x509.NameAttribute(NameOID.COUNTRY_NAME, "VN"),
        x509.NameAttribute(NameOID.ORGANIZATION_NAME, "Homely Real Estate PKI Authority"),
        x509.NameAttribute(NameOID.ORGANIZATIONAL_UNIT_NAME, "Security CA Services"),
        x509.NameAttribute(NameOID.COMMON_NAME, "Homely Root CA"),
    ])

    now_utc = datetime.now(timezone.utc)
    ROOT_CERTIFICATE = (
        x509.CertificateBuilder()
        .subject_name(root_name)
        .issuer_name(root_name)
        .public_key(ROOT_PRIVATE_KEY.public_key())
        .serial_number(x509.random_serial_number())
        .not_valid_before(now_utc - timedelta(minutes=5))
        .not_valid_after(now_utc + timedelta(days=3650))
        .add_extension(x509.BasicConstraints(ca=True, path_length=None), critical=True)
        .add_extension(
            x509.KeyUsage(
                digital_signature=True, content_commitment=False, key_encipherment=False,
                data_encipherment=False, key_agreement=False, key_cert_sign=True, crl_sign=True,
                encipher_only=False, decipher_only=False
            ),
            critical=True
        )
        .add_extension(x509.SubjectKeyIdentifier.from_public_key(ROOT_PRIVATE_KEY.public_key()), critical=False)
        .sign(ROOT_PRIVATE_KEY, hashes.SHA256())
    )

    with open(ROOT_KEY_PATH, "wb") as f:
        f.write(ROOT_PRIVATE_KEY.private_bytes(
            encoding=serialization.Encoding.PEM,
            format=serialization.PrivateFormat.PKCS8,
            encryption_algorithm=serialization.NoEncryption()
        ))

    with open(ROOT_CRT_PATH, "wb") as f:
        f.write(ROOT_CERTIFICATE.public_bytes(serialization.Encoding.PEM))

    print(f"[ROOT CA] Đã tạo thành công Root CA tại: {ROOT_CRT_PATH}")
    log_audit_event("ROOT_CA_INIT", "SYSTEM", "SUCCESS", {"key_size": 4096, "validity_days": 3650})

def send_otp_notification(email_to: str, cccd: str, otp_code: str, purpose: str, contract_hash: Optional[str] = None) -> bool:
    purpose_desc = "ĐĂNG KÝ CẤP CHỨNG THƯ SỐ" if purpose.upper() == "REGISTER" else "KÝ SỐ HỢP ĐỒNG ĐIỆN TỬ"
    
    print("\n" + "=" * 70)
    print(" [HOMELY CA - DỊCH VỤ XÁC THỰC MÃ OTP ĐA NHÂN TỐ (5 PHÚT)]")
    print("=" * 70)
    print(f" Chủ thể CCCD:       {cccd}")
    print(f" Email nhận mã:      {email_to}")
    print(f" Mục đích sử dụng:   {purpose.upper()} ({purpose_desc})")
    if contract_hash:
        print(f" Mã băm SHA-256 HĐ:  {contract_hash}")
    print("-" * 70)
    print(f" >>> MÃ XÁC THỰC OTP (6 SỐ): [ {otp_code} ] <<< (Hết hạn sau 5 phút)")
    print("=" * 70 + "\n")

    smtp_user = getattr(config, "SMTP_EMAIL", "").strip()
    smtp_pass = getattr(config, "SMTP_APP_PASSWORD", "").strip()

    if not smtp_user or not smtp_pass:
        print("[OTP SMTP INFO] Chưa cấu hình SMTP Gmail -> Tự động Fallback sang hiển thị Terminal.")
        return True

    try:
        msg = MIMEMultipart("alternative")
        msg["Subject"] = f"[Homely CA] Mã xác thực OTP {purpose.upper()} - {otp_code}"
        msg["From"] = f"Homely CA Service <{smtp_user}>"
        msg["To"] = email_to

        html_body = f"""
        <html>
        <body style="font-family: Arial, sans-serif; background-color: #f4f7fb; padding: 20px;">
            <div style="max-width: 500px; margin: auto; background: #ffffff; border-radius: 8px; padding: 25px; box-shadow: 0 2px 8px rgba(0,0,0,0.08);">
                <h2 style="color: #1D63DC; margin-top: 0;">Homely Digital PKI Authority</h2>
                <p>Kính gửi Quý khách có số CCCD: <strong>{cccd}</strong>,</p>
                <p>Hệ thống nhận được yêu cầu <strong>{purpose_desc}</strong>.</p>
                {f'<p style="font-size: 12px; color: #555; word-break: break-all;">Mã băm hợp đồng (SHA-256):<br><code>{contract_hash}</code></p>' if contract_hash else ''}
                <div style="background-color: #f0f4ff; border-left: 4px solid #1D63DC; padding: 15px; margin: 20px 0; text-align: center;">
                    <span style="font-size: 14px; color: #555;">MÃ XÁC THỰC OTP:</span><br>
                    <span style="font-size: 32px; font-weight: bold; color: #1D63DC; letter-spacing: 4px;">{otp_code}</span>
                </div>
                <p style="color: #d9534f; font-size: 13px;">* Hiệu lực trong <strong>5 phút</strong>. Không chia sẻ mã này cho ai.</p>
            </div>
        </body>
        </html>
        """
        msg.attach(MIMEText(html_body, "html", "utf-8"))

        server = smtplib.SMTP("smtp.gmail.com", 587, timeout=10)
        server.starttls()
        server.login(smtp_user, smtp_pass)
        server.sendmail(smtp_user, [email_to], msg.as_string())
        server.quit()
        print(f"[OTP SMTP SUCCESS] Đã gửi email thành công tới: {email_to}")
        return True
    except Exception as ex:
        print(f"[OTP SMTP WARNING] Gửi email thất bại ({ex}). Fallback xem mã trên Terminal.")
        return False

@asynccontextmanager
async def lifespan(app: FastAPI):
    print("\n" + "=" * 70)
    print(" [HOMELY THIRD-PARTY DIGITAL CERTIFICATE AUTHORITY SERVER]")
    print(f" Lắng nghe tại:   http://{config.CA_HOST}:{config.CA_PORT}")
    print(f" Cơ sở dữ liệu:  {config.DB_NAME} (Server: {config.DB_SERVER})")
    print("=" * 70)
    try:
        conn = get_db_connection()
        cur = conn.cursor()
        cur.execute("SELECT COUNT(*) FROM dbo.ca_identities")
        count = cur.fetchone()[0]
        conn.close()
        print(f"[DATABASE CHECK] Kết nối thành công External_CA_DB (Đang có {count} danh tính).")
    except Exception as ex:
        print(f"[DATABASE ERROR] Chưa kết nối được Database: {ex}")

    try:
        init_root_ca()
    except Exception as ex:
        print(f"[ROOT CA ERROR] Lỗi khởi tạo Root CA: {ex}")

    yield
    print("\n[CA SERVER SHUTDOWN] Máy chủ CA đang dừng hoạt động...")

app = FastAPI(
    title="Homely Third-party Digital Certificate Authority (CA)",
    description="Headless PKI Service chứng thực chữ ký số độc lập cho hệ thống Homely",
    version="1.0.0",
    lifespan=lifespan,
    docs_url="/docs",
    redoc_url="/redoc"
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

class SendOtpRequest(BaseModel):
    cccd: str = Field(..., description="Số CCCD 12 số của chủ thể")
    email: Optional[str] = Field(None, description="Địa chỉ email nhận OTP (nếu để trống sẽ lấy từ DB)")
    purpose: str = Field(..., description="'REGISTER' (cấp chứng thư) hoặc 'SIGN' (ký hợp đồng)")
    contract_hash_sha256: Optional[str] = Field(None, description="Mã băm SHA-256 của hợp đồng (Bắt buộc khi purpose='SIGN')")

class RegisterCertRequest(BaseModel):
    cccd: str = Field(..., description="Số CCCD 12 số")
    full_name: str = Field(..., description="Họ và tên chủ thể chứng thư")
    email: str = Field(..., description="Email nhận mã OTP")
    phone: Optional[str] = Field(None, description="Số điện thoại")
    role: str = Field("Resident", description="'Admin' hoặc 'Resident'")
    pin: str = Field(..., description="Mã PIN 6 số bí mật để mã hóa Private Key bằng AES-256")
    otp: str = Field(..., description="Mã OTP 6 số đã nhận qua email với mục đích REGISTER")

class SignHashRequest(BaseModel):
    cccd: str = Field(..., description="Số CCCD của người ký")
    pin: str = Field(..., description="Mã PIN 6 số dùng giải mã Private Key trong RAM")
    otp: str = Field(..., description="Mã OTP 6 số đã nhận qua email với mục đích SIGN")
    contract_hash_sha256: str = Field(..., description="Mã băm SHA-256 (64 ký tự hex thường) của hợp đồng")

class PartySignature(BaseModel):
    cccd: Optional[str] = None
    full_name: Optional[str] = None
    signature_base64: str = Field(..., description="Chữ ký số Base64 (RSA-2048 PKCS#1 v1.5)")
    certificate_pem: str = Field(..., description="Chứng thư số X.509 v3 định dạng PEM (.crt)")

class VerifyContractRequest(BaseModel):
    contract_data: Optional[Union[Dict[str, Any], str]] = None
    contract_raw: Optional[str] = None
    contract_hash_sha256: str
    admin_signature: Optional[PartySignature] = None
    resident_signature: Optional[PartySignature] = None
    admin_signature_base64: Optional[str] = None
    admin_certificate_pem: Optional[str] = None
    resident_signature_base64: Optional[str] = None
    resident_certificate_pem: Optional[str] = None

class RevokeCertRequest(BaseModel):
    cccd: str
    serial_number: str
    reason: Optional[str] = "Người dùng yêu cầu thu hồi chứng thư số"

@app.get("/api/ca/health", tags=["Hệ thống"])
async def check_health():
    db_ok = False
    try:
        conn = get_db_connection()
        conn.close()
        db_ok = True
    except Exception:
        db_ok = False

    return {
        "service": "Homely Independent Third-Party CA",
        "status": "RUNNING",
        "database_connected": db_ok,
        "root_ca_loaded": ROOT_CERTIFICATE is not None,
        "server_time_utc": datetime.now(timezone.utc).isoformat()
    }

@app.get("/api/ca/root-cert", tags=["1. Root CA"])
async def get_root_certificate():
    if ROOT_CERTIFICATE is None:
        init_root_ca()

    crt_pem = ROOT_CERTIFICATE.public_bytes(serialization.Encoding.PEM).decode("utf-8")
    return {
        "status": "SUCCESS",
        "subject": ROOT_CERTIFICATE.subject.rfc4514_string(),
        "issuer": ROOT_CERTIFICATE.issuer.rfc4514_string(),
        "serial_number": hex(ROOT_CERTIFICATE.serial_number),
        "not_before": ROOT_CERTIFICATE.not_valid_before_utc.isoformat(),
        "not_after": ROOT_CERTIFICATE.not_valid_after_utc.isoformat(),
        "certificate_pem": crt_pem
    }

@app.get("/api/ca/root-cert/download", tags=["1. Root CA"])
async def download_root_certificate():
    if not ROOT_CRT_PATH.exists():
        raise HTTPException(status_code=404, detail="Không tìm thấy file ca_root.crt trên server.")
    return FileResponse(
        path=ROOT_CRT_PATH,
        filename="ca_root.crt",
        media_type="application/x-x509-ca-cert"
    )

@app.get("/api/ca/cert-status/{cccd}", tags=["1. Root CA"])
async def check_cert_status(cccd: str):
    cccd_clean = cccd.strip()
    try:
        conn = get_db_connection()
        cur = conn.cursor()
        cur.execute(
            """
            SELECT TOP 1 c.certificate_id, c.serial_number, c.subject_dn, c.certificate_pem,
                         c.not_before, c.not_after, c.status, i.role, i.full_name
            FROM dbo.ca_certificates c
            INNER JOIN dbo.ca_identities i ON c.cccd = i.cccd
            WHERE c.cccd = ?
            ORDER BY c.certificate_id DESC
            """,
            (cccd_clean,)
        )
        row = cur.fetchone()
        conn.close()

        if not row:
            return {
                "cccd": cccd_clean,
                "has_certificate": False,
                "status": "NOT_FOUND",
                "message": "Chưa có chứng thư số nào được cấp cho CCCD này."
            }

        cert_id, serial, subject_dn, cert_pem, not_before, not_after, status_str, role_str, full_name = row
        now_dt = datetime.now()
        is_expired = now_dt > not_after
        effective_status = "EXPIRED" if is_expired and status_str == "ACTIVE" else status_str

        return {
            "cccd": cccd_clean,
            "has_certificate": True,
            "status": effective_status,
            "full_name": full_name,
            "role": role_str,
            "serial_number": serial,
            "not_before": not_before.isoformat() if hasattr(not_before, "isoformat") else str(not_before),
            "not_after": not_after.isoformat() if hasattr(not_after, "isoformat") else str(not_after),
            "certificate_pem": cert_pem
        }
    except Exception as ex:
        raise HTTPException(status_code=500, detail=f"Lỗi truy vấn trạng thái chứng thư: {ex}")

@app.post("/api/ca/send-otp", tags=["2. OTP"])
@app.post("/api/ca/request-otp", tags=["2. OTP"])
async def send_otp(req: SendOtpRequest, request: Request):
    cccd_clean = req.cccd.strip()
    purpose_clean = req.purpose.strip().upper()

    if purpose_clean not in ["REGISTER", "SIGN"]:
        raise HTTPException(status_code=400, detail="Mục đích (purpose) chỉ được là 'REGISTER' hoặc 'SIGN'.")

    contract_hash = None
    if purpose_clean == "SIGN":
        if not req.contract_hash_sha256:
            raise HTTPException(status_code=400, detail="Mục đích SIGN bắt buộc phải truyền kèm 'contract_hash_sha256'.")
        contract_hash = req.contract_hash_sha256.strip().lower()
        if not re.match(r"^[0-9a-f]{64}$", contract_hash):
            raise HTTPException(status_code=400, detail="Mã 'contract_hash_sha256' không đúng định dạng SHA-256 (cần 64 ký tự Hex).")

    try:
        conn = get_db_connection()
        cur = conn.cursor()

        target_email = req.email.strip() if req.email else None
        if not target_email:
            cur.execute("SELECT email FROM dbo.ca_identities WHERE cccd = ?", (cccd_clean,))
            row = cur.fetchone()
            if row and row[0]:
                target_email = row[0]
            else:
                conn.close()
                raise HTTPException(status_code=400, detail="Không tìm thấy email của CCCD này. Vui lòng truyền tham số 'email'.")

        if purpose_clean == "SIGN":
            cur.execute(
                """
                SELECT TOP 1 certificate_id, status, not_after 
                FROM dbo.ca_certificates 
                WHERE cccd = ? AND status = 'ACTIVE' 
                ORDER BY certificate_id DESC
                """,
                (cccd_clean,)
            )
            cert_row = cur.fetchone()
            if not cert_row:
                conn.close()
                raise HTTPException(status_code=400, detail="CCCD chưa có chứng thư số hợp lệ (ACTIVE) để thực hiện ký số.")

        otp_code = f"{secrets.randbelow(1000000):06d}"
        now_dt = datetime.now(timezone.utc)
        expires_dt = now_dt + timedelta(minutes=5)

        if purpose_clean == "REGISTER":
            cur.execute(
                """
                IF NOT EXISTS (SELECT 1 FROM dbo.ca_identities WHERE cccd = ?)
                    INSERT INTO dbo.ca_identities (cccd, full_name, email, role, status)
                    VALUES (?, ?, ?, 'Resident', 'ACTIVE')
                """,
                (cccd_clean, cccd_clean, cccd_clean, target_email),
            )

        cur.execute(
            """
            UPDATE dbo.ca_otps
            SET is_used = 1
            WHERE cccd = ? AND purpose = ? AND is_used = 0
            """,
            (cccd_clean, purpose_clean)
        )

        cur.execute(
            """
            INSERT INTO dbo.ca_otps (cccd, otp_code, purpose, contract_hash_sha256, email_sent_to, is_used, expires_at, created_at)
            VALUES (?, ?, ?, ?, ?, 0, ?, SYSUTCDATETIME())
            """,
            (cccd_clean, otp_code, purpose_clean, contract_hash, target_email, expires_dt.strftime("%Y-%m-%d %H:%M:%S"))
        )
        conn.commit()
        conn.close()

        email_sent = send_otp_notification(target_email, cccd_clean, otp_code, purpose_clean, contract_hash)

        client_ip = request.client.host if request.client else None
        log_audit_event("SEND_OTP", cccd_clean, "SUCCESS", {
            "purpose": purpose_clean,
            "email": target_email,
            "contract_hash": contract_hash
        }, client_ip)

        parts = target_email.split("@")
        masked_email = f"{parts[0][:2]}***@{parts[1]}" if len(parts) == 2 and len(parts[0]) > 2 else target_email

        resp = {
            "status": "SUCCESS",
            "message": "Mã xác thực OTP 6 số đã được gửi từ CA Server (hiệu lực 5 phút).",
            "cccd": cccd_clean,
            "purpose": purpose_clean,
            "expires_in_seconds": 300,
            "resend_after_seconds": 60,
            "email_sent": email_sent,
            "email_sent_to": masked_email
        }
        if not email_sent:
            resp["debug_otp"] = otp_code
        return resp
    except HTTPException:
        raise
    except Exception as ex:
        raise HTTPException(status_code=500, detail=f"Lỗi phát hành OTP: {ex}")

@app.post("/api/ca/register-cert", tags=["3. Đăng ký & Cấp Cert"])
@app.post("/api/ca/issue-certificate", tags=["3. Đăng ký & Cấp Cert"])
async def register_certificate(req: RegisterCertRequest, request: Request):
    cccd_clean = req.cccd.strip()
    full_name_clean = req.full_name.strip()
    email_clean = req.email.strip()
    role_clean = req.role.strip()
    pin_clean = req.pin.strip()
    otp_clean = req.otp.strip()

    if not re.match(r"^\d{6}$", pin_clean):
        raise HTTPException(status_code=400, detail="Mã PIN bảo mật phải gồm đúng 6 chữ số.")

    if not re.match(r"^\d{6}$", otp_clean):
        raise HTTPException(status_code=400, detail="Mã OTP phải gồm đúng 6 chữ số.")

    conn = get_db_connection()
    cur = conn.cursor()

    try:
        cur.execute(
            """
            SELECT TOP 1 otp_id, expires_at, is_used
            FROM dbo.ca_otps
            WHERE cccd = ? AND otp_code = ? AND purpose = 'REGISTER'
            ORDER BY otp_id DESC
            """,
            (cccd_clean, otp_clean)
        )
        otp_row = cur.fetchone()
        if not otp_row:
            raise HTTPException(status_code=400, detail="Mã OTP không chính xác hoặc không khớp với CCCD đăng ký.")

        otp_id, expires_at, is_used = otp_row
        if is_used:
            raise HTTPException(status_code=400, detail="Mã OTP này đã được sử dụng trước đó.")

        now_utc = datetime.now(timezone.utc)
        expires_at_utc = expires_at.replace(tzinfo=timezone.utc) if expires_at.tzinfo is None else expires_at
        if now_utc > expires_at_utc:
            raise HTTPException(status_code=400, detail="Mã OTP đã hết hạn (hiệu lực 5 phút). Vui lòng gửi lại OTP mới.")

        cur.execute(
            "UPDATE dbo.ca_otps SET is_used = 1, used_at = SYSUTCDATETIME() WHERE otp_id = ?",
            (otp_id,)
        )

        user_private_key = rsa.generate_private_key(
            public_exponent=65537,
            key_size=2048,
            backend=default_backend()
        )
        user_public_key = user_private_key.public_key()

        encrypted_private_key_pem = user_private_key.private_bytes(
            encoding=serialization.Encoding.PEM,
            format=serialization.PrivateFormat.PKCS8,
            encryption_algorithm=serialization.BestAvailableEncryption(pin_clean.encode("utf-8"))
        ).decode("utf-8")

        public_key_pem = user_public_key.public_bytes(
            encoding=serialization.Encoding.PEM,
            format=serialization.PublicFormat.SubjectPublicKeyInfo
        ).decode("utf-8")

        if ROOT_PRIVATE_KEY is None or ROOT_CERTIFICATE is None:
            init_root_ca()

        subject_dn = x509.Name([
            x509.NameAttribute(NameOID.COUNTRY_NAME, "VN"),
            x509.NameAttribute(NameOID.ORGANIZATION_NAME, "Homely Real Estate PKI Authority"),
            x509.NameAttribute(NameOID.ORGANIZATIONAL_UNIT_NAME, role_clean),
            x509.NameAttribute(NameOID.SERIAL_NUMBER, cccd_clean),
            x509.NameAttribute(NameOID.COMMON_NAME, full_name_clean),
        ])

        cert_serial_int = x509.random_serial_number()
        cert_serial_hex = hex(cert_serial_int)
        not_before = now_utc - timedelta(minutes=5)
        not_after = now_utc + timedelta(days=730)

        user_certificate = (
            x509.CertificateBuilder()
            .subject_name(subject_dn)
            .issuer_name(ROOT_CERTIFICATE.subject)
            .public_key(user_public_key)
            .serial_number(cert_serial_int)
            .not_valid_before(not_before)
            .not_valid_after(not_after)
            .add_extension(x509.BasicConstraints(ca=False, path_length=None), critical=True)
            .add_extension(
                x509.KeyUsage(
                    digital_signature=True, content_commitment=True, key_encipherment=True,
                    data_encipherment=False, key_agreement=False, key_cert_sign=False,
                    crl_sign=False, encipher_only=False, decipher_only=False
                ),
                critical=True
            )
            .add_extension(x509.SubjectKeyIdentifier.from_public_key(user_public_key), critical=False)
            .add_extension(x509.AuthorityKeyIdentifier.from_issuer_public_key(ROOT_PRIVATE_KEY.public_key()), critical=False)
            .sign(ROOT_PRIVATE_KEY, hashes.SHA256())
        )

        user_cert_pem = user_certificate.public_bytes(serialization.Encoding.PEM).decode("utf-8")

        pin_hash = hashlib.sha256(pin_clean.encode("utf-8")).hexdigest()
        cur.execute(
            """
            IF EXISTS (SELECT 1 FROM dbo.ca_identities WHERE cccd = ?)
            BEGIN
                UPDATE dbo.ca_identities
                SET full_name = ?, email = ?, phone = ?, role = ?, pin_hash = ?, status = 'ACTIVE', updated_at = SYSUTCDATETIME()
                WHERE cccd = ?
            END
            ELSE
            BEGIN
                INSERT INTO dbo.ca_identities (cccd, full_name, email, phone, role, pin_hash, status, created_at, updated_at)
                VALUES (?, ?, ?, ?, ?, ?, 'ACTIVE', SYSUTCDATETIME(), SYSUTCDATETIME())
            END
            """,
            (cccd_clean, full_name_clean, email_clean, req.phone, role_clean, pin_hash, cccd_clean,
             cccd_clean, full_name_clean, email_clean, req.phone, role_clean, pin_hash)
        )

        cur.execute(
            """
            UPDATE dbo.ca_certificates
            SET status = 'REVOKED', revoked_at = SYSUTCDATETIME(), revocation_reason = N'Cấp mới chứng thư số thay thế'
            WHERE cccd = ? AND status = 'ACTIVE'
            """,
            (cccd_clean,)
        )

        cur.execute(
            """
            INSERT INTO dbo.ca_certificates (
                cccd, serial_number, subject_dn, issuer_dn, public_key_pem,
                encrypted_private_key_pem, certificate_pem, not_before, not_after, status, created_at
            )
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, 'ACTIVE', SYSUTCDATETIME())
            """,
            (
                cccd_clean, cert_serial_hex, subject_dn.rfc4514_string(),
                ROOT_CERTIFICATE.subject.rfc4514_string(), public_key_pem,
                encrypted_private_key_pem, user_cert_pem,
                not_before.strftime("%Y-%m-%d %H:%M:%S"), not_after.strftime("%Y-%m-%d %H:%M:%S")
            )
        )

        conn.commit()
        conn.close()

        del user_private_key
        gc.collect()

        client_ip = request.client.host if request.client else None
        log_audit_event("REGISTER_CERT", cccd_clean, "SUCCESS", {
            "serial_number": cert_serial_hex,
            "full_name": full_name_clean,
            "role": role_clean
        }, client_ip)

        return {
            "status": "SUCCESS",
            "message": "Đăng ký khóa bí mật tại CA và phát hành chứng thư số X.509 v3 thành công.",
            "cccd": cccd_clean,
            "full_name": full_name_clean,
            "role": role_clean,
            "serial_number": cert_serial_hex,
            "not_before": not_before.isoformat(),
            "not_after": not_after.isoformat(),
            "public_key": public_key_pem,
            "public_key_pem": public_key_pem,
            "certificate": user_cert_pem,
            "certificate_pem": user_cert_pem
        }

    except HTTPException:
        conn.rollback()
        conn.close()
        raise
    except Exception as ex:
        conn.rollback()
        conn.close()
        raise HTTPException(status_code=500, detail=f"Lỗi đăng ký cấp chứng thư: {ex}")

@app.post("/api/ca/sign-hash", tags=["4. Ký số Từ xa"])
@app.post("/api/ca/sign-contract", tags=["4. Ký số Từ xa"])
async def sign_hash(req: SignHashRequest, request: Request):
    cccd_clean = req.cccd.strip()
    pin_clean = req.pin.strip()
    otp_clean = req.otp.strip()
    contract_hash = req.contract_hash_sha256.strip().lower()

    if not re.match(r"^[0-9a-f]{64}$", contract_hash):
        raise HTTPException(status_code=400, detail="Mã 'contract_hash_sha256' không đúng định dạng Hex 64 ký tự của SHA-256.")

    if not re.match(r"^\d{6}$", pin_clean):
        raise HTTPException(status_code=400, detail="Mã PIN phải gồm đúng 6 chữ số.")

    if not re.match(r"^\d{6}$", otp_clean):
        raise HTTPException(status_code=400, detail="Mã OTP phải gồm đúng 6 chữ số.")

    conn = get_db_connection()
    cur = conn.cursor()

    try:
        cur.execute(
            """
            SELECT TOP 1 c.certificate_id, c.serial_number, c.encrypted_private_key_pem, c.certificate_pem, c.not_after, c.status, i.full_name
            FROM dbo.ca_certificates c
            LEFT JOIN dbo.ca_identities i ON c.cccd = i.cccd
            WHERE c.cccd = ? AND c.status = 'ACTIVE'
            ORDER BY c.certificate_id DESC
            """,
            (cccd_clean,)
        )
        cert_row = cur.fetchone()
        if not cert_row:
            raise HTTPException(status_code=404, detail="Không tìm thấy chứng thư số còn hiệu lực (ACTIVE) của CCCD này.")

        cert_id, cert_serial, enc_priv_pem, cert_pem, not_after, cert_status, signer_name = cert_row
        
        if datetime.now() > (not_after.replace(tzinfo=None) if getattr(not_after, "tzinfo", None) else not_after):
            raise HTTPException(status_code=400, detail="Chứng thư số đã hết hạn sử dụng. Vui lòng đăng ký cấp mới.")

        cur.execute(
            """
            SELECT TOP 1 otp_id, expires_at, is_used
            FROM dbo.ca_otps
            WHERE cccd = ? AND otp_code = ? AND purpose = 'SIGN' AND LOWER(contract_hash_sha256) = ?
            ORDER BY otp_id DESC
            """,
            (cccd_clean, otp_clean, contract_hash)
        )
        otp_row = cur.fetchone()
        if not otp_row:
            raise HTTPException(status_code=400, detail="Mã OTP không hợp lệ hoặc không khớp mã băm hợp đồng.")

        otp_id, expires_at, is_used = otp_row
        if is_used:
            raise HTTPException(status_code=400, detail="Mã OTP này đã được sử dụng.")

        now_utc = datetime.now(timezone.utc)
        expires_at_utc = expires_at.replace(tzinfo=timezone.utc) if expires_at.tzinfo is None else expires_at
        if now_utc > expires_at_utc:
            raise HTTPException(status_code=400, detail="Mã OTP đã hết hạn (hiệu lực 5 phút). Vui lòng gửi lại mã mới.")

        private_key = None
        try:
            private_key = serialization.load_pem_private_key(
                enc_priv_pem.encode("utf-8"),
                password=pin_clean.encode("utf-8"),
                backend=default_backend()
            )
        except Exception:
            raise HTTPException(status_code=400, detail="Mã PIN không chính xác. Không thể giải mã khóa bí mật.")

        try:
            digest_bytes = bytes.fromhex(contract_hash)
            signature_bytes = private_key.sign(
                digest_bytes,
                padding.PKCS1v15(),
                Prehashed(hashes.SHA256())
            )
            signature_base64 = base64.b64encode(signature_bytes).decode("utf-8")
        finally:
            if private_key is not None:
                del private_key
            gc.collect()

        cur.execute(
            "UPDATE dbo.ca_otps SET is_used = 1, used_at = SYSUTCDATETIME() WHERE otp_id = ?",
            (otp_id,)
        )

        client_ip = request.client.host if request.client else None
        cur.execute(
            """
            INSERT INTO dbo.ca_signature_logs (cccd, certificate_id, contract_hash_sha256, signature_base64, client_ip, signed_at, status)
            VALUES (?, ?, ?, ?, ?, SYSUTCDATETIME(), 'SUCCESS')
            """,
            (cccd_clean, cert_id, contract_hash, signature_base64, client_ip)
        )

        conn.commit()
        conn.close()

        log_audit_event("SIGN_HASH", cccd_clean, "SUCCESS", {
            "contract_hash": contract_hash,
            "certificate_id": cert_id
        }, client_ip)

        return {
            "status": "SUCCESS",
            "message": "Ký số hợp đồng từ xa thành công.",
            "cccd": cccd_clean,
            "contract_hash_sha256": contract_hash,
            "signature": signature_base64,
            "signature_base64": signature_base64,
            "certificate_pem": cert_pem,
            "serial_number": cert_serial,
            "signer_name": signer_name,
            "issuer": ROOT_CERTIFICATE.subject.rfc4514_string() if ROOT_CERTIFICATE else "Homely Root CA",
            "signed_at_utc": datetime.now(timezone.utc).isoformat()
        }

    except HTTPException:
        conn.rollback()
        conn.close()
        raise
    except Exception as ex:
        conn.rollback()
        conn.close()
        raise HTTPException(status_code=500, detail=f"Lỗi thực hiện ký số: {ex}")

def verify_party_signature(
    party_name: str,
    cert_pem: str,
    signature_base64: str,
    expected_hash_hex: str
) -> Dict[str, Any]:
    result = {
        "party": party_name,
        "valid": False,
        "signer_name": None,
        "signer_cccd": None,
        "signer_ou": None,
        "serial_number": None,
        "root_ca_verified": False,
        "revocation_status": "UNKNOWN",
        "signature_verified": False,
        "message": ""
    }

    try:
        user_cert = x509.load_pem_x509_certificate(cert_pem.encode("utf-8"))
        result["serial_number"] = hex(user_cert.serial_number)

        for attr in user_cert.subject:
            if attr.oid == NameOID.COMMON_NAME:
                result["signer_name"] = str(attr.value)
            elif attr.oid == NameOID.SERIAL_NUMBER:
                result["signer_cccd"] = str(attr.value)
            elif attr.oid == NameOID.ORGANIZATIONAL_UNIT_NAME:
                result["signer_ou"] = str(attr.value)

        if ROOT_CERTIFICATE is None:
            init_root_ca()

        root_pub = ROOT_CERTIFICATE.public_key()
        try:
            root_pub.verify(
                user_cert.signature,
                user_cert.tbs_certificate_bytes,
                padding.PKCS1v15(),
                user_cert.signature_hash_algorithm
            )
            result["root_ca_verified"] = True
        except Exception:
            result["message"] = f"Chứng thư số của {party_name} KHÔNG được cấp hoặc công nhận bởi Homely Root CA."
            return result

        now_utc = datetime.now(timezone.utc)
        if now_utc < user_cert.not_valid_before_utc or now_utc > user_cert.not_valid_after_utc:
            result["message"] = f"Chứng thư số của {party_name} đã hết hạn hoặc chưa đến ngày hiệu lực."
            return result

        try:
            conn = get_db_connection()
            cur = conn.cursor()
            cur.execute(
                "SELECT status, revocation_reason FROM dbo.ca_certificates WHERE serial_number = ?",
                (result["serial_number"],)
            )
            db_row = cur.fetchone()
            conn.close()

            if db_row:
                db_status, reason = db_row
                result["revocation_status"] = db_status
                if db_status == "REVOKED":
                    result["message"] = f"Chứng thư số của {party_name} ĐÃ BỊ THU HỒI trên hệ thống CA (Lý do: {reason})."
                    return result
                elif db_status != "ACTIVE":
                    result["message"] = f"Trạng thái chứng thư số của {party_name} không hợp lệ ({db_status})."
                    return result
            else:
                result["revocation_status"] = "NOT_IN_DB"
                result["message"] = f"Số serial chứng thư số của {party_name} không tồn tại trong hệ thống External_CA_DB."
                return result
        except Exception as db_err:
            result["message"] = f"Lỗi kiểm tra trạng thái thu hồi trong CSDL: {db_err}"
            return result

        try:
            user_pub = user_cert.public_key()
            sig_bytes = base64.b64decode(signature_base64)
            hash_digest_bytes = bytes.fromhex(expected_hash_hex)

            user_pub.verify(
                sig_bytes,
                hash_digest_bytes,
                padding.PKCS1v15(),
                Prehashed(hashes.SHA256())
            )
            result["signature_verified"] = True
            result["valid"] = True
            result["message"] = f"Chữ ký số của {party_name} ({result['signer_name']}) hoàn toàn hợp lệ."
            return result
        except Exception:
            result["message"] = f"Chữ ký số của {party_name} KHÔNG khớp với dữ liệu hợp đồng hoặc đã bị giả mạo."
            return result

    except Exception as ex:
        result["message"] = f"Lỗi phân tích chứng thư/chữ ký của {party_name}: {ex}"
        return result

@app.post("/api/ca/verify-contract", tags=["5. Giám định Hợp đồng"])
async def verify_contract(req: VerifyContractRequest, request: Request):
    claimed_hash = req.contract_hash_sha256.strip().lower()
    
    admin_sig_b64 = None
    admin_crt_pem = None
    if req.admin_signature:
        admin_sig_b64 = req.admin_signature.signature_base64
        admin_crt_pem = req.admin_signature.certificate_pem
    elif req.admin_signature_base64 and req.admin_certificate_pem:
        admin_sig_b64 = req.admin_signature_base64
        admin_crt_pem = req.admin_certificate_pem

    resident_sig_b64 = None
    resident_crt_pem = None
    if req.resident_signature:
        resident_sig_b64 = req.resident_signature.signature_base64
        resident_crt_pem = req.resident_signature.certificate_pem
    elif req.resident_signature_base64 and req.resident_certificate_pem:
        resident_sig_b64 = req.resident_signature_base64
        resident_crt_pem = req.resident_certificate_pem

    if not admin_sig_b64 or not admin_crt_pem:
        raise HTTPException(status_code=400, detail="Thiếu chữ ký số hoặc chứng thư số của Bên Quản Lý (Admin).")

    if not resident_sig_b64 or not resident_crt_pem:
        raise HTTPException(status_code=400, detail="Thiếu chữ ký số hoặc chứng thư số của Bên Cư Dân (Resident).")

    computed_hash = None
    integrity_passed = False
    integrity_message = ""

    if req.contract_data is not None:
        if isinstance(req.contract_data, dict):
            canonical_json_str = json.dumps(req.contract_data, sort_keys=True, separators=(',', ':'), ensure_ascii=False)
            computed_hash = hashlib.sha256(canonical_json_str.encode("utf-8")).hexdigest().lower()
        elif isinstance(req.contract_data, str):
            computed_hash = hashlib.sha256(req.contract_data.encode("utf-8")).hexdigest().lower()
    elif req.contract_raw is not None:
        computed_hash = hashlib.sha256(req.contract_raw.encode("utf-8")).hexdigest().lower()

    if computed_hash is not None:
        if computed_hash == claimed_hash:
            integrity_passed = True
            integrity_message = "Mã băm SHA-256 tính toán khớp 100% với nội dung gốc. Hợp đồng hoàn toàn nguyên bản."
        else:
            integrity_passed = False
            integrity_message = (
                f"CẢNH BÁO: Dữ liệu hợp đồng đã bị can thiệp/chỉnh sửa! "
                f"Mã băm tính lại ({computed_hash}) không khớp với mã băm cam kết ({claimed_hash})."
            )
    else:
        raise HTTPException(
            status_code=400,
            detail="Thiếu dữ liệu hợp đồng gốc (contract_data hoặc contract_raw) để tính lại SHA-256.",
        )

    admin_result = verify_party_signature(
        party_name="Bên Quản Lý (Admin)",
        cert_pem=admin_crt_pem,
        signature_base64=admin_sig_b64,
        expected_hash_hex=claimed_hash
    )

    resident_result = verify_party_signature(
        party_name="Bên Cư Dân (Resident)",
        cert_pem=resident_crt_pem,
        signature_base64=resident_sig_b64,
        expected_hash_hex=claimed_hash
    )

    # Đối chiếu danh tính (CCCD & vai trò) trong chứng thư X.509 với contract_data
    if isinstance(req.contract_data, dict):
        expected_admin_cccd = str(req.contract_data.get("admin_cccd") or "").strip()
        expected_resident_cccd = str(req.contract_data.get("resident_cccd") or "").strip()

        if not expected_admin_cccd or not expected_resident_cccd:
            if not expected_admin_cccd:
                admin_result["valid"] = False
                admin_result["message"] = "Thiếu admin_cccd trong dữ liệu hợp đồng để đối chiếu chứng thư."
            if not expected_resident_cccd:
                resident_result["valid"] = False
                resident_result["message"] = "Thiếu resident_cccd trong dữ liệu hợp đồng để đối chiếu chứng thư."
        elif expected_admin_cccd == expected_resident_cccd:
            admin_result["valid"] = False
            resident_result["valid"] = False
            admin_result["message"] = "CCCD của Bên Quản Lý và Bên Cư Dân không được trùng nhau."
            resident_result["message"] = "CCCD của Bên Quản Lý và Bên Cư Dân không được trùng nhau."
        else:
            if admin_result["valid"]:
                if admin_result.get("signer_cccd") != expected_admin_cccd:
                    admin_result["valid"] = False
                    admin_result["message"] = (
                        f"Lệch CCCD chủ thể Admin: chứng thư mang CCCD '{admin_result.get('signer_cccd')}' "
                        f"nhưng hợp đồng ghi '{expected_admin_cccd}'."
                    )
                elif admin_result.get("signer_ou") != "Admin":
                    admin_result["valid"] = False
                    admin_result["message"] = (
                        f"Sai vai trò chứng thư Admin: OU='{admin_result.get('signer_ou')}' (yêu cầu 'Admin')."
                    )

            if resident_result["valid"]:
                if resident_result.get("signer_cccd") != expected_resident_cccd:
                    resident_result["valid"] = False
                    resident_result["message"] = (
                        f"Lệch CCCD chủ thể Cư dân: chứng thư mang CCCD '{resident_result.get('signer_cccd')}' "
                        f"nhưng hợp đồng ghi '{expected_resident_cccd}'."
                    )

    contract_is_valid = integrity_passed and admin_result["valid"] and resident_result["valid"]

    verdict_summary = ""
    if contract_is_valid:
        verdict_summary = "HỢP ĐỒNG HỢP PHÁP VÀ TOÀN VẸN. Cả hai bên đã ký số hợp lệ bằng chứng thư số được Homely CA chứng thực."
    else:
        reasons = []
        if not integrity_passed:
            reasons.append("Nội dung hợp đồng bị sai lệch mã băm")
        if not admin_result["valid"]:
            reasons.append(f"Chữ ký Admin không hợp lệ ({admin_result['message']})")
        if not resident_result["valid"]:
            reasons.append(f"Chữ ký Cư dân không hợp lệ ({resident_result['message']})")
        verdict_summary = "HỢP ĐỒNG KHÔNG HỢP LỆ HOẶC ĐÃ BỊ THAY ĐỔI: " + "; ".join(reasons)

    client_ip = request.client.host if request.client else None
    log_audit_event("VERIFY_CONTRACT", None, "SUCCESS" if contract_is_valid else "FAILED", {
        "claimed_hash": claimed_hash,
        "contract_is_valid": contract_is_valid,
        "admin_valid": admin_result["valid"],
        "resident_valid": resident_result["valid"]
    }, client_ip)

    return {
        "status": "SUCCESS",
        "is_valid": contract_is_valid,
        "verdict": verdict_summary,
        "integrity_check": {
            "passed": integrity_passed,
            "claimed_hash": claimed_hash,
            "computed_hash": computed_hash,
            "details": integrity_message
        },
        "admin_verification": admin_result,
        "resident_verification": resident_result,
        "timestamp_utc": datetime.now(timezone.utc).isoformat()
    }

@app.post("/api/ca/revoke-cert", tags=["Quản lý Chứng thư"])
async def revoke_certificate(req: RevokeCertRequest, request: Request):
    try:
        conn = get_db_connection()
        cur = conn.cursor()
        cur.execute(
            """
            UPDATE dbo.ca_certificates
            SET status = 'REVOKED', revoked_at = SYSUTCDATETIME(), revocation_reason = ?
            WHERE cccd = ? AND serial_number = ? AND status = 'ACTIVE'
            """,
            (req.reason, req.cccd.strip(), req.serial_number.strip())
        )
        rows_affected = cur.rowcount
        conn.commit()
        conn.close()

        if rows_affected == 0:
            raise HTTPException(status_code=404, detail="Không tìm thấy chứng thư ACTIVE nào khớp thông tin để thu hồi.")

        client_ip = request.client.host if request.client else None
        log_audit_event("REVOKE_CERT", req.cccd.strip(), "SUCCESS", {
            "serial_number": req.serial_number.strip(),
            "reason": req.reason
        }, client_ip)

        return {
            "status": "SUCCESS",
            "message": f"Chứng thư số serial {req.serial_number} đã được thu hồi thành công.",
            "cccd": req.cccd.strip(),
            "serial_number": req.serial_number.strip()
        }
    except HTTPException:
        raise
    except Exception as ex:
        raise HTTPException(status_code=500, detail=f"Lỗi thu hồi chứng thư: {ex}")

@app.get("/api/ca/audit-logs", tags=["Hệ thống"])
async def get_audit_logs(limit: int = 50):
    try:
        conn = get_db_connection()
        cur = conn.cursor()
        cur.execute(
            f"""
            SELECT TOP {min(limit, 200)} audit_id, action, performed_by, client_ip, status, details, created_at
            FROM dbo.ca_audit_logs
            ORDER BY audit_id DESC
            """
        )
        rows = cur.fetchall()
        conn.close()

        logs = []
        for r in rows:
            logs.append({
                "audit_id": r[0],
                "action": r[1],
                "performed_by": r[2],
                "client_ip": r[3],
                "status": r[4],
                "details": json.loads(r[5]) if r[5] else None,
                "created_at": r[6].isoformat() if hasattr(r[6], "isoformat") else str(r[6])
            })

        return {"status": "SUCCESS", "count": len(logs), "logs": logs}
    except Exception as ex:
        raise HTTPException(status_code=500, detail=f"Lỗi truy vấn audit log: {ex}")

if __name__ == "__main__":
    import uvicorn
    uvicorn.run(
        "ca_server:app",
        host=config.CA_HOST,
        port=config.CA_PORT,
        reload=False,
        log_level="info"
    )

