"""Centralized configuration loader from Backend/.env."""
import os
from pathlib import Path
from dotenv import load_dotenv

BASE_DIR = Path(__file__).resolve().parent.parent
ENV_PATH = BASE_DIR / ".env"

load_dotenv(dotenv_path=ENV_PATH, override=False)


class Settings:
    APP_HOST: str = os.getenv("APP_HOST", "0.0.0.0")
    APP_PORT: int = int(os.getenv("APP_PORT", "5000"))
    CORS_ORIGINS: list[str] = [
        o.strip() for o in os.getenv("CORS_ORIGINS", "*").split(",") if o.strip()
    ]

    # SQL Server
    DB_SERVER: str = os.getenv("DB_SERVER", "localhost")
    DB_NAME: str = os.getenv("DB_NAME", "Homely_Contract_DB")
    DB_AUTH: str = os.getenv("DB_AUTH", "windows").lower()
    DB_USER: str = os.getenv("DB_USER", "")
    DB_PASSWORD: str = os.getenv("DB_PASSWORD", "")
    SQLSERVER_ODBC_CONNECTION: str = os.getenv("SQLSERVER_ODBC_CONNECTION", "").strip()

    # JWT
    JWT_SECRET: str = os.getenv("JWT_SECRET", "homely_dev_secret_change_me_2026")
    JWT_ALGORITHM: str = os.getenv("JWT_ALGORITHM", "HS256")
    ACCESS_TOKEN_EXPIRE_MINUTES: int = int(os.getenv("ACCESS_TOKEN_EXPIRE_MINUTES", "60"))
    REFRESH_TOKEN_EXPIRE_DAYS: int = int(os.getenv("REFRESH_TOKEN_EXPIRE_DAYS", "30"))

    # OTP & SMTP
    OTP_ENABLED: bool = os.getenv("OTP_ENABLED", "false").strip().lower() in ("1", "true", "yes")
    SMTP_HOST: str = os.getenv("SMTP_HOST", "smtp.gmail.com")
    SMTP_PORT: int = int(os.getenv("SMTP_PORT", "587"))
    SMTP_USER: str = os.getenv("SMTP_USER", "")
    SMTP_PASSWORD: str = os.getenv("SMTP_PASSWORD", "")
    SMTP_FROM: str = os.getenv("SMTP_FROM", "")

    # SePay & VietQR
    SEPAY_API_KEY: str = os.getenv("SEPAY_API_KEY", "").strip()
    BANK_ID: str = os.getenv("BANK_ID", "MB").strip()
    BANK_ACCOUNT_NO: str = os.getenv("BANK_ACCOUNT_NO", "").strip()
    BANK_ACCOUNT_NAME: str = os.getenv("BANK_ACCOUNT_NAME", "").strip()
    VIETQR_TEMPLATE: str = os.getenv("VIETQR_TEMPLATE", "compact2").strip() or "compact2"
    PAYMENT_CODE_PREFIX: str = os.getenv("PAYMENT_CODE_PREFIX", "HOMELY").strip() or "HOMELY"

    # Thirdparty CA
    THIRDPARTY_CA_URL: str = os.getenv("THIRDPARTY_CA_URL", "http://localhost:5050").rstrip("/")

    # Uploads directory
    UPLOAD_DIR: Path = BASE_DIR / "uploads"

    def build_conn_str(self) -> str:
        if self.SQLSERVER_ODBC_CONNECTION:
            return self.SQLSERVER_ODBC_CONNECTION
        if self.DB_AUTH == "sql" and self.DB_USER:
            return (
                f"Driver={{ODBC Driver 18 for SQL Server}};Server={self.DB_SERVER};"
                f"Database={self.DB_NAME};UID={self.DB_USER};PWD={self.DB_PASSWORD};"
                f"Encrypt=yes;TrustServerCertificate=yes;"
            )
        return (
            f"Driver={{ODBC Driver 18 for SQL Server}};Server={self.DB_SERVER};"
            f"Database={self.DB_NAME};Trusted_Connection=yes;Encrypt=yes;TrustServerCertificate=yes;"
        )


settings = Settings()
