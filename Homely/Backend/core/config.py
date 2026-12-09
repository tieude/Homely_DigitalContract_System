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

    # PostgreSQL
    DB_HOST: str = os.getenv("DB_HOST", "localhost")
    DB_PORT: int = int(os.getenv("DB_PORT", "5432"))
    DB_NAME: str = os.getenv("DB_NAME", "homely_contract_db")
    DB_USER: str = os.getenv("DB_USER", "postgres")
    DB_PASSWORD: str = os.getenv("DB_PASSWORD", "")
    DATABASE_URL: str = os.getenv("DATABASE_URL", "").strip()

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

    def build_conn_kwargs(self) -> dict:
        if self.DATABASE_URL:
            return {"dsn": self.DATABASE_URL}
        return {
            "host": self.DB_HOST,
            "port": self.DB_PORT,
            "dbname": self.DB_NAME,
            "user": self.DB_USER,
            "password": self.DB_PASSWORD,
        }


settings = Settings()
