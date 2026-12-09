"""
=============================================================================
HOMELY THIRD-PARTY CERTIFICATE AUTHORITY (EXTERNAL CA) CONFIGURATION
=============================================================================
Cấu hình kết nối PostgreSQL, SMTP và máy chủ CA qua biến môi trường (.env).
=============================================================================
"""

import os
from pathlib import Path
from dotenv import load_dotenv

BASE_DIR = Path(__file__).resolve().parent
load_dotenv(BASE_DIR / ".env")

DB_HOST = os.getenv("DB_HOST", "localhost")
DB_PORT = int(os.getenv("DB_PORT", "5432"))
DB_NAME = os.getenv("DB_NAME", "external_ca_db")
DB_USER = os.getenv("DB_USER", "postgres")
DB_PASSWORD = os.getenv("DB_PASSWORD", "")
DATABASE_URL = os.getenv("DATABASE_URL", "")

SMTP_EMAIL = os.getenv("SMTP_EMAIL", "")
SMTP_APP_PASSWORD = os.getenv("SMTP_APP_PASSWORD", "")

CA_HOST = os.getenv("CA_HOST", "0.0.0.0")
CA_PORT = int(os.getenv("CA_PORT", "5050"))


def build_conn_kwargs() -> dict:
    """Trả về tham số kết nối cho psycopg2.connect."""
    if DATABASE_URL:
        return {"dsn": DATABASE_URL, "connect_timeout": 5}
    return {
        "host": DB_HOST,
        "port": DB_PORT,
        "dbname": DB_NAME,
        "user": DB_USER,
        "password": DB_PASSWORD,
        "connect_timeout": 5,
    }
