"""SQL Server connection and query helpers via pyodbc.
Includes mandatory ODBC type -155 (DATETIMEOFFSET) output converter.
"""
from datetime import date, datetime, timedelta, timezone
from decimal import Decimal
import struct
from typing import Any, Iterator

from fastapi import HTTPException
import pyodbc

from core.config import settings


def handle_datetimeoffset(dto_value: Any) -> Any:
    """Convert SQL Server DATETIMEOFFSET (ODBC type -155) to ISO 8601 string."""
    if dto_value is None:
        return None
    if isinstance(dto_value, str):
        return dto_value
    if isinstance(dto_value, bytes):
        if len(dto_value) >= 20:
            year, month, day, hour, minute, second, fraction, tz_h, tz_m = struct.unpack(
                "<6hI2h", dto_value[:20]
            )
            us = fraction // 1000 if fraction else 0
            tz = timezone(timedelta(hours=tz_h, minutes=tz_m))
            try:
                return datetime(year, month, day, hour, minute, second, us, tz).isoformat()
            except Exception:
                return f"{year:04d}-{month:02d}-{day:02d} {hour:02d}:{minute:02d}:{second:02d}"
        return str(dto_value)
    if hasattr(dto_value, "isoformat"):
        return dto_value.isoformat()
    return str(dto_value)


def create_connection(autocommit: bool = False) -> pyodbc.Connection:
    """Open a pyodbc connection with -155 DATETIMEOFFSET converter registered."""
    dsn = settings.build_conn_str()
    try:
        conn = pyodbc.connect(dsn, autocommit=autocommit, timeout=10)
        conn.add_output_converter(-155, handle_datetimeoffset)
        return conn
    except pyodbc.Error as exc:
        raise HTTPException(status_code=503, detail=f"Không thể kết nối SQL Server: {exc}") from exc


def get_db() -> Iterator[pyodbc.Connection]:
    """FastAPI dependency yielding a transactional pyodbc connection."""
    conn = create_connection(autocommit=False)
    try:
        yield conn
    finally:
        conn.close()


def _serialize_value(val: Any) -> Any:
    if isinstance(val, Decimal):
        return int(val) if val % 1 == 0 else float(val)
    if isinstance(val, (datetime, date)):
        return val.isoformat()
    return val


def row_to_dict(cursor: pyodbc.Cursor, row: Any) -> dict[str, Any] | None:
    if row is None:
        return None
    cols = [col[0] for col in cursor.description]
    return {col: _serialize_value(val) for col, val in zip(cols, row)}


def query_all(conn: pyodbc.Connection, sql: str, params: tuple = ()) -> list[dict[str, Any]]:
    cur = conn.cursor()
    cur.execute(sql, params)
    if cur.description is None:
        return []
    return [row_to_dict(cur, r) for r in cur.fetchall()]


def query_one(conn: pyodbc.Connection, sql: str, params: tuple = ()) -> dict[str, Any] | None:
    cur = conn.cursor()
    cur.execute(sql, params)
    if cur.description is None:
        return None
    row = cur.fetchone()
    return row_to_dict(cur, row) if row else None


def query_scalar(conn: pyodbc.Connection, sql: str, params: tuple = ()) -> Any:
    cur = conn.cursor()
    cur.execute(sql, params)
    row = cur.fetchone()
    return row[0] if row else None


def execute(conn: pyodbc.Connection, sql: str, params: tuple = (), commit: bool = False) -> int:
    cur = conn.cursor()
    cur.execute(sql, params)
    rowcount = cur.rowcount
    if commit:
        conn.commit()
    return rowcount
