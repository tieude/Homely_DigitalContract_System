# Homely Digital Contract System — Project Handoff & Architecture

## 1. Tổng quan kiến trúc
Hệ thống quản lý chung cư & hợp đồng điện tử **Homely** gồm 4 thành phần:
1. **Frontend Client**: C# WinForms (`Homely/Frontend/Homely.Client`) — **không chỉnh sửa**, giao tiếp REST API JSON với Backend chính.
2. **Backend Chính (Port 5000)**: FastAPI (`Homely/Backend/main.py`) — kết nối PostgreSQL (`homely_contract_db`) qua `psycopg2-binary` (đồng bộ).
3. **Third-party External CA Server (Port 5050)**: FastAPI (`Thirdparty_crs/BACKEND/ca_server.py`) — dịch vụ ký số độc lập (RSA-2048/4096 PKCS#1 v1.5, X.509 v3, AES-256 encrypted private key, OTP 5 phút), kết nối PostgreSQL (`external_ca_db`) qua `psycopg2-binary`.
4. **Database**: PostgreSQL trên Ubuntu Linux gồm 2 database:
   - `homely_contract_db` (`Homely/Database/Homely_Contract_DB.sql`)
   - `external_ca_db` (`Thirdparty_crs/SQL/01_External_CA_DB.sql`)

---

## 2. Luồng nghiệp vụ các Module (`Homely/Backend`)

### A. Auth, JWT, OTP & Security (`core/security.py`, `routers/auth.py`)
- **Mật khẩu**: PBKDF2-HMAC-SHA256 (`pbkdf2_sha256$120000$<salt>$<hex>`), hỗ trợ fallback legacy SHA-256.
- **JWT**: Access Token (HS256, mặc định 60 phút, có `jti` lưu vào `RevokedAccessTokens` khi logout) + Refresh Token (30 ngày, lưu hash SHA-256 trong `UserRefreshTokens`, rotate khi `/api/auth/refresh`).
- **Đăng ký & OTP**: `/api/auth/register` tạo user trạng thái `PENDING`, gọi CA Server (`THIRDPARTY_CA_URL/api/ca/send-otp`) hoặc gửi OTP để xác thực qua `/api/auth/verify-otp`, kích hoạt tài khoản `ACTIVE`. Hỗ trợ quên/đặt lại mật khẩu qua SMTP OTP.
- **RBAC**: `get_current_user` kiểm tra token revocation + user `ACTIVE`; `require_admin` kiểm tra `role == 'ADMIN'`.

### B. Profile (`routers/profile.py`)
- Quản lý hồ sơ 1-1 (`Users` + `UserProfiles`), dùng chung cho ADMIN và USER.
- Upload/tải ảnh giấy tờ (`cccd_front`, `cccd_back`, `driver_license`, `vehicle_plate`) lưu tại `uploads/profiles/{user_id}/` và phục vụ qua `/api/profile/images/{user_id}/{filename}`.
- Đổi mật khẩu kèm OTP email (`/api/profile/change-password/request-otp`, `/confirm`).

### C. Users, Rooms & Dashboard (`routers/users.py`, `routers/rooms.py`, `routers/dashboard.py`)
- **Admin Users**: CRUD cư dân, lọc theo phòng/trạng thái/tìm kiếm, khóa/mở khóa/xóa mềm (`is_deleted`), gán cư trú (`RoomRegistrations`), thống kê KPI.
- **Rooms**: Quản lý tòa nhà (`Buildings`), phòng (`Rooms`: `AVAILABLE`, `REGISTERED`, `MAINTENANCE`), theo dõi `current_occupants / max_occupants`, danh sách thành viên (`RegistrationMembers`), thông tin phòng của cư dân (`/api/rooms/me`).
- **Dashboard**: KPI tổng quan cho Admin (`/api/admin/dashboard`) và User (`/api/user/dashboard`).

### D. Services, Pricing & Meter Readings (`routers/services.py`)
- **Dịch vụ**: `Fixed` (Điện, Nước, Phí quản lý — tự động gán và lập hóa đơn hàng tháng khi có hợp đồng `HieuLuc` qua `ensure_fixed_services_and_monthly_invoices`) và `Option` (Gửi xe máy/ô tô, Internet, Gym — cư dân đăng ký/gia hạn, có thể yêu cầu biển số xe `Vehicles` và chữ ký).
- **Bảng giá theo thời điểm**: `ServicePrices` (`effective_from`), hỗ trợ lên lịch giá mới cho tháng sau.
- **Chỉ số điện/nước**: `MeterReadings` lưu chỉ số cũ/mới, cột tính toán `usage_amount = current_index - previous_index`.
- **Dọn dẹp tự động**: Background worker mỗi 45s gọi `cleanup_overdue_service_invoices` hủy đăng ký/gia hạn quá hạn `payment_deadline`.

### E. Billing, Invoices, VietQR & SePay (`routers/billing.py`)
- **Chu kỳ hóa đơn**: `BillingCycles` (theo tháng), `Invoices` (cột tính toán `remaining_amount`), `InvoiceItems` (cột tính toán `amount = quantity * unit_price`), `PricingConfigs`.
- **Thanh toán VietQR & SePay**: Tạo `PaymentAttempts` với `payment_code` (tiền tố `PAYMENT_CODE_PREFIX`), middleware tại `main.py` tự động rewrite `qr_url` sang endpoint nội bộ `/api/payments/qr-image` sinh ảnh PNG QR. Webhook SePay (`/api/payments/sepay-webhook` hoặc đối soát) ghi nhận vào `SepayTransactions`, cập nhật `Invoices` -> `PAID` và kích hoạt/gia hạn dịch vụ liên kết (`_on_invoice_paid`).

### F. Contracts & Ký số CA Port 5050 (`routers/contracts.py`, `Thirdparty_crs/BACKEND/ca_server.py`)
- **Vòng đời hợp đồng**: `Draft` -> `Pending_User_Sign` / `ChoUserKy` -> `HieuLuc` -> `HetHan` / `ChamDutTruocThoiHan`. Background worker mỗi 45s kiểm tra `expire_overdue_contracts` để hết hạn hợp đồng và giải phóng chỗ phòng.
- **Ký số 2 bên qua External CA (Port 5050)**:
  - Canonical JSON của hợp đồng được băm SHA-256 (`contract_hash_sha256`).
  - Admin và Resident xin OTP ký số (`/api/contracts/{id}/request-otp` -> CA `/api/ca/send-otp`), nhập OTP + PIN 6 số để CA giải mã Private Key AES-256 và ký RSA-2048 (`admin-sign`, `user-sign`).
  - Ghi log vào `ContractSignatureLogs`, `AuditLogs` và `ca_signature_logs` bên CA.
  - Hỗ trợ xác thực 1-click, xác thực offline envelope, tra cứu chữ ký, xuất JSON/PDF (`reportlab`), gia hạn, thanh lý, và yêu cầu chỉnh sửa hợp đồng (`ContractRequests`).

### G. Notifications & Feedbacks (`routers/notifications.py`)
- **Thông báo 2 chiều**: Admin tạo nháp/gửi thông báo theo đối tượng (`Toàn bộ`, `Theo khu`, `Theo phòng`) tới `NotificationRecipients`.
- **Phản ánh cư dân**: `ResidentFeedbacks` (kèm upload ảnh lưu ở `uploads/feedbacks`), Admin phản hồi & cập nhật trạng thái (`PENDING`, `IN_PROGRESS`, `RESOLVED`).

---

## 3. Trạng thái Migration & Cấu hình chạy trên Ubuntu

**Trạng thái**: ĐÃ HOÀN TẤT chuyển đổi toàn bộ SQL scripts và cả 2 backend (`Homely/Backend` + `Thirdparty_crs/BACKEND`) từ SQL Server (`pyodbc` / T-SQL) sang PostgreSQL (`psycopg2-binary`), giữ nguyên 100% API contract & JSON key casing.

### A. Khởi tạo PostgreSQL trên Ubuntu
```bash
sudo apt update && sudo apt install -y postgresql postgresql-contrib
sudo systemctl enable --now postgresql

# Đặt mật khẩu cho user postgres (hoặc tạo user riêng)
sudo -u postgres psql -c "ALTER USER postgres WITH PASSWORD 'your_postgres_password';"

# Tạo 2 database (chữ thường để khớp mặc định PostgreSQL & .env)
sudo -u postgres createdb homely_contract_db
sudo -u postgres createdb external_ca_db

# Nạp schema & dữ liệu mẫu
sudo -u postgres psql -d homely_contract_db -f Homely/Database/Homely_Contract_DB.sql
sudo -u postgres psql -d external_ca_db -f Thirdparty_crs/SQL/01_External_CA_DB.sql
```

### B. Biến môi trường cần khai báo (`.env`)

#### 1) `Homely/Backend/.env` (tham khảo `Homely/Backend/.env.example`)
- **Database PostgreSQL**: `DB_HOST`, `DB_PORT` (`5432`), `DB_NAME` (`homely_contract_db`), `DB_USER` (`postgres`), `DB_PASSWORD` (hoặc `DATABASE_URL`).
- **JWT**: `JWT_SECRET_KEY`, `JWT_ALGORITHM` (`HS256`), `ACCESS_TOKEN_EXPIRE_MINUTES` (`60`), `REFRESH_TOKEN_EXPIRE_DAYS` (`30`).
- **OTP & SMTP**: `OTP_EXPIRE_MINUTES` (`5`), `OTP_RESEND_COOLDOWN_SECONDS` (`60`), `SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASSWORD`, `SMTP_FROM`.
- **SePay / VietQR**: `SEPAY_BANK_CODE`, `SEPAY_BANK_NAME`, `SEPAY_ACCOUNT_NUMBER`, `SEPAY_ACCOUNT_NAME`, `SEPAY_WEBHOOK_TOKEN`, `SEPAY_API_TOKEN`, `PAYMENT_CODE_PREFIX` (`HML`).
- **CA & Upload**: `THIRDPARTY_CA_URL` (`http://127.0.0.1:5050`), `UPLOAD_DIR` (`uploads`).

#### 2) `Thirdparty_crs/BACKEND/.env` (tham khảo `Thirdparty_crs/BACKEND/.env.example`)
- **Database PostgreSQL**: `DB_HOST`, `DB_PORT` (`5432`), `DB_NAME` (`external_ca_db`), `DB_USER` (`postgres`), `DB_PASSWORD` (hoặc `DATABASE_URL`).
- **SMTP**: `SMTP_EMAIL`, `SMTP_APP_PASSWORD` (để trống nếu test OTP qua terminal).
- **Server**: `CA_HOST` (`0.0.0.0`), `CA_PORT` (`5050`).

### C. Chạy 2 dịch vụ Backend trên Ubuntu
```bash
# Terminal 1: Third-party CA Server (cổng 5050)
cd Thirdparty_crs/BACKEND
python3 -m venv venv && source venv/bin/activate
pip install -r requirements.txt
cp .env.example .env   # điền DB_PASSWORD
uvicorn ca_server:app --host 0.0.0.0 --port 5050

# Terminal 2: Homely Backend chính (cổng 5000)
cd Homely/Backend
python3 -m venv venv && source venv/bin/activate
pip install -r requirements.txt
cp .env.example .env   # điền DB_PASSWORD, JWT_SECRET_KEY, ...
uvicorn main:app --host 0.0.0.0 --port 5000
```
