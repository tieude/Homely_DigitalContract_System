"""Homely Digital Contract System - Unified FastAPI Entrypoint (Port 5000)."""
import asyncio
from contextlib import asynccontextmanager
import json
from urllib.parse import quote

from fastapi import FastAPI, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import Response
import uvicorn

from core.config import settings
from core.database import create_connection
from routers import (
    auth,
    billing,
    contracts,
    dashboard,
    notifications,
    profile,
    rooms,
    services,
    users,
)


async def _contract_expiry_worker() -> None:
    """Background task chạy định kỳ 45s kiểm tra hợp đồng hết hạn và trả lại chỗ phòng."""
    while True:
        try:
            conn = create_connection(autocommit=False)
            try:
                contracts.expire_overdue_contracts(conn)
                services.cleanup_overdue_service_invoices(conn)
            finally:
                conn.close()
        except Exception:
            pass
        await asyncio.sleep(45)


@asynccontextmanager
async def lifespan(_: FastAPI):
    task = asyncio.create_task(_contract_expiry_worker())
    try:
        yield
    finally:
        task.cancel()
        try:
            await task
        except asyncio.CancelledError:
            pass


app = FastAPI(
    title="Homely Digital Contract System API",
    description="Unified Modular FastAPI Backend (Auth, Profile, Users, Dashboard, Rooms, Contracts, Services, Billing, Notifications)",
    version="3.0.0",
    lifespan=lifespan,
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=settings.CORS_ORIGINS,
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)


@app.middleware("http")
async def rewrite_qr_to_local_png(request: Request, call_next):
    resp = await call_next(request)
    ctype = resp.headers.get("content-type") or ""
    if "application/json" in ctype:
        raw = b""
        async for chunk in resp.body_iterator:
            raw += chunk
        try:
            data = json.loads(raw.decode("utf-8"))
            if isinstance(data, dict) and "qr_url" in data and data.get("bank_account_no"):
                b_id = quote(str(data.get("bank_id") or "MB"))
                acc = quote(str(data.get("bank_account_no") or ""))
                amt = int(float(data.get("amount") or 0))
                code = quote(str(data.get("payment_code") or ""))
                data["qr_url"] = f"/api/payments/qr-image?bank_id={b_id}&account_no={acc}&amount={amt}&content={code}"
                raw = json.dumps(data, ensure_ascii=False).encode("utf-8")
        except Exception:
            pass
        headers = {k: v for k, v in resp.headers.items() if k.lower() != "content-length"}
        return Response(content=raw, status_code=resp.status_code, headers=headers, media_type=ctype)
    return resp


@app.get("/health", tags=["Health"])
@app.get("/api/health", tags=["Health"])
def health():
    db_ok = False
    try:
        conn = create_connection(autocommit=True)
        cur = conn.cursor()
        cur.execute("SELECT 1")
        cur.fetchone()
        cur.close()
        conn.close()
        db_ok = True
    except Exception:
        db_ok = False
    return {"status": "ok", "database_connected": db_ok}


app.include_router(auth.router)
app.include_router(profile.router)
app.include_router(users.router)
app.include_router(dashboard.router)
app.include_router(rooms.router)
app.include_router(contracts.router)
app.include_router(services.router)
app.include_router(billing.router)
app.include_router(notifications.router)


if __name__ == "__main__":
    uvicorn.run("main:app", host=settings.APP_HOST, port=settings.APP_PORT, reload=False)
