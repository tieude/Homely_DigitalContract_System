"""PostgreSQL connection and query helpers via psycopg2."""
from datetime import date, datetime
from decimal import Decimal
from typing import Any, Iterator

from fastapi import HTTPException
import psycopg2
from psycopg2.extensions import connection as PgConnection, cursor as PgCursor

from core.config import settings


def create_connection(autocommit: bool = False) -> PgConnection:
    """Open a synchronous psycopg2 PostgreSQL connection."""
    kwargs = settings.build_conn_kwargs()
    try:
        conn = psycopg2.connect(connect_timeout=10, **kwargs)
        conn.autocommit = autocommit
        return conn
    except psycopg2.Error as exc:
        raise HTTPException(status_code=503, detail=f"Không thể kết nối PostgreSQL: {exc}") from exc


def get_db() -> Iterator[PgConnection]:
    """FastAPI dependency yielding a transactional psycopg2 connection."""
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


def row_to_dict(cursor: PgCursor, row: Any) -> dict[str, Any] | None:
    if row is None:
        return None
    cols = [col[0] for col in cursor.description]
    return {col: _serialize_value(val) for col, val in zip(cols, row)}


def query_all(conn: PgConnection, sql: str, params: tuple = ()) -> list[dict[str, Any]]:
    cur = conn.cursor()
    try:
        cur.execute(sql, params)
        if cur.description is None:
            return []
        return [row_to_dict(cur, r) for r in cur.fetchall()]
    finally:
        cur.close()


def query_one(conn: PgConnection, sql: str, params: tuple = ()) -> dict[str, Any] | None:
    cur = conn.cursor()
    try:
        cur.execute(sql, params)
        if cur.description is None:
            return None
        row = cur.fetchone()
        return row_to_dict(cur, row) if row else None
    finally:
        cur.close()


def query_scalar(conn: PgConnection, sql: str, params: tuple = ()) -> Any:
    cur = conn.cursor()
    try:
        cur.execute(sql, params)
        row = cur.fetchone()
        return row[0] if row else None
    finally:
        cur.close()


def execute(conn: PgConnection, sql: str, params: tuple = (), commit: bool = False) -> int:
    cur = conn.cursor()
    try:
        cur.execute(sql, params)
        rowcount = cur.rowcount
        if commit:
            conn.commit()
        return rowcount
    finally:
        cur.close()
