-- ============================================================================
-- HOMELY DIGITAL CONTRACT SYSTEM - UNIFIED SQL SERVER DATABASE SCHEMA
-- Database: Homely_Contract_DB
-- Target: SQL Server (SSMS / T-SQL)
-- Clean Idempotent Reset: Always drops & recreates Homely_Contract_DB from master.
-- ============================================================================

USE [master];
GO
IF DB_ID(N'Homely_Contract_DB') IS NOT NULL
BEGIN
    ALTER DATABASE [Homely_Contract_DB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE [Homely_Contract_DB];
END
GO
CREATE DATABASE [Homely_Contract_DB] COLLATE Vietnamese_CI_AS;
GO
USE [Homely_Contract_DB];
GO
IF DB_NAME() <> N'Homely_Contract_DB'
    RAISERROR(N'Lỗi: Không thể chuyển vào database Homely_Contract_DB!', 16, 1);
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- ============================================================================
-- 1. USERS & PROFILE
-- ============================================================================
CREATE TABLE dbo.Users (
    user_id            BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    username           NVARCHAR(100) NULL,
    email              NVARCHAR(255) NULL,
    password_hash      NVARCHAR(255) NOT NULL,
    role               NVARCHAR(20)  NOT NULL CONSTRAINT DF_Users_role DEFAULT (N'USER')
        CHECK (role IN (N'ADMIN', N'USER')),
    full_name          NVARCHAR(150) NOT NULL,
    phone              NVARCHAR(30)  NULL,
    cccd               NVARCHAR(20)  NULL,
    cccd_encrypted     NVARCHAR(500) NULL,
    cccd_masked        NVARCHAR(30)  NULL,
    date_of_birth      DATE          NULL,
    gender             NVARCHAR(15)  NULL CHECK (gender IS NULL OR gender IN (N'MALE', N'FEMALE', N'OTHER')),
    address            NVARCHAR(300) NULL,
    avatar_url         NVARCHAR(500) NULL,
    cccd_front_url     NVARCHAR(500) NULL,
    cccd_back_url      NVARCHAR(500) NULL,
    certificate_serial NVARCHAR(128) NULL,
    certificate_pem    NVARCHAR(MAX) NULL,
    public_key_pem     NVARCHAR(MAX) NULL,
    email_verified     BIT           NOT NULL CONSTRAINT DF_Users_email_verified DEFAULT (0),
    is_active          BIT           NOT NULL CONSTRAINT DF_Users_active DEFAULT (1),
    is_deleted         BIT           NOT NULL CONSTRAINT DF_Users_deleted DEFAULT (0),
    status             NVARCHAR(20)  NOT NULL CONSTRAINT DF_Users_status DEFAULT (N'ACTIVE')
        CHECK (status IN (N'PENDING', N'ACTIVE', N'LOCKED', N'DELETED')),
    last_login_at      DATETIMEOFFSET NULL,
    deleted_at         DATETIMEOFFSET NULL,
    created_at         DATETIMEOFFSET NOT NULL CONSTRAINT DF_Users_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at         DATETIMEOFFSET NOT NULL CONSTRAINT DF_Users_updated DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE UNIQUE NONCLUSTERED INDEX UX_Users_username ON dbo.Users(username) WHERE username IS NOT NULL AND deleted_at IS NULL;
CREATE UNIQUE NONCLUSTERED INDEX UX_Users_email ON dbo.Users(email) WHERE email IS NOT NULL AND deleted_at IS NULL;
CREATE UNIQUE NONCLUSTERED INDEX UX_Users_phone ON dbo.Users(phone) WHERE phone IS NOT NULL AND deleted_at IS NULL;
GO

-- ----------------------------------------------------------------------------
-- 1b. USER PROFILES (Hồ sơ cá nhân mở rộng, liên kết 1-1 với dbo.Users)
--     Dùng chung cho cả ADMIN và USER (router Backend/routers/profile.py).
--     Đường dẫn ảnh giấy tờ dạng: /api/profile/images/{user_id}/{filename}
-- ----------------------------------------------------------------------------
CREATE TABLE dbo.UserProfiles (
    user_id              BIGINT        NOT NULL PRIMARY KEY
        REFERENCES dbo.Users(user_id) ON DELETE CASCADE,
    -- Thông tin định danh & liên hệ
    full_name            NVARCHAR(150) NULL,
    date_of_birth        DATE          NULL,
    gender               NVARCHAR(20)  NULL CHECK (gender IS NULL OR gender IN (N'Nam', N'Nữ', N'Khác')),
    ethnicity            NVARCHAR(50)  NULL,
    religion             NVARCHAR(50)  NULL,
    nationality          NVARCHAR(80)  NULL,
    marital_status       NVARCHAR(40)  NULL,
    email                NVARCHAR(150) NULL,
    phone                NVARCHAR(20)  NULL,
    place_of_birth       NVARCHAR(150) NULL,
    -- Hộ khẩu thường trú (4 cấp) & tạm trú
    perm_country         NVARCHAR(80)  NULL,
    perm_province        NVARCHAR(100) NULL,
    perm_ward            NVARCHAR(100) NULL,
    perm_street          NVARCHAR(200) NULL,
    temp_address         NVARCHAR(300) NULL,
    -- Giấy tờ & phương tiện
    cccd                 NVARCHAR(20)  NULL,
    cccd_front_image     NVARCHAR(300) NULL,
    cccd_back_image      NVARCHAR(300) NULL,
    driver_license_no    NVARCHAR(30)  NULL,
    driver_license_image NVARCHAR(300) NULL,
    license_plate        NVARCHAR(30)  NULL,
    vehicle_plate_image  NVARCHAR(300) NULL,
    -- Tài khoản ngân hàng
    bank_account_no      NVARCHAR(50)  NULL,
    bank_name            NVARCHAR(100) NULL,
    bank_branch          NVARCHAR(150) NULL,
    created_at           DATETIMEOFFSET NOT NULL CONSTRAINT DF_UserProfiles_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at           DATETIMEOFFSET NOT NULL CONSTRAINT DF_UserProfiles_updated DEFAULT (SYSDATETIMEOFFSET())
);
GO

-- ============================================================================
-- 2. JWT AUTHENTICATION, REVOCATION, OTP & SECURITY LOGS
-- ============================================================================
CREATE TABLE dbo.UserRefreshTokens (
    token_id           BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id            BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    jti                NVARCHAR(64)   NOT NULL UNIQUE,
    refresh_token_hash NVARCHAR(255)  NOT NULL,
    device_info        NVARCHAR(255)  NULL,
    ip_address         NVARCHAR(45)   NULL,
    expires_at         DATETIMEOFFSET NOT NULL,
    revoked_at         DATETIMEOFFSET NULL,
    created_at         DATETIMEOFFSET NOT NULL CONSTRAINT DF_URT_created DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_URT_user_active ON dbo.UserRefreshTokens(user_id, expires_at) WHERE revoked_at IS NULL;
GO

CREATE TABLE dbo.RevokedAccessTokens (
    jti        NVARCHAR(64)   NOT NULL PRIMARY KEY,
    user_id    BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    expires_at DATETIMEOFFSET NOT NULL,
    revoked_at DATETIMEOFFSET NOT NULL CONSTRAINT DF_RAT_revoked DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_RAT_expires ON dbo.RevokedAccessTokens(expires_at);
GO

CREATE TABLE dbo.OtpVerifications (
    otp_id        BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id       BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    purpose       NVARCHAR(30)   NOT NULL CHECK (purpose IN (N'REGISTER', N'LOGIN', N'RESET_PASSWORD', N'CHANGE_PASSWORD', N'SIGN_CONTRACT')),
    channel       NVARCHAR(10)   NOT NULL CONSTRAINT DF_Otp_channel DEFAULT (N'EMAIL') CHECK (channel IN (N'EMAIL', N'SMS')),
    destination   NVARCHAR(255)  NOT NULL,
    code_hash     NVARCHAR(255)  NOT NULL,
    expires_at    DATETIMEOFFSET NOT NULL,
    attempt_count SMALLINT       NOT NULL CONSTRAINT DF_Otp_attempt DEFAULT (0),
    consumed_at   DATETIMEOFFSET NULL,
    created_at    DATETIMEOFFSET NOT NULL CONSTRAINT DF_Otp_created DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_Otp_open ON dbo.OtpVerifications(user_id, purpose) WHERE consumed_at IS NULL;
GO

CREATE TABLE dbo.SecurityLogs (
    log_id     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id    BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    event_type NVARCHAR(40)   NOT NULL,
    ip_address NVARCHAR(45)   NULL,
    user_agent NVARCHAR(500)  NULL,
    created_at DATETIMEOFFSET NOT NULL CONSTRAINT DF_SecLog_created DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_SecLog_user ON dbo.SecurityLogs(user_id, created_at DESC);
GO

-- ============================================================================
-- 3. BUILDINGS, ROOMS & REGISTRATIONS
-- ============================================================================
CREATE TABLE dbo.Buildings (
    building_id   BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    building_code NVARCHAR(20)  NOT NULL UNIQUE,
    name          NVARCHAR(100) NOT NULL,
    total_floors  SMALLINT      NOT NULL CONSTRAINT DF_Bld_floors DEFAULT (10) CHECK (total_floors > 0),
    created_at    DATETIMEOFFSET NOT NULL CONSTRAINT DF_Bld_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at    DATETIMEOFFSET NOT NULL CONSTRAINT DF_Bld_updated DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.Rooms (
    room_id        BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    room_code      NVARCHAR(30)   NOT NULL,
    room_name      NVARCHAR(100)  NULL,
    building_id    BIGINT         NULL REFERENCES dbo.Buildings(building_id),
    building_block NVARCHAR(50)   NOT NULL CONSTRAINT DF_Rooms_block DEFAULT (N'A'),
    floor_no       INT            NOT NULL CONSTRAINT DF_Rooms_floor DEFAULT (1) CHECK (floor_no > 0),
    area_m2        DECIMAL(10,2)  NOT NULL CONSTRAINT DF_Rooms_area DEFAULT (45.00) CHECK (area_m2 > 0),
    rent_price     DECIMAL(14,2)  NOT NULL CONSTRAINT DF_Rooms_rent DEFAULT (0) CHECK (rent_price >= 0),
    deposit_amount DECIMAL(14,2)  NOT NULL CONSTRAINT DF_Rooms_deposit DEFAULT (0) CHECK (deposit_amount >= 0),
    max_occupants  SMALLINT       NOT NULL CONSTRAINT DF_Rooms_maxocc DEFAULT (2) CHECK (max_occupants BETWEEN 1 AND 20),
    current_occupants INT         NOT NULL CONSTRAINT DF_Rooms_curocc DEFAULT (0) CHECK (current_occupants >= 0),
    amenities      NVARCHAR(500)  NULL,
    description    NVARCHAR(MAX)  NULL,
    status         NVARCHAR(30)   NOT NULL CONSTRAINT DF_Rooms_status DEFAULT (N'AVAILABLE')
        CHECK (status IN (N'AVAILABLE', N'REGISTERED', N'MAINTENANCE')),
    deleted_at     DATETIMEOFFSET NULL,
    created_at     DATETIMEOFFSET NOT NULL CONSTRAINT DF_Rooms_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at     DATETIMEOFFSET NOT NULL CONSTRAINT DF_Rooms_updated DEFAULT (SYSDATETIMEOFFSET())
);
CREATE UNIQUE NONCLUSTERED INDEX UX_Rooms_code_live ON dbo.Rooms(room_code) WHERE deleted_at IS NULL;
GO

CREATE TABLE dbo.RoomRegistrations (
    registration_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    room_id         BIGINT         NOT NULL REFERENCES dbo.Rooms(room_id),
    user_id         BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    full_name       NVARCHAR(150)  NOT NULL,
    phone           NVARCHAR(30)   NULL,
    cccd_masked     NVARCHAR(30)   NULL,
    move_in_date    DATE           NOT NULL CONSTRAINT DF_Reg_movein DEFAULT (CAST(GETDATE() AS DATE)),
    move_out_date   DATE           NULL,
    lease_months    SMALLINT       NOT NULL CONSTRAINT DF_Reg_lease DEFAULT (12),
    status          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Reg_status DEFAULT (N'ACTIVE')
        CHECK (status IN (N'PENDING', N'ACTIVE', N'CANCELLED', N'ENDED')),
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Reg_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Reg_updated DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_Reg_user ON dbo.RoomRegistrations(user_id, status);
CREATE UNIQUE NONCLUSTERED INDEX UX_Reg_live_room ON dbo.RoomRegistrations(room_id, user_id) WHERE status IN (N'PENDING', N'ACTIVE');
GO

CREATE TABLE dbo.RegistrationMembers (
    member_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    registration_id BIGINT         NOT NULL REFERENCES dbo.RoomRegistrations(registration_id),
    full_name       NVARCHAR(150)  NOT NULL,
    cccd_masked     NVARCHAR(30)   NULL,
    date_of_birth   DATE           NULL,
    relationship    NVARCHAR(50)   NULL,
    moved_out_at    DATETIMEOFFSET NULL,
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Member_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.Vehicles (
    vehicle_id    BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id       BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    license_plate NVARCHAR(20)   NOT NULL UNIQUE,
    vehicle_type  NVARCHAR(20)   NOT NULL CONSTRAINT DF_Veh_type DEFAULT (N'MOTORBIKE')
        CHECK (vehicle_type IN (N'MOTORBIKE', N'CAR', N'BICYCLE')),
    status        NVARCHAR(20)   NOT NULL CONSTRAINT DF_Veh_status DEFAULT (N'ACTIVE')
        CHECK (status IN (N'ACTIVE', N'INACTIVE')),
    created_at    DATETIMEOFFSET NOT NULL CONSTRAINT DF_Veh_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

-- ============================================================================
-- 4. DIGITAL SIGNATURES & CONTRACTS (CA Port 5050 Integration)
-- ============================================================================
CREATE TABLE dbo.DigitalSignatures (
    signature_id     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id          BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    purpose          NVARCHAR(30)   NOT NULL CHECK (purpose IN (N'ROOM_REGISTRATION', N'SERVICE_SUBSCRIPTION', N'CONTRACT')),
    signature_base64 NVARCHAR(MAX)  NULL,
    signature_url    NVARCHAR(500)  NULL,
    mime_type        NVARCHAR(30)   NOT NULL CONSTRAINT DF_DSig_mime DEFAULT (N'image/png'),
    signature_hash   NVARCHAR(64)   NOT NULL,
    stroke_data      NVARCHAR(MAX)  NULL,
    ip_address       NVARCHAR(45)   NULL,
    signed_at        DATETIMEOFFSET NOT NULL CONSTRAINT DF_DSig_signed DEFAULT (SYSDATETIMEOFFSET()),
    created_at       DATETIMEOFFSET NOT NULL CONSTRAINT DF_DSig_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.Contracts (
    contract_id               BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    contract_code             NVARCHAR(50)   NOT NULL UNIQUE,
    title                     NVARCHAR(255)  NOT NULL,
    contract_type             NVARCHAR(20)   NOT NULL CONSTRAINT DF_Con_type DEFAULT (N'LEASE'),
    room_id                   BIGINT         NOT NULL REFERENCES dbo.Rooms(room_id),
    registration_id           BIGINT         NULL REFERENCES dbo.RoomRegistrations(registration_id),
    admin_id                  BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    resident_id               BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    start_date                DATE           NOT NULL,
    end_date                  DATE           NOT NULL,
    lease_months              INT            NOT NULL CONSTRAINT DF_Con_months DEFAULT (6) CHECK (lease_months BETWEEN 6 AND 24),
    monthly_price             DECIMAL(14,2)  NOT NULL,
    deposit_amount            DECIMAL(14,2)  NOT NULL,
    payment_cycle_months      INT            NOT NULL CONSTRAINT DF_Con_cycle DEFAULT (1),
    terms_content             NVARCHAR(MAX)  NOT NULL,
    status                    NVARCHAR(30)   NOT NULL CONSTRAINT DF_Con_status DEFAULT (N'Draft')
        CHECK (status IN (N'Draft', N'Pending_User_Sign', N'ChoUserKy', N'HieuLuc', N'HetHan', N'ChamDutTruocThoiHan')),
    contract_hash_sha256      NVARCHAR(64)   NULL,
    admin_signature_base64    NVARCHAR(MAX)  NULL,
    admin_certificate_pem     NVARCHAR(MAX)  NULL,
    admin_cert_serial         NVARCHAR(128)  NULL,
    admin_signer_name         NVARCHAR(150)  NULL,
    admin_signed_at           DATETIMEOFFSET NULL,
    resident_signature_base64 NVARCHAR(MAX)  NULL,
    resident_certificate_pem  NVARCHAR(MAX)  NULL,
    resident_cert_serial      NVARCHAR(128)  NULL,
    resident_signer_name      NVARCHAR(150)  NULL,
    resident_signed_at        DATETIMEOFFSET NULL,
    ca_issuer                 NVARCHAR(200)  NULL,
    is_verified               BIT            NOT NULL CONSTRAINT DF_Con_verified DEFAULT (0),
    verified_at               DATETIMEOFFSET NULL,
    file_path                 NVARCHAR(500)  NULL,
    pdf_url                   NVARCHAR(500)  NULL,
    liquidation_reason        NVARCHAR(500)  NULL,
    liquidated_at             DATETIMEOFFSET NULL,
    created_at                DATETIMEOFFSET NOT NULL CONSTRAINT DF_Con_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at                DATETIMEOFFSET NOT NULL CONSTRAINT DF_Con_updated DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_Contracts_status ON dbo.Contracts(status, resident_id);
GO

CREATE TABLE dbo.ContractSignatureLogs (
    log_id         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    contract_id    BIGINT         NOT NULL REFERENCES dbo.Contracts(contract_id) ON DELETE CASCADE,
    user_id        BIGINT         NULL REFERENCES dbo.Users(user_id),
    signer_role    NVARCHAR(20)   NOT NULL CHECK (signer_role IN (N'ADMIN', N'USER', N'SYSTEM')),
    signer_name    NVARCHAR(150)  NULL,
    signer_email   NVARCHAR(255)  NULL,
    cert_serial    NVARCHAR(128)  NULL,
    ca_issuer      NVARCHAR(200)  NULL,
    action         NVARCHAR(50)   NOT NULL,
    contract_hash  NVARCHAR(64)   NULL,
    is_valid       BIT            NULL,
    details        NVARCHAR(MAX)  NULL,
    signed_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_CSigLog_signed DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_CSigLog_contract ON dbo.ContractSignatureLogs(contract_id, signed_at DESC);
GO

CREATE TABLE dbo.ContractRequests (
    request_id          BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    contract_id         BIGINT         NULL REFERENCES dbo.Contracts(contract_id) ON DELETE CASCADE,
    requester_id        BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    room_id             BIGINT         NULL REFERENCES dbo.Rooms(room_id),
    request_type        NVARCHAR(50)   NOT NULL,
    expected_start_date DATE           NULL,
    lease_months        INT            NULL,
    request_notes       NVARCHAR(MAX)  NOT NULL,
    admin_response      NVARCHAR(MAX)  NULL,
    status              NVARCHAR(30)   NOT NULL CONSTRAINT DF_CReq_status DEFAULT (N'DaTiepNhan')
        CHECK (status IN (N'DaTiepNhan', N'DangThaoLuan', N'DaChapNhan', N'BiTuChoi', N'DaHuy', N'Pending', N'Approved', N'Rejected', N'Processed')),
    handled_by          BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at          DATETIMEOFFSET NOT NULL CONSTRAINT DF_CReq_created DEFAULT (SYSDATETIMEOFFSET()),
    resolved_at         DATETIMEOFFSET NULL
);
GO

-- ============================================================================
-- 5. SERVICES, PRICING, SUBSCRIPTIONS & METER READINGS
-- ============================================================================
CREATE TABLE dbo.Services (
    service_id            BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    service_code          NVARCHAR(30)   NOT NULL UNIQUE,
    service_name          NVARCHAR(100)  NOT NULL,
    category              NVARCHAR(20)   NOT NULL CHECK (category IN (N'UTILITY', N'PARKING', N'AMENITY', N'OTHER')),
    service_type          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Svc_type DEFAULT (N'Option') CHECK (service_type IN (N'Fixed', N'Option')),
    billing_unit          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Svc_bunit DEFAULT (N'Tháng') CHECK (billing_unit IN (N'Ngày', N'Tháng', N'Năm')),
    requires_vehicle_plate BIT           NOT NULL CONSTRAINT DF_Svc_veh DEFAULT (0),
    unit                  NVARCHAR(30)   NOT NULL,
    description           NVARCHAR(MAX)  NULL,
    is_metered            BIT            NOT NULL CONSTRAINT DF_Svc_metered DEFAULT (0),
    requires_subscription BIT            NOT NULL CONSTRAINT DF_Svc_reqsub DEFAULT (1),
    cho_phep_chon_so_luong BIT           NOT NULL CONSTRAINT DF_Svc_allowqty DEFAULT (0),
    max_slots             INT            NULL,
    status                NVARCHAR(20)   NOT NULL CONSTRAINT DF_Svc_status DEFAULT (N'ACTIVE') CHECK (status IN (N'ACTIVE', N'INACTIVE')),
    deleted_at            DATETIMEOFFSET NULL,
    created_at            DATETIMEOFFSET NOT NULL CONSTRAINT DF_Svc_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at            DATETIMEOFFSET NOT NULL CONSTRAINT DF_Svc_updated DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.ServicePrices (
    price_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    service_id     BIGINT         NOT NULL REFERENCES dbo.Services(service_id),
    unit_price     DECIMAL(14,2)  NOT NULL CHECK (unit_price >= 0),
    effective_from DATE           NOT NULL,
    created_by     BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at     DATETIMEOFFSET NOT NULL CONSTRAINT DF_SP_created DEFAULT (SYSDATETIMEOFFSET()),
    CONSTRAINT UX_ServicePrices_eff UNIQUE (service_id, effective_from)
);
GO

CREATE TABLE dbo.ServiceSubscriptions (
    subscription_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    service_id      BIGINT         NOT NULL REFERENCES dbo.Services(service_id),
    registration_id BIGINT         NOT NULL REFERENCES dbo.RoomRegistrations(registration_id),
    user_id         BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    vehicle_id      BIGINT         NULL REFERENCES dbo.Vehicles(vehicle_id),
    quantity        SMALLINT       NOT NULL CONSTRAINT DF_Sub_qty DEFAULT (1) CHECK (quantity > 0),
    status          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Sub_status DEFAULT (N'PENDING')
        CHECK (status IN (N'PENDING', N'PENDING_PAYMENT', N'ACTIVE', N'CANCELLED', N'EXPIRED', N'REJECTED')),
    requested_at    DATETIMEOFFSET NOT NULL CONSTRAINT DF_Sub_req DEFAULT (SYSDATETIMEOFFSET()),
    start_date      DATE           NOT NULL,
    end_date        DATE           NULL,
    start_at        DATETIME2(0)   NULL,
    end_at          DATETIME2(0)   NULL,
    duration_value  INT            NOT NULL CONSTRAINT DF_Sub_dur DEFAULT (1),
    pending_invoice_id BIGINT      NULL,
    pending_renew_end_at DATETIME2(0) NULL,
    renew_count     INT            NOT NULL CONSTRAINT DF_Sub_renew DEFAULT (0),
    reject_reason   NVARCHAR(500)  NULL,
    signature_id    BIGINT         NULL REFERENCES dbo.DigitalSignatures(signature_id),
    approved_by     BIGINT         NULL REFERENCES dbo.Users(user_id),
    approved_at     DATETIMEOFFSET NULL,
    cancelled_at    DATETIMEOFFSET NULL,
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Sub_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Sub_updated DEFAULT (SYSDATETIMEOFFSET())
);
CREATE NONCLUSTERED INDEX IX_Sub_user ON dbo.ServiceSubscriptions(user_id, status);
GO

CREATE TABLE dbo.ServiceSubscriptionLogs (
    log_id          BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    subscription_id BIGINT         NOT NULL REFERENCES dbo.ServiceSubscriptions(subscription_id),
    action          NVARCHAR(20)   NOT NULL,
    old_end_date    DATE           NULL,
    new_end_date    DATE           NULL,
    actor_id        BIGINT         NULL REFERENCES dbo.Users(user_id),
    note            NVARCHAR(500)  NULL,
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_SubLog_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

-- ============================================================================
-- 6. BILLING CYCLES, INVOICES, INVOICE ITEMS, PAYMENT ATTEMPTS & SEPAY
-- ============================================================================
CREATE TABLE dbo.BillingCycles (
    billing_cycle_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    billing_month    DATE           NOT NULL UNIQUE,
    due_date         DATE           NOT NULL,
    status           NVARCHAR(20)   NOT NULL CONSTRAINT DF_Cycle_status DEFAULT (N'OPEN')
        CHECK (status IN (N'OPEN', N'GENERATING', N'GENERATED', N'CLOSED')),
    generated_at     DATETIMEOFFSET NULL,
    generated_by     BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at       DATETIMEOFFSET NOT NULL CONSTRAINT DF_Cycle_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.MeterReadings (
    reading_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    room_id          BIGINT         NOT NULL REFERENCES dbo.Rooms(room_id),
    service_id       BIGINT         NOT NULL REFERENCES dbo.Services(service_id),
    billing_cycle_id BIGINT         NOT NULL REFERENCES dbo.BillingCycles(billing_cycle_id),
    previous_index   DECIMAL(12,2)  NOT NULL CONSTRAINT DF_MR_prev DEFAULT (0),
    current_index    DECIMAL(12,2)  NOT NULL,
    usage_amount     AS (CAST(current_index - previous_index AS DECIMAL(12,2))) PERSISTED,
    total_amount     DECIMAL(14,2)  NULL,
    note             NVARCHAR(300)  NULL,
    recorded_by      BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at       DATETIMEOFFSET NOT NULL CONSTRAINT DF_MR_created DEFAULT (SYSDATETIMEOFFSET()),
    CONSTRAINT UX_MR_room_svc_cycle UNIQUE (room_id, service_id, billing_cycle_id)
);
GO

CREATE TABLE dbo.Invoices (
    invoice_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    invoice_code     NVARCHAR(40)   NOT NULL UNIQUE,
    room_id          BIGINT         NOT NULL REFERENCES dbo.Rooms(room_id),
    registration_id  BIGINT         NOT NULL REFERENCES dbo.RoomRegistrations(registration_id),
    user_id          BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    billing_cycle_id BIGINT         NOT NULL REFERENCES dbo.BillingCycles(billing_cycle_id),
    invoice_type     NVARCHAR(20)   NOT NULL CONSTRAINT DF_Inv_type DEFAULT (N'MONTHLY'),
    status           NVARCHAR(20)   NOT NULL CONSTRAINT DF_Inv_status DEFAULT (N'UNPAID')
        CHECK (status IN (N'UNPAID', N'PARTIAL', N'PAID', N'OVERDUE', N'CANCELLED')),
    total_amount     DECIMAL(14,2)  NOT NULL CONSTRAINT DF_Inv_total DEFAULT (0),
    paid_amount      DECIMAL(14,2)  NOT NULL CONSTRAINT DF_Inv_paid DEFAULT (0),
    remaining_amount AS (CASE WHEN status = N'CANCELLED' THEN CAST(0 AS DECIMAL(14,2)) WHEN total_amount > paid_amount THEN total_amount - paid_amount ELSE CAST(0 AS DECIMAL(14,2)) END) PERSISTED,
    is_demo          BIT            NOT NULL CONSTRAINT DF_Inv_demo DEFAULT (0),
    due_date         DATE           NOT NULL,
    payment_deadline DATETIME2(0)   NULL,
    service_subscription_id BIGINT  NULL,
    service_action   NVARCHAR(20)   NULL,
    note             NVARCHAR(500)  NULL,
    created_by       BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at       DATETIMEOFFSET NOT NULL CONSTRAINT DF_Inv_created DEFAULT (SYSDATETIMEOFFSET()),
    paid_payment_id  BIGINT         NULL,
    paid_at          DATETIMEOFFSET NULL
);
CREATE NONCLUSTERED INDEX IX_Invoices_user ON dbo.Invoices(user_id, status);
GO

CREATE TABLE dbo.PricingConfigs (
    pricing_id     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    fee_code       NVARCHAR(40)   NOT NULL UNIQUE,
    fee_name       NVARCHAR(120)  NOT NULL,
    unit           NVARCHAR(30)   NOT NULL,
    unit_price     DECIMAL(14,2)  NOT NULL CHECK (unit_price >= 0),
    effective_from DATE           NOT NULL CONSTRAINT DF_PC_eff DEFAULT (CAST(GETDATE() AS DATE)),
    updated_at     DATETIMEOFFSET NOT NULL CONSTRAINT DF_PC_upd DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.InvoiceItems (
    item_id         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    invoice_id      BIGINT         NOT NULL REFERENCES dbo.Invoices(invoice_id),
    subscription_id BIGINT         NULL REFERENCES dbo.ServiceSubscriptions(subscription_id),
    fee_type        NVARCHAR(30)   NOT NULL,
    description     NVARCHAR(255)  NOT NULL,
    quantity        DECIMAL(12,2)  NOT NULL CONSTRAINT DF_II_qty DEFAULT (1),
    quantity_label  NVARCHAR(50)   NULL,
    unit_price      DECIMAL(14,2)  NOT NULL CONSTRAINT DF_II_price DEFAULT (0),
    amount          AS (CAST(quantity * unit_price AS DECIMAL(14,2))) PERSISTED,
    unit            NVARCHAR(30)   NULL
);
GO

CREATE TABLE dbo.PaymentAttempts (
    payment_id       BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    transaction_code NVARCHAR(50)   NOT NULL UNIQUE,
    payment_code     NVARCHAR(50)   NOT NULL,
    user_id          BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    invoice_id       BIGINT         NOT NULL REFERENCES dbo.Invoices(invoice_id),
    method           NVARCHAR(30)   NOT NULL CONSTRAINT DF_PA_method DEFAULT (N'VIETQR')
        CHECK (method IN (N'CASH', N'BANK_TRANSFER', N'E_WALLET', N'VIETQR', N'OTHER')),
    total_amount     DECIMAL(14,2)  NOT NULL,
    qr_url           NVARCHAR(1000) NULL,
    status           NVARCHAR(20)   NOT NULL CONSTRAINT DF_PA_status DEFAULT (N'PENDING')
        CHECK (status IN (N'PENDING', N'SUCCESS', N'PAID', N'FAILED', N'CANCELLED')),
    created_at       DATETIMEOFFSET NOT NULL CONSTRAINT DF_PA_created DEFAULT (SYSDATETIMEOFFSET()),
    paid_at          DATETIMEOFFSET NULL
);
CREATE NONCLUSTERED INDEX IX_PA_code_status ON dbo.PaymentAttempts(payment_code, status);
GO

CREATE TABLE dbo.SepayTransactions (
    sepay_record_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    payment_id      BIGINT         NULL REFERENCES dbo.PaymentAttempts(payment_id),
    payment_code    NVARCHAR(50)   NULL,
    sepay_tx_id     NVARCHAR(64)   NULL,
    gateway_txn_id  NVARCHAR(100)  NULL,
    transfer_amount DECIMAL(14,2)  NOT NULL CONSTRAINT DF_Sepay_amt DEFAULT (0),
    content         NVARCHAR(500)  NULL,
    status          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Sepay_status DEFAULT (N'RECEIVED'),
    raw_payload     NVARCHAR(MAX)  NULL,
    received_at     DATETIMEOFFSET NOT NULL CONSTRAINT DF_Sepay_received DEFAULT (SYSDATETIMEOFFSET())
);
CREATE UNIQUE NONCLUSTERED INDEX UX_Sepay_tx_id ON dbo.SepayTransactions(sepay_tx_id) WHERE sepay_tx_id IS NOT NULL;
GO

-- ============================================================================
-- 7. NOTIFICATIONS, RECIPIENTS, FEEDBACKS & AUDIT LOGS
-- ============================================================================
CREATE TABLE dbo.Notifications (
    notification_id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    title           NVARCHAR(200)  NOT NULL,
    content         NVARCHAR(MAX)  NOT NULL,
    category        NVARCHAR(50)   NOT NULL,
    event_date      DATE           NOT NULL CONSTRAINT DF_Notif_date DEFAULT (CAST(GETDATE() AS DATE)),
    target_type     NVARCHAR(30)   NOT NULL CONSTRAINT DF_Notif_ttype DEFAULT (N''),
    target_list     NVARCHAR(MAX)  NOT NULL CONSTRAINT DF_Notif_tlist DEFAULT (N'[]'),
    status          NVARCHAR(20)   NOT NULL CONSTRAINT DF_Notif_status DEFAULT (N'DRAFT')
        CHECK (status IN (N'DRAFT', N'SENT')),
    sent_at         DATETIMEOFFSET NULL,
    sender_id       BIGINT         NULL REFERENCES dbo.Users(user_id),
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_Notif_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

CREATE TABLE dbo.NotificationRecipients (
    notification_id BIGINT         NOT NULL REFERENCES dbo.Notifications(notification_id) ON DELETE CASCADE,
    user_id         BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    is_read         BIT            NOT NULL CONSTRAINT DF_NR_read DEFAULT (0),
    read_at         DATETIMEOFFSET NULL,
    CONSTRAINT PK_NotificationRecipients PRIMARY KEY (notification_id, user_id)
);
GO

CREATE TABLE dbo.ResidentFeedbacks (
    feedback_id     BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id         BIGINT         NOT NULL REFERENCES dbo.Users(user_id),
    room_id         BIGINT         NULL REFERENCES dbo.Rooms(room_id),
    notification_id BIGINT         NULL REFERENCES dbo.Notifications(notification_id) ON DELETE SET NULL,
    title           NVARCHAR(200)  NOT NULL,
    description     NVARCHAR(MAX)  NOT NULL,
    room_code       NVARCHAR(30)   NOT NULL,
    image_url       NVARCHAR(500)  NULL,
    status          NVARCHAR(30)   NOT NULL CONSTRAINT DF_RF_status DEFAULT (N'PENDING')
        CHECK (status IN (N'PENDING', N'IN_PROGRESS', N'RESOLVED')),
    admin_reply     NVARCHAR(MAX)  NULL,
    created_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_RF_created DEFAULT (SYSDATETIMEOFFSET()),
    updated_at      DATETIMEOFFSET NOT NULL CONSTRAINT DF_RF_updated DEFAULT (SYSDATETIMEOFFSET()),
    resolved_at     DATETIMEOFFSET NULL
);
GO

CREATE TABLE dbo.AuditLogs (
    log_id      BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    user_id     BIGINT         NULL REFERENCES dbo.Users(user_id),
    action      NVARCHAR(100)  NOT NULL,
    entity_type NVARCHAR(50)   NULL,
    entity_id   BIGINT         NULL,
    details     NVARCHAR(MAX)  NULL,
    created_at  DATETIMEOFFSET NOT NULL CONSTRAINT DF_Audit_created DEFAULT (SYSDATETIMEOFFSET())
);
GO

-- ============================================================================
-- 8. RESET External_CA_DB & SEED DATA (PHASE 1 + PHASE 2 UNIFIED)
--    Admin: admin / admin | User: user / user (PBKDF2-SHA256, CA PIN: 123456)
-- ============================================================================
SET NOCOUNT ON;
GO

IF DB_ID(N'External_CA_DB') IS NOT NULL
BEGIN
    DELETE FROM [External_CA_DB].dbo.ca_audit_logs;
    DELETE FROM [External_CA_DB].dbo.ca_signature_logs;
    DELETE FROM [External_CA_DB].dbo.ca_otps;
    DELETE FROM [External_CA_DB].dbo.ca_certificates;
    DELETE FROM [External_CA_DB].dbo.ca_identities;
    DBCC CHECKIDENT ('[External_CA_DB].dbo.ca_audit_logs', RESEED, 0);
    DBCC CHECKIDENT ('[External_CA_DB].dbo.ca_signature_logs', RESEED, 0);
    DBCC CHECKIDENT ('[External_CA_DB].dbo.ca_otps', RESEED, 0);
    DBCC CHECKIDENT ('[External_CA_DB].dbo.ca_certificates', RESEED, 0);
END
GO

INSERT INTO [External_CA_DB].dbo.ca_identities (cccd, full_name, email, phone, role, pin_hash, status) VALUES ('001099000001', N'Quản Trị Viên Homely', N'bote0366@gmail.com', '0901112233', 'Admin', '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92', 'ACTIVE');
INSERT INTO [External_CA_DB].dbo.ca_identities (cccd, full_name, email, phone, role, pin_hash, status) VALUES ('079099000002', N'Nguyễn Văn An', N'user@homely.vn', '0909123456', 'Resident', '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92', 'ACTIVE');
INSERT INTO [External_CA_DB].dbo.ca_certificates (cccd, serial_number, subject_dn, issuer_dn, public_key_pem, encrypted_private_key_pem, certificate_pem, not_before, not_after, status) VALUES ('001099000001', '0x4f6f2f1c5c803e533f0b4ffe722884116478a8a6', N'CN=Quản Trị Viên Homely,2.5.4.5=001099000001,OU=Admin,O=Homely Real Estate PKI Authority,C=VN', N'CN=Homely Root CA,OU=Security CA Services,O=Homely Real Estate PKI Authority,C=VN', '-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAuLSpv+5mABrbHbDG/gIk
//86eT+vRICdGjFgYccQ9t1pDBS1juGEIc3Ipq5Yh+AONKLUjAkNT4vJWjMRojOT
ZNK4HgRbMQM80WNBJFjSsAujKtCT1Oqef6Q6kWq1o8z540v0167PqHfuogdUffk3
40UtsyThkGI5PNYIBjlNBY77zH0v5QECetwvO0l7mw7VBkSH40g5f19wgI1hn7uI
v4K/9r5LLomWa2pAdJ/89MmS3aanueqEtuhN8ngslEqbDGN8UrboYHOMKcimcZzm
wAQNFVJXKAMdOK6A/pDDtI3nO0Rg0P738CC65JqdPT+gCzAmF0AsmTPFNhZFJZyv
jQIDAQAB
-----END PUBLIC KEY-----
', '-----BEGIN ENCRYPTED PRIVATE KEY-----
MIIFNTBfBgkqhkiG9w0BBQ0wUjAxBgkqhkiG9w0BBQwwJAQQI+5OGmh1AvhgTcsL
g2dRYQICCAAwDAYIKoZIhvcNAgkFADAdBglghkgBZQMEASoEEH6IDQvlhRODoNVB
1KA5rHEEggTQG+rp6FH9rbH8PecRWb+R+LyoDM+ELHzUEEnb4UjOEHpsXOItjKIU
KHqet3DVz8QKdFiBnO6+Vp4yv4mlB1JlQjwApAJ9Y8BiQudkGx5+JV2xgOe0jhfK
y1GWYRpMwuUcQzTNl7IcghpoQNPSvEYOoFsN4+o7RTq0DDihkFbBpSW3Z+m/IRxx
Hw22Qz135Uer8D3r4gxX4ix0Bxup8YQjtsfUkhKlkEWgG8p6cCnQR/Z1iC9pAszn
iusx5QHuI+ggua7FsK4W61BkGcgXR8LHCLGUUKujDhkMV/0ia6XkALzVF6+vZsBJ
TpbweVznmhn749HT+7rbNivyQbuIJzwGuOEd09RJSxvYmdiOaXSAdlRXltfXG3TB
MDtHtbUWUlKlAlmYCUUNZgdB94m9ack5hEfE/TVYfrs2TZTYs0Ntc9EX1/UjIpbl
shOpK7dS9DvZqXt/Z7VfDFjOP49QZlg+kvf6k4pPV/QHRi6W0g1e94Wrh1qQeIAP
BWWlDgi/MuV7qEmjggv8MpT+rkz/Mdhs63lFBc/4iaHt3KK4viX4pS+tXzSp7T1k
kIBs7qiV12aqDSx2KlROZN3P2Vqrol5eHH6r/38maJJarciBDneYNwzXSo2LzJse
1VGwDRDaqtlYXlxaXQe2nmq0LW3cgCGkHFFABZGJxTvpXOqEE36qGY5UA8gAljLe
Vruc6kOWL+pO3NjaWQc9qS/wV7S/zfBJpEoBgPmJQwOXICwg4SVaiz+2dEXV3JOD
yVxasfM90zVyhgZo6dM7+V4bXRIxKXd75HcgQOmGk/fmXIi6IbsxX8vC4ZXS7wMq
UciFJmY1p00UmRRxhCYivj+PktMMAVT1adSJsvyCb50Blvlug0yeqAJqgbUSfFWQ
iw2X8TpKYC2/vDEkXNw0oSY8bsDFE27MaZGkVRHAPtJmE4E81JObvumdfdm+yhCA
whmMd5XQTb77TnarOLwGpc7nN6DKzMgdCJi0dDPS/EmLGTctZgK3STWJ8CWE1TG4
NTdkrgVF5K8AAfUxGUuVMbsPRCLZTdJulFyZPdGAUFaVMI7DV6bAgIZ9g2OOQDnK
QDINl23bF0Qwpds+r/TKmn4HO0AIuq6/i/KSM9bxURpWkWqGKUV5LJpDYrzmcr3e
adGJv64sqFduas+Py/klgrjTky8qP5P/WS8xE430dYZnIUXA9U/kHgf69SeDNKpw
hpHR7mgnJVuP13mn1jJe8q9otGduywSHvCWEBMgxuQN6d+7+pzKqiF4zf5DGEbJP
ImhPgUGHw9R3/EDuT3+JuxjN9B1suvLdMjIe/Tg7VcMUd2ZlSVC4Y+N2gpPIrNyp
V39XeVfXuaBpNHWwYVwZ8bhKNhu36qCfzpfs0KkJRP7Wa85hXBEAymko0v9QBxMv
N6npPN8ET5HXKB4hQq6wHCGDsyTUr1YOKFEgxJS76ffp2ul49jOk4pk3Jni+6rih
A3yZTofGp0AKy7O622Rf04MEKk8GH6Ur38WX0siQ0l9Q7VH88Tuwln8rC82yKSgX
5gHMGqtvkjBZgABCuF1DS68sHsuodp0sEyU1Cv7waktii3nId2TMGQj0f6MZtxWN
nVRFLqsSQrbUXNw3xlsfCrRuMD8q4nYMIw72bR2kajIfTPfxodlButM=
-----END ENCRYPTED PRIVATE KEY-----
', '-----BEGIN CERTIFICATE-----
MIIE4jCCAsqgAwIBAgIUT28vHFyAPlM/C0/+ciiEEWR4qKYwDQYJKoZIhvcNAQEL
BQAwcDELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0ZSBQ
S0kgQXV0aG9yaXR5MR0wGwYDVQQLDBRTZWN1cml0eSBDQSBTZXJ2aWNlczEXMBUG
A1UEAwwOSG9tZWx5IFJvb3QgQ0EwHhcNMjYxMjAxMDc0MzAyWhcNMjgxMTMwMDc0
ODAyWjCBgzELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0
ZSBQS0kgQXV0aG9yaXR5MQ4wDAYDVQQLDAVBZG1pbjEVMBMGA1UEBRMMMDAxMDk5
MDAwMDAxMSIwIAYDVQQDDBlRdeG6o24gVHLhu4sgVmnDqm4gSG9tZWx5MIIBIjAN
BgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAuLSpv+5mABrbHbDG/gIk//86eT+v
RICdGjFgYccQ9t1pDBS1juGEIc3Ipq5Yh+AONKLUjAkNT4vJWjMRojOTZNK4HgRb
MQM80WNBJFjSsAujKtCT1Oqef6Q6kWq1o8z540v0167PqHfuogdUffk340UtsyTh
kGI5PNYIBjlNBY77zH0v5QECetwvO0l7mw7VBkSH40g5f19wgI1hn7uIv4K/9r5L
LomWa2pAdJ/89MmS3aanueqEtuhN8ngslEqbDGN8UrboYHOMKcimcZzmwAQNFVJX
KAMdOK6A/pDDtI3nO0Rg0P738CC65JqdPT+gCzAmF0AsmTPFNhZFJZyvjQIDAQAB
o2AwXjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIF4DAdBgNVHQ4EFgQUMxG2
xjPn3FyzRo420b/Xy17X5FAwHwYDVR0jBBgwFoAULRTajObqQFMsI0H9fzA7CRpZ
bA4wDQYJKoZIhvcNAQELBQADggIBAHZBbnMRk4A+UIh9uZU0EI0gNNr+LH7rkJMG
57TI8SccKOrOwNXQC1/jQy5AoS87FlqUzRDLEiQlcJ8XmksRdVCJ8pgNvzhydLUY
VQHtpIYel6XkFjnXgj9dizXQuENyb7DKbCWypFBrMhF1LJ0SwHENd4jNU1r4FmML
yIUe0GRZdyEXA1HxKhz92xf+hPm9RTNi4qsx0GrmyA23sjIg9xTgtJgAWB2kvABq
1MUJdYFNfhptrY1ITsucAPzLiOtu4sLNugzekQnFI5wtHy/qRZ/0JqBWdf2FELoV
pdG7aGM1B5fz0nIW123KExGvYW39kXi9HHux9RyVHX0uRUc+EI4jrz5v94N+kIDb
RIGMuHh7cC6pk++LY9rr3IV/7Uyr/qURRPeiYPw3hcYqtl4t1shWyoBEzmSn5Jxa
NMU3Ar7i0rc+9j1sqXas6X34LklxGJMfj2IxQUQ7Kus/R8pA+VpRJz0jQvw/1009
VvC3RVVxNQJRNykYmo148urZEJIOV9xlHEKOkAOVOj+lScmTQbOjDqZ0nBaZ3pLT
2JQVmtFk4Yp4WNnxYppVpOT6nxrizPnxrgAGtr2EcTD0Vz3t5ma5O7/XJHmZ4a6X
7UnRXzPhFUaH6qYaN1sdd6v8br9pLr3UV2RjI2EIi5RLIrxkCCkviA3PWin02nK1
nEeYtOky
-----END CERTIFICATE-----
', '2026-12-01 07:43:02', '2028-11-30 07:48:02', 'ACTIVE');
INSERT INTO [External_CA_DB].dbo.ca_certificates (cccd, serial_number, subject_dn, issuer_dn, public_key_pem, encrypted_private_key_pem, certificate_pem, not_before, not_after, status) VALUES ('079099000002', '0x7ef4338f284d8a82c83d9640b164a6f6c128b0c8', N'CN=Nguyễn Văn An,2.5.4.5=079099000002,OU=Resident,O=Homely Real Estate PKI Authority,C=VN', N'CN=Homely Root CA,OU=Security CA Services,O=Homely Real Estate PKI Authority,C=VN', '-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAxh3pBr8sw/NLs0u1x89v
Nsu4TD9K8jlQdF50KyzZWL8AtG/rK/yE6Qum5+G73DY8u6PJ3uXlwGnvsInYI4Mu
RxNsdVo+fB3Yqm3omPAKg5DpZDieDfO8jqPskTfUJDe0bKv6cgHW5W8uC3HLuwN/
igcd6LNTvt+R5/yy6cbFZ6SaizYYwL8rOgS5jFuK5mb2QWRXinAoc72i/USHJyKy
sZaedgTxSTxqvt9Ma7QvjCKmeEcOhKQ0BxVEaTzvhEzTu7EvHuaabpqBzn87gk0n
l/UlktixLlxb+iNvrjVrF8sPXKLhc8iIQ60Ja1gEly0/5vP3loXN1xTuWu6lRjEx
iQIDAQAB
-----END PUBLIC KEY-----
', '-----BEGIN ENCRYPTED PRIVATE KEY-----
MIIFNTBfBgkqhkiG9w0BBQ0wUjAxBgkqhkiG9w0BBQwwJAQQGuDK+3KyLSAid4Lu
AiHlgwICCAAwDAYIKoZIhvcNAgkFADAdBglghkgBZQMEASoEEPlIJQsD+r0SOa3m
QiXjzX8EggTQVBISMG+EUxlHYd1jtB63050w1DpxF+sBaQCU5iyratc3o23v1Wh1
eUL7QcZ0RX3cVCh7SOp6Saf655KHBrZeeMdfaQE1YAZ/1hvcS170BqQLaQNeA22n
bVXbqOGu68u7sVufbDLf4xmnPF8Sazu4M2YKdGJ5F+y9SMwyWxiDe/WbmmcpuV+a
fjldeNMO5H7iD5DbqSX98K6u2B5w+qicvDIqbvr3oKA27nHx23Kq5GHlBQjSjy/m
BFtMhPwHH+RT+LtrUERv5N39qRZwsF9QGfbQIIIitCOCxIIRXgSeXA4VIHeIFw1N
XAsXVsZm8kbNQ7kONTLi2Eh6v6+RnnEgDmCih+30P4x2KVlkuR9IfiBPvC95VxWu
Qq3bNRrNJ5Y8537Qkl0C1VwVO2tf40rOqywDTgVkGoHJxPyKuq5kwPH4YnHxM9wZ
Qtdua/0/I5NJyfB7f3PAWuryH02FX0xQwFhkRPsLNsbqe4cNTczCudBq1X9woXoz
YZxIHI9j1D9lCoScEZ1UBx3m1P6UVWYSGDZp7v/vRxu5M9SjXp94sClFWglzw7WV
RNr4NsYpz7KMWLtYUnf8X3XKJxUM3SxtjZFy2v82oBBex0oHp6jh1MjprStThe2k
SgDMsoJA2keL4qJs118J+pobd891trp+uXvTWZ93KVdl+Lq28/WRmi1okKjzZk9U
5L3E1i5Yw2ee6wGEYVMkvIUmUCtq01VEDkS3hA5jRa9vMXMm7JpW5JTT2oNkjirf
QpSp499AUqGbYsGLvwEJmoInREesyMDHDLnmdM6HG2AZAf1kNMZjTPrFDhmgJbp9
CpdLiuUruAQ0kjP4XOGjQvMMshKpLTxlev8KvCUsZBvHONcHKlC6fTzkVLbmCkZ7
S4HsUwy4vHjIVZ+t6QZqIgYqZhfchz5k+sAB25ALy6AC7hnatHiP8zmijGw1AXD+
/Dlv74bRXmL2W+vwjlP8/VlmzEyVmCA53p8m0VeX7r+Et5fiBgNu2lxErbY+VcaT
yNcdwUxb8TRkXoRu+e25hy2g/TRyHT+345ygINzOl5aY84ArSYQR8rnuOpPNpFp9
tw32jeNc6irW1xzgGEUA8X3uR0zL0jBaI9NJm+4kTG8KwARUuSf1Er2Pcnpzu5Nn
NADwS4fm6O8alZRwBDCxf4eaUgC/1lNiBmuPrmfsfPjP+2vaPDkpATGsq2IHEgnr
qTpG+XfKu3sEjAC7uTVThRGFMmS8UwQ+GIUtVVze5MJzvProYoyogqJi3th+itJR
Dzo4V5rvaoX25a9RDGAK3ondpawXEExSPHi2ga8boI4opgSPGjwuiJtVFm9DTXIT
/A74sEM0eVio65/MattpH/gzwtCvuDdpLABfhjNeSZRDUr+3JX+kCJt9k/A7PCFE
WC8IivXM6Ne/xUB6nGvaYqsnCwPvF+0FucHWY8HRlob8az2eHVvlYd9e5RbRbhyF
+2yW3cmL2U8kXQ8k6pvC1958U2tis3ee03L4LiT8N/97vz4dPHybo8K0VOOi/9fp
8rtHg6Jf/80vFEH71L1HLglSEHZj5hRT8f0kvEhKvFb8ztEnemzVrVj4TFXOcN42
CJ4SuPAyQCYTIbnmstME8WUN+830lCtUpUbXSorQK5ov3RePb/hNKCU=
-----END ENCRYPTED PRIVATE KEY-----
', '-----BEGIN CERTIFICATE-----
MIIE2zCCAsOgAwIBAgIUfvQzjyhNioLIPZZAsWSm9sEosMgwDQYJKoZIhvcNAQEL
BQAwcDELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0ZSBQ
S0kgQXV0aG9yaXR5MR0wGwYDVQQLDBRTZWN1cml0eSBDQSBTZXJ2aWNlczEXMBUG
A1UEAwwOSG9tZWx5IFJvb3QgQ0EwHhcNMjYxMjAxMDc0MzAyWhcNMjgxMTMwMDc0
ODAyWjB9MQswCQYDVQQGEwJWTjEpMCcGA1UECgwgSG9tZWx5IFJlYWwgRXN0YXRl
IFBLSSBBdXRob3JpdHkxETAPBgNVBAsMCFJlc2lkZW50MRUwEwYDVQQFEwwwNzkw
OTkwMDAwMDIxGTAXBgNVBAMMEE5ndXnhu4VuIFbEg24gQW4wggEiMA0GCSqGSIb3
DQEBAQUAA4IBDwAwggEKAoIBAQDGHekGvyzD80uzS7XHz282y7hMP0ryOVB0XnQr
LNlYvwC0b+sr/ITpC6bn4bvcNjy7o8ne5eXAae+widgjgy5HE2x1Wj58HdiqbeiY
8AqDkOlkOJ4N87yOo+yRN9QkN7Rsq/pyAdblby4Lccu7A3+KBx3os1O+35Hn/LLp
xsVnpJqLNhjAvys6BLmMW4rmZvZBZFeKcChzvaL9RIcnIrKxlp52BPFJPGq+30xr
tC+MIqZ4Rw6EpDQHFURpPO+ETNO7sS8e5ppumoHOfzuCTSeX9SWS2LEuXFv6I2+u
NWsXyw9couFzyIhDrQlrWASXLT/m8/eWhc3XFO5a7qVGMTGJAgMBAAGjYDBeMAwG
A1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgXgMB0GA1UdDgQWBBRUm31zuVmzssHe
k3u4Cb0D0wzHyDAfBgNVHSMEGDAWgBQtFNqM5upAUywjQf1/MDsJGllsDjANBgkq
hkiG9w0BAQsFAAOCAgEACXzn7BkpiG/+1IsOibcXd6wgdc3D0mtILVhNy0n8Ahzv
CMGeQsoqZ7eVnf70tBQcdmFtRhIcZlzm94gUZjQO9lyDoS79ia1+x02rMwN8Zm94
/kXvlMCo/EZ0z4kQ8NRYORo5HZV6jd1oCFBQLgJyZvcR8JBDzbPZLo5XTyPqzGWa
ElCwVU/1s5udhzHHixqD98jmN9KoHdcq5tblz6ojGr7Ndo82PinpztIgGRkLMpSx
0KIJmeK5xCczOzbu6o0kq9ITaCQ9IYxRcOfvhFd/KxjWyoStQLHj1HAzTCeHxaTI
R7JZN/O54R7oq0cohPx+ZVeUr7Iga78GYRoE6fY9QyLoloUOtH9M9kZ3oUH4Sk4t
qfFXAGHitUuO0bTNMrI9i/tADTslNm+IeyT3qxl7Wu9SlrAVGi4mxl08v5a843yh
iASdBOIT0ZLlU5/jZ6VS+wQrWhBf3OmFMQPZ4fczNjQwnOXZQDP63AvHYN+G3X0I
+GgPPMnddyOaPh1dxhP0M3GT4if6HNpyu140/KDmKkCrDqgueNN20Es4A5uiqKhy
OJ8aBtUL86ahr5IGF2KPUoHK8dRkcJeQKk9ju2YLTWeVcnf5lSuIcG/sr5EiWdXA
sUjRcG69wP9ajfyzsCxqkXmmlPgpnwrGCMt796zHe0mPAg62u91cFEUejhEViTY=
-----END CERTIFICATE-----
', '2026-12-01 07:43:02', '2028-11-30 07:48:02', 'ACTIVE');
GO

INSERT INTO dbo.Users (username, email, password_hash, role, full_name, phone, cccd, cccd_masked, date_of_birth, gender, address, certificate_serial, certificate_pem, public_key_pem, email_verified, is_active, is_deleted, status, deleted_at) VALUES (N'admin', N'bote0366@gmail.com', N'pbkdf2_sha256$120000$59cb7603a4fecada8039f588424b127e$8ca296aaf5b8c93ff197172c20b966cfad702af0df21c1a36a1ea6c6c8b5a76a', N'ADMIN', N'Quản Trị Viên Homely', N'0901112233', N'001099000001', N'0010****01', '1992-05-15', N'MALE', N'Ban Quản Lý Chung Cư Homely, Tòa A, TP.HCM', N'0x4f6f2f1c5c803e533f0b4ffe722884116478a8a6', (SELECT TOP 1 certificate_pem FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '001099000001' AND status = 'ACTIVE'), (SELECT TOP 1 public_key_pem FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '001099000001' AND status = 'ACTIVE'), 1, 1, 0, N'ACTIVE', NULL);
INSERT INTO dbo.Users (username, email, password_hash, role, full_name, phone, cccd, cccd_masked, date_of_birth, gender, address, certificate_serial, certificate_pem, public_key_pem, email_verified, is_active, is_deleted, status, deleted_at) VALUES (N'user', N'user@homely.vn', N'pbkdf2_sha256$120000$db5020f11857cb83bf5a96cd6716da40$5d917691db345d59ffa68abd3fb3469d5814db885eedaef6e2c2b131d3511742', N'USER', N'Nguyễn Văn An', N'0909123456', N'079099000002', N'0790****02', '1998-08-20', N'MALE', N'Phòng A201 - Tòa A - Homely, TP.HCM', N'0x7ef4338f284d8a82c83d9640b164a6f6c128b0c8', (SELECT TOP 1 certificate_pem FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '079099000002' AND status = 'ACTIVE'), (SELECT TOP 1 public_key_pem FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '079099000002' AND status = 'ACTIVE'), 1, 1, 0, N'ACTIVE', NULL);
DECLARE @admin_id BIGINT = (SELECT user_id FROM dbo.Users WHERE username = N'admin');
DECLARE @user_id  BIGINT = (SELECT user_id FROM dbo.Users WHERE username = N'user');

INSERT INTO dbo.UserProfiles (user_id, full_name, date_of_birth, gender, ethnicity, religion, nationality, marital_status, email, phone, place_of_birth, perm_country, perm_province, perm_ward, perm_street, temp_address, cccd)
SELECT user_id, full_name, date_of_birth, CASE WHEN gender = N'MALE' THEN N'Nam' ELSE N'Nữ' END, N'Kinh', N'Không', N'Việt Nam', N'Độc thân', email, phone, N'TP. Hồ Chí Minh', N'Việt Nam', N'TP. Hồ Chí Minh', N'Phường Bến Nghé', N'12 Nguyễn Huệ', address, cccd
FROM dbo.Users;

INSERT INTO dbo.Buildings (building_code, name, total_floors) VALUES (N'A', N'Tòa A', 7);
INSERT INTO dbo.Buildings (building_code, name, total_floors) VALUES (N'B', N'Tòa B', 7);

INSERT INTO dbo.Rooms (room_code, room_name, building_id, building_block, floor_no, area_m2, rent_price, deposit_amount, max_occupants, current_occupants, amenities, description, status) VALUES
(N'A101', N'Phòng A101 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 36.00, 2000.00, 2000.00, 1, 0, N'Ban công, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất', N'[Phòng Demo 2.000đ] Tòa A - Tầng 1 - Tối đa 1 người. Tiện nghi: Ban công, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A102', N'Phòng A102 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 36.00, 6000000.00, 6000000.00, 1, 0, N'Tủ lạnh, Máy lạnh, Sofa & bàn trà, Giường tủ full nội thất', N'Tòa A - Tầng 1 - Tối đa 1 người. Tiện nghi: Tủ lạnh, Máy lạnh, Sofa & bàn trà, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A103', N'Phòng A103 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 48.00, 2000.00, 2000.00, 2, 0, N'Máy lạnh, Bếp từ & hút mùi, Ban công, Tủ lạnh, Sofa & bàn trà', N'[Phòng Demo 2.000đ] Tòa A - Tầng 1 - Tối đa 2 người. Tiện nghi: Máy lạnh, Bếp từ & hút mùi, Ban công, Tủ lạnh, Sofa & bàn trà.', N'AVAILABLE'),

(N'A104', N'Phòng A104 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 48.00, 7850000.00, 7850000.00, 2, 0, N'Máy giặt riêng, Bếp từ & hút mùi, Bình nóng lạnh, Giường tủ full nội thất, Sofa & bàn trà', N'Tòa A - Tầng 1 - Tối đa 2 người. Tiện nghi: Máy giặt riêng, Bếp từ & hút mùi, Bình nóng lạnh, Giường tủ full nội thất, Sofa & bàn trà.', N'AVAILABLE'),

(N'A105', N'Phòng A105 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 62.00, 2000.00, 2000.00, 3, 0, N'Bếp từ & hút mùi, Ban công, Bình nóng lạnh, Giường tủ full nội thất, Máy lạnh', N'[Phòng Demo 2.000đ] Tòa A - Tầng 1 - Tối đa 3 người. Tiện nghi: Bếp từ & hút mùi, Ban công, Bình nóng lạnh, Giường tủ full nội thất, Máy lạnh.', N'AVAILABLE'),

(N'A106', N'Phòng A106 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 62.00, 9800000.00, 9800000.00, 3, 0, N'Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất, Máy giặt riêng, Bình nóng lạnh', N'Tòa A - Tầng 1 - Tối đa 3 người. Tiện nghi: Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất, Máy giặt riêng, Bình nóng lạnh.', N'AVAILABLE'),

(N'A107', N'Phòng A107 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 78.00, 2000.00, 2000.00, 4, 0, N'Bếp từ & hút mùi, Máy lạnh, Ban công, Bình nóng lạnh', N'[Phòng Demo 2.000đ] Tòa A - Tầng 1 - Tối đa 4 người. Tiện nghi: Bếp từ & hút mùi, Máy lạnh, Ban công, Bình nóng lạnh.', N'AVAILABLE'),

(N'A108', N'Phòng A108 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 1, 78.00, 11900000.00, 11900000.00, 4, 0, N'Máy giặt riêng, Sofa & bàn trà, Ban công, Máy lạnh, Tủ lạnh', N'Tòa A - Tầng 1 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Sofa & bàn trà, Ban công, Máy lạnh, Tủ lạnh.', N'AVAILABLE'),

(N'A201', N'Phòng A201 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 36.00, 6450000.00, 6450000.00, 1, 1, N'Giường tủ full nội thất, Sofa & bàn trà, Bếp từ & hút mùi, Ban công, Tủ lạnh, Máy lạnh', N'Tòa A - Tầng 2 - Tối đa 1 người. Tiện nghi: Giường tủ full nội thất, Sofa & bàn trà, Bếp từ & hút mùi, Ban công, Tủ lạnh, Máy lạnh.', N'REGISTERED'),

(N'A202', N'Phòng A202 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 36.00, 5850000.00, 5850000.00, 1, 0, N'Bình nóng lạnh, Giường tủ full nội thất, Ban công, Bếp từ & hút mùi', N'Tòa A - Tầng 2 - Tối đa 1 người. Tiện nghi: Bình nóng lạnh, Giường tủ full nội thất, Ban công, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A203', N'Phòng A203 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 48.00, 7500000.00, 7500000.00, 2, 0, N'Máy giặt riêng, Bình nóng lạnh, Sofa & bàn trà, Ban công', N'Tòa A - Tầng 2 - Tối đa 2 người. Tiện nghi: Máy giặt riêng, Bình nóng lạnh, Sofa & bàn trà, Ban công.', N'AVAILABLE'),

(N'A204', N'Phòng A204 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 48.00, 7400000.00, 7400000.00, 2, 0, N'Ban công, Máy giặt riêng, Máy lạnh', N'Tòa A - Tầng 2 - Tối đa 2 người. Tiện nghi: Ban công, Máy giặt riêng, Máy lạnh.', N'AVAILABLE'),

(N'A205', N'Phòng A205 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 62.00, 9100000.00, 9100000.00, 3, 0, N'Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh', N'Tòa A - Tầng 2 - Tối đa 3 người. Tiện nghi: Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh.', N'AVAILABLE'),

(N'A206', N'Phòng A206 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 62.00, 9850000.00, 9850000.00, 3, 0, N'Tủ lạnh, Máy giặt riêng, Giường tủ full nội thất, Ban công, Máy lạnh', N'Tòa A - Tầng 2 - Tối đa 3 người. Tiện nghi: Tủ lạnh, Máy giặt riêng, Giường tủ full nội thất, Ban công, Máy lạnh.', N'AVAILABLE'),

(N'A207', N'Phòng A207 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 78.00, 12250000.00, 12250000.00, 4, 0, N'Ban công, Máy giặt riêng, Bình nóng lạnh, Giường tủ full nội thất, Sofa & bàn trà, Máy lạnh', N'Tòa A - Tầng 2 - Tối đa 4 người. Tiện nghi: Ban công, Máy giặt riêng, Bình nóng lạnh, Giường tủ full nội thất, Sofa & bàn trà, Máy lạnh.', N'AVAILABLE'),

(N'A208', N'Phòng A208 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 2, 78.00, 12200000.00, 12200000.00, 4, 0, N'Ban công, Máy giặt riêng, Máy lạnh, Tủ lạnh, Bình nóng lạnh, Giường tủ full nội thất', N'Tòa A - Tầng 2 - Tối đa 4 người. Tiện nghi: Ban công, Máy giặt riêng, Máy lạnh, Tủ lạnh, Bình nóng lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A301', N'Phòng A301 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 36.00, 6600000.00, 6600000.00, 1, 0, N'Máy lạnh, Giường tủ full nội thất, Tủ lạnh, Ban công, Sofa & bàn trà, Máy giặt riêng', N'Tòa A - Tầng 3 - Tối đa 1 người. Tiện nghi: Máy lạnh, Giường tủ full nội thất, Tủ lạnh, Ban công, Sofa & bàn trà, Máy giặt riêng.', N'AVAILABLE'),

(N'A302', N'Phòng A302 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 36.00, 5850000.00, 5850000.00, 1, 0, N'Giường tủ full nội thất, Sofa & bàn trà, Máy giặt riêng', N'Tòa A - Tầng 3 - Tối đa 1 người. Tiện nghi: Giường tủ full nội thất, Sofa & bàn trà, Máy giặt riêng.', N'AVAILABLE'),

(N'A303', N'Phòng A303 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 48.00, 8150000.00, 8150000.00, 2, 0, N'Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh, Máy lạnh', N'Tòa A - Tầng 3 - Tối đa 2 người. Tiện nghi: Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh, Máy lạnh.', N'AVAILABLE'),

(N'A304', N'Phòng A304 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 48.00, 7350000.00, 7350000.00, 2, 0, N'Tủ lạnh, Máy giặt riêng, Máy lạnh', N'Tòa A - Tầng 3 - Tối đa 2 người. Tiện nghi: Tủ lạnh, Máy giặt riêng, Máy lạnh.', N'AVAILABLE'),

(N'A305', N'Phòng A305 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 62.00, 10050000.00, 10050000.00, 3, 0, N'Bình nóng lạnh, Máy lạnh, Ban công, Sofa & bàn trà, Giường tủ full nội thất, Máy giặt riêng', N'Tòa A - Tầng 3 - Tối đa 3 người. Tiện nghi: Bình nóng lạnh, Máy lạnh, Ban công, Sofa & bàn trà, Giường tủ full nội thất, Máy giặt riêng.', N'AVAILABLE'),

(N'A306', N'Phòng A306 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 62.00, 9950000.00, 9950000.00, 3, 0, N'Máy lạnh, Ban công, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Sofa & bàn trà', N'Tòa A - Tầng 3 - Tối đa 3 người. Tiện nghi: Máy lạnh, Ban công, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Sofa & bàn trà.', N'AVAILABLE'),

(N'A307', N'Phòng A307 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 78.00, 12150000.00, 12150000.00, 4, 0, N'Giường tủ full nội thất, Bếp từ & hút mùi, Tủ lạnh, Bình nóng lạnh, Máy giặt riêng, Máy lạnh', N'Tòa A - Tầng 3 - Tối đa 4 người. Tiện nghi: Giường tủ full nội thất, Bếp từ & hút mùi, Tủ lạnh, Bình nóng lạnh, Máy giặt riêng, Máy lạnh.', N'AVAILABLE'),

(N'A308', N'Phòng A308 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 3, 78.00, 11750000.00, 11750000.00, 4, 0, N'Bình nóng lạnh, Máy lạnh, Tủ lạnh, Máy giặt riêng, Bếp từ & hút mùi', N'Tòa A - Tầng 3 - Tối đa 4 người. Tiện nghi: Bình nóng lạnh, Máy lạnh, Tủ lạnh, Máy giặt riêng, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A401', N'Phòng A401 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 36.00, 6250000.00, 6250000.00, 1, 0, N'Máy lạnh, Bình nóng lạnh, Máy giặt riêng, Giường tủ full nội thất, Bếp từ & hút mùi', N'Tòa A - Tầng 4 - Tối đa 1 người. Tiện nghi: Máy lạnh, Bình nóng lạnh, Máy giặt riêng, Giường tủ full nội thất, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A402', N'Phòng A402 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 36.00, 6600000.00, 6600000.00, 1, 0, N'Máy giặt riêng, Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi, Ban công, Máy lạnh', N'Tòa A - Tầng 4 - Tối đa 1 người. Tiện nghi: Máy giặt riêng, Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi, Ban công, Máy lạnh.', N'AVAILABLE'),

(N'A403', N'Phòng A403 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 48.00, 7400000.00, 7400000.00, 2, 0, N'Ban công, Giường tủ full nội thất, Sofa & bàn trà', N'Tòa A - Tầng 4 - Tối đa 2 người. Tiện nghi: Ban công, Giường tủ full nội thất, Sofa & bàn trà.', N'AVAILABLE'),

(N'A404', N'Phòng A404 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 48.00, 7400000.00, 7400000.00, 2, 0, N'Giường tủ full nội thất, Bình nóng lạnh, Máy giặt riêng', N'Tòa A - Tầng 4 - Tối đa 2 người. Tiện nghi: Giường tủ full nội thất, Bình nóng lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'A405', N'Phòng A405 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 62.00, 9550000.00, 9550000.00, 3, 0, N'Sofa & bàn trà, Bình nóng lạnh, Ban công, Bếp từ & hút mùi, Máy giặt riêng', N'Tòa A - Tầng 4 - Tối đa 3 người. Tiện nghi: Sofa & bàn trà, Bình nóng lạnh, Ban công, Bếp từ & hút mùi, Máy giặt riêng.', N'AVAILABLE'),

(N'A406', N'Phòng A406 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 62.00, 9800000.00, 9800000.00, 3, 0, N'Sofa & bàn trà, Bếp từ & hút mùi, Bình nóng lạnh, Giường tủ full nội thất, Ban công, Tủ lạnh', N'Tòa A - Tầng 4 - Tối đa 3 người. Tiện nghi: Sofa & bàn trà, Bếp từ & hút mùi, Bình nóng lạnh, Giường tủ full nội thất, Ban công, Tủ lạnh.', N'AVAILABLE'),

(N'A407', N'Phòng A407 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 78.00, 12150000.00, 12150000.00, 4, 0, N'Máy giặt riêng, Máy lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh', N'Tòa A - Tầng 4 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Máy lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh.', N'AVAILABLE'),

(N'A408', N'Phòng A408 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 4, 78.00, 12000000.00, 12000000.00, 4, 0, N'Bình nóng lạnh, Sofa & bàn trà, Máy lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng', N'Tòa A - Tầng 4 - Tối đa 4 người. Tiện nghi: Bình nóng lạnh, Sofa & bàn trà, Máy lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'A501', N'Phòng A501 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 36.00, 6450000.00, 6450000.00, 1, 0, N'Sofa & bàn trà, Máy giặt riêng, Bình nóng lạnh, Ban công, Tủ lạnh, Giường tủ full nội thất', N'Tòa A - Tầng 5 - Tối đa 1 người. Tiện nghi: Sofa & bàn trà, Máy giặt riêng, Bình nóng lạnh, Ban công, Tủ lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A502', N'Phòng A502 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 36.00, 6100000.00, 6100000.00, 1, 0, N'Máy giặt riêng, Máy lạnh, Bếp từ & hút mùi, Giường tủ full nội thất', N'Tòa A - Tầng 5 - Tối đa 1 người. Tiện nghi: Máy giặt riêng, Máy lạnh, Bếp từ & hút mùi, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A503', N'Phòng A503 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 48.00, 7750000.00, 7750000.00, 2, 0, N'Sofa & bàn trà, Bình nóng lạnh, Ban công, Giường tủ full nội thất, Bếp từ & hút mùi', N'Tòa A - Tầng 5 - Tối đa 2 người. Tiện nghi: Sofa & bàn trà, Bình nóng lạnh, Ban công, Giường tủ full nội thất, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A504', N'Phòng A504 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 48.00, 7400000.00, 7400000.00, 2, 0, N'Bình nóng lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng', N'Tòa A - Tầng 5 - Tối đa 2 người. Tiện nghi: Bình nóng lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'A505', N'Phòng A505 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 62.00, 9800000.00, 9800000.00, 3, 0, N'Giường tủ full nội thất, Máy giặt riêng, Sofa & bàn trà, Máy lạnh, Bình nóng lạnh', N'Tòa A - Tầng 5 - Tối đa 3 người. Tiện nghi: Giường tủ full nội thất, Máy giặt riêng, Sofa & bàn trà, Máy lạnh, Bình nóng lạnh.', N'AVAILABLE'),

(N'A506', N'Phòng A506 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 62.00, 9800000.00, 9800000.00, 3, 0, N'Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Máy lạnh, Giường tủ full nội thất', N'Tòa A - Tầng 5 - Tối đa 3 người. Tiện nghi: Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Máy lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A507', N'Phòng A507 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 78.00, 12000000.00, 12000000.00, 4, 0, N'Máy giặt riêng, Máy lạnh, Tủ lạnh, Sofa & bàn trà, Bình nóng lạnh, Bếp từ & hút mùi', N'Tòa A - Tầng 5 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Máy lạnh, Tủ lạnh, Sofa & bàn trà, Bình nóng lạnh, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A508', N'Phòng A508 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 5, 78.00, 12000000.00, 12000000.00, 4, 0, N'Tủ lạnh, Bếp từ & hút mùi, Sofa & bàn trà, Bình nóng lạnh, Máy giặt riêng, Máy lạnh', N'Tòa A - Tầng 5 - Tối đa 4 người. Tiện nghi: Tủ lạnh, Bếp từ & hút mùi, Sofa & bàn trà, Bình nóng lạnh, Máy giặt riêng, Máy lạnh.', N'AVAILABLE'),

(N'A601', N'Phòng A601 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 36.00, 6400000.00, 6400000.00, 1, 0, N'Bình nóng lạnh, Máy lạnh, Sofa & bàn trà, Bếp từ & hút mùi, Giường tủ full nội thất, Ban công', N'Tòa A - Tầng 6 - Tối đa 1 người. Tiện nghi: Bình nóng lạnh, Máy lạnh, Sofa & bàn trà, Bếp từ & hút mùi, Giường tủ full nội thất, Ban công.', N'AVAILABLE'),

(N'A602', N'Phòng A602 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 36.00, 5650000.00, 5650000.00, 1, 0, N'Ban công, Máy giặt riêng, Tủ lạnh', N'Tòa A - Tầng 6 - Tối đa 1 người. Tiện nghi: Ban công, Máy giặt riêng, Tủ lạnh.', N'AVAILABLE'),

(N'A603', N'Phòng A603 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 48.00, 7600000.00, 7600000.00, 2, 0, N'Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh, Máy giặt riêng', N'Tòa A - Tầng 6 - Tối đa 2 người. Tiện nghi: Giường tủ full nội thất, Bình nóng lạnh, Tủ lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'A604', N'Phòng A604 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 48.00, 7950000.00, 7950000.00, 2, 0, N'Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Bình nóng lạnh, Ban công', N'Tòa A - Tầng 6 - Tối đa 2 người. Tiện nghi: Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Bình nóng lạnh, Ban công.', N'AVAILABLE'),

(N'A605', N'Phòng A605 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 62.00, 9500000.00, 9500000.00, 3, 0, N'Máy giặt riêng, Bình nóng lạnh, Tủ lạnh, Bếp từ & hút mùi, Sofa & bàn trà', N'Tòa A - Tầng 6 - Tối đa 3 người. Tiện nghi: Máy giặt riêng, Bình nóng lạnh, Tủ lạnh, Bếp từ & hút mùi, Sofa & bàn trà.', N'AVAILABLE'),

(N'A606', N'Phòng A606 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 62.00, 9400000.00, 9400000.00, 3, 0, N'Tủ lạnh, Sofa & bàn trà, Bếp từ & hút mùi, Giường tủ full nội thất', N'Tòa A - Tầng 6 - Tối đa 3 người. Tiện nghi: Tủ lạnh, Sofa & bàn trà, Bếp từ & hút mùi, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A607', N'Phòng A607 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 78.00, 12050000.00, 12050000.00, 4, 0, N'Bình nóng lạnh, Máy giặt riêng, Máy lạnh, Ban công, Sofa & bàn trà, Tủ lạnh', N'Tòa A - Tầng 6 - Tối đa 4 người. Tiện nghi: Bình nóng lạnh, Máy giặt riêng, Máy lạnh, Ban công, Sofa & bàn trà, Tủ lạnh.', N'AVAILABLE'),

(N'A608', N'Phòng A608 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 6, 78.00, 11700000.00, 11700000.00, 4, 0, N'Bếp từ & hút mùi, Ban công, Sofa & bàn trà, Bình nóng lạnh, Máy lạnh', N'Tòa A - Tầng 6 - Tối đa 4 người. Tiện nghi: Bếp từ & hút mùi, Ban công, Sofa & bàn trà, Bình nóng lạnh, Máy lạnh.', N'AVAILABLE'),

(N'A701', N'Phòng A701 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 36.00, 6250000.00, 6250000.00, 1, 0, N'Bếp từ & hút mùi, Ban công, Sofa & bàn trà, Máy giặt riêng, Tủ lạnh, Bình nóng lạnh', N'Tòa A - Tầng 7 - Tối đa 1 người. Tiện nghi: Bếp từ & hút mùi, Ban công, Sofa & bàn trà, Máy giặt riêng, Tủ lạnh, Bình nóng lạnh.', N'AVAILABLE'),

(N'A702', N'Phòng A702 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 36.00, 5450000.00, 5450000.00, 1, 0, N'Sofa & bàn trà, Tủ lạnh, Bình nóng lạnh', N'Tòa A - Tầng 7 - Tối đa 1 người. Tiện nghi: Sofa & bàn trà, Tủ lạnh, Bình nóng lạnh.', N'AVAILABLE'),

(N'A703', N'Phòng A703 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 48.00, 7900000.00, 7900000.00, 2, 0, N'Máy giặt riêng, Giường tủ full nội thất, Sofa & bàn trà, Tủ lạnh, Bếp từ & hút mùi', N'Tòa A - Tầng 7 - Tối đa 2 người. Tiện nghi: Máy giặt riêng, Giường tủ full nội thất, Sofa & bàn trà, Tủ lạnh, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'A704', N'Phòng A704 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 48.00, 8100000.00, 8100000.00, 2, 0, N'Tủ lạnh, Ban công, Bếp từ & hút mùi, Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất', N'Tòa A - Tầng 7 - Tối đa 2 người. Tiện nghi: Tủ lạnh, Ban công, Bếp từ & hút mùi, Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A705', N'Phòng A705 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 62.00, 9350000.00, 9350000.00, 3, 0, N'Giường tủ full nội thất, Máy giặt riêng, Sofa & bàn trà', N'Tòa A - Tầng 7 - Tối đa 3 người. Tiện nghi: Giường tủ full nội thất, Máy giặt riêng, Sofa & bàn trà.', N'AVAILABLE'),

(N'A706', N'Phòng A706 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 62.00, 9550000.00, 9550000.00, 3, 0, N'Tủ lạnh, Bếp từ & hút mùi, Bình nóng lạnh, Ban công, Giường tủ full nội thất', N'Tòa A - Tầng 7 - Tối đa 3 người. Tiện nghi: Tủ lạnh, Bếp từ & hút mùi, Bình nóng lạnh, Ban công, Giường tủ full nội thất.', N'AVAILABLE'),

(N'A707', N'Phòng A707 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 78.00, 12100000.00, 12100000.00, 4, 0, N'Ban công, Bình nóng lạnh, Giường tủ full nội thất, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng', N'Tòa A - Tầng 7 - Tối đa 4 người. Tiện nghi: Ban công, Bình nóng lạnh, Giường tủ full nội thất, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'A708', N'Phòng A708 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'A'), N'A', 7, 78.00, 11550000.00, 11550000.00, 4, 0, N'Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Ban công', N'Tòa A - Tầng 7 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Bếp từ & hút mùi, Tủ lạnh, Ban công.', N'AVAILABLE'),
(N'B101', N'Phòng B101 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 33.00, 4850000.00, 4850000.00, 1, 0, N'Tủ lạnh, Bình nóng lạnh, Bếp từ & hút mùi, Máy giặt riêng', N'Tòa B - Tầng 1 - Tối đa 1 người. Tiện nghi: Tủ lạnh, Bình nóng lạnh, Bếp từ & hút mùi, Máy giặt riêng.', N'AVAILABLE'),
(N'B102', N'Phòng B102 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 33.00, 4800000.00, 4800000.00, 1, 0, N'Ban công, Bếp từ & hút mùi, Giường tủ full nội thất', N'Tòa B - Tầng 1 - Tối đa 1 người. Tiện nghi: Ban công, Bếp từ & hút mùi, Giường tủ full nội thất.', N'AVAILABLE'),
(N'B103', N'Phòng B103 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 45.00, 6250000.00, 6250000.00, 2, 0, N'Giường tủ full nội thất, Sofa & bàn trà, Bếp từ & hút mùi', N'Tòa B - Tầng 1 - Tối đa 2 người. Tiện nghi: Giường tủ full nội thất, Sofa & bàn trà, Bếp từ & hút mùi.', N'AVAILABLE'),
(N'B104', N'Phòng B104 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 45.00, 6850000.00, 6850000.00, 2, 0, N'Bếp từ & hút mùi, Ban công, Bình nóng lạnh, Tủ lạnh, Sofa & bàn trà, Giường tủ full nội thất', N'Tòa B - Tầng 1 - Tối đa 2 người. Tiện nghi: Bếp từ & hút mùi, Ban công, Bình nóng lạnh, Tủ lạnh, Sofa & bàn trà, Giường tủ full nội thất.', N'AVAILABLE'),
(N'B105', N'Phòng B105 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 59.00, 8300000.00, 8300000.00, 3, 0, N'Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Bếp từ & hút mùi', N'Tòa B - Tầng 1 - Tối đa 3 người. Tiện nghi: Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Bếp từ & hút mùi.', N'AVAILABLE'),
(N'B106', N'Phòng B106 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 59.00, 8800000.00, 8800000.00, 3, 0, N'Máy giặt riêng, Máy lạnh, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Sofa & bàn trà', N'Tòa B - Tầng 1 - Tối đa 3 người. Tiện nghi: Máy giặt riêng, Máy lạnh, Tủ lạnh, Bếp từ & hút mùi, Giường tủ full nội thất, Sofa & bàn trà.', N'AVAILABLE'),
(N'B107', N'Phòng B107 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 75.00, 9950000.00, 9950000.00, 4, 0, N'Ban công, Bình nóng lạnh, Sofa & bàn trà, Máy lạnh', N'Tòa B - Tầng 1 - Tối đa 4 người. Tiện nghi: Ban công, Bình nóng lạnh, Sofa & bàn trà, Máy lạnh.', N'AVAILABLE'),
(N'B108', N'Phòng B108 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 1, 75.00, 10250000.00, 10250000.00, 4, 0, N'Máy giặt riêng, Tủ lạnh, Ban công, Máy lạnh, Bình nóng lạnh', N'Tòa B - Tầng 1 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Ban công, Máy lạnh, Bình nóng lạnh.', N'AVAILABLE'),
(N'B201', N'Phòng B201 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 33.00, 4950000.00, 4950000.00, 1, 0, N'Ban công, Tủ lạnh, Giường tủ full nội thất, Máy lạnh', N'Tòa B - Tầng 2 - Tối đa 1 người. Tiện nghi: Ban công, Tủ lạnh, Giường tủ full nội thất, Máy lạnh.', N'AVAILABLE'),
(N'B202', N'Phòng B202 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 33.00, 4650000.00, 4650000.00, 1, 0, N'Bếp từ & hút mùi, Bình nóng lạnh, Máy giặt riêng', N'Tòa B - Tầng 2 - Tối đa 1 người. Tiện nghi: Bếp từ & hút mùi, Bình nóng lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'B203', N'Phòng B203 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 45.00, 6250000.00, 6250000.00, 2, 0, N'Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi', N'Tòa B - Tầng 2 - Tối đa 2 người. Tiện nghi: Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'B204', N'Phòng B204 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 45.00, 7050000.00, 7050000.00, 2, 0, N'Ban công, Giường tủ full nội thất, Bình nóng lạnh, Máy giặt riêng, Máy lạnh, Tủ lạnh', N'Tòa B - Tầng 2 - Tối đa 2 người. Tiện nghi: Ban công, Giường tủ full nội thất, Bình nóng lạnh, Máy giặt riêng, Máy lạnh, Tủ lạnh.', N'AVAILABLE'),

(N'B205', N'Phòng B205 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 59.00, 8250000.00, 8250000.00, 3, 0, N'Máy lạnh, Tủ lạnh, Bình nóng lạnh, Sofa & bàn trà, Ban công', N'Tòa B - Tầng 2 - Tối đa 3 người. Tiện nghi: Máy lạnh, Tủ lạnh, Bình nóng lạnh, Sofa & bàn trà, Ban công.', N'AVAILABLE'),

(N'B206', N'Phòng B206 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 59.00, 8550000.00, 8550000.00, 3, 0, N'Máy lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng, Bình nóng lạnh, Sofa & bàn trà', N'Tòa B - Tầng 2 - Tối đa 3 người. Tiện nghi: Máy lạnh, Bếp từ & hút mùi, Tủ lạnh, Máy giặt riêng, Bình nóng lạnh, Sofa & bàn trà.', N'AVAILABLE'),

(N'B207', N'Phòng B207 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 75.00, 10150000.00, 10150000.00, 4, 0, N'Máy giặt riêng, Ban công, Sofa & bàn trà, Máy lạnh', N'Tòa B - Tầng 2 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Ban công, Sofa & bàn trà, Máy lạnh.', N'AVAILABLE'),

(N'B208', N'Phòng B208 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 2, 75.00, 9850000.00, 9850000.00, 4, 0, N'Giường tủ full nội thất, Máy lạnh, Bình nóng lạnh', N'Tòa B - Tầng 2 - Tối đa 4 người. Tiện nghi: Giường tủ full nội thất, Máy lạnh, Bình nóng lạnh.', N'AVAILABLE'),

(N'B301', N'Phòng B301 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 33.00, 4700000.00, 4700000.00, 1, 0, N'Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh', N'Tòa B - Tầng 3 - Tối đa 1 người. Tiện nghi: Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh.', N'AVAILABLE'),

(N'B302', N'Phòng B302 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 33.00, 4900000.00, 4900000.00, 1, 0, N'Bếp từ & hút mùi, Giường tủ full nội thất, Máy giặt riêng', N'Tòa B - Tầng 3 - Tối đa 1 người. Tiện nghi: Bếp từ & hút mùi, Giường tủ full nội thất, Máy giặt riêng.', N'AVAILABLE'),

(N'B303', N'Phòng B303 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 45.00, 7150000.00, 7150000.00, 2, 0, N'Giường tủ full nội thất, Sofa & bàn trà, Ban công, Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi', N'Tòa B - Tầng 3 - Tối đa 2 người. Tiện nghi: Giường tủ full nội thất, Sofa & bàn trà, Ban công, Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'B304', N'Phòng B304 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 45.00, 6350000.00, 6350000.00, 2, 0, N'Bình nóng lạnh, Máy giặt riêng, Tủ lạnh, Sofa & bàn trà', N'Tòa B - Tầng 3 - Tối đa 2 người. Tiện nghi: Bình nóng lạnh, Máy giặt riêng, Tủ lạnh, Sofa & bàn trà.', N'AVAILABLE'),

(N'B305', N'Phòng B305 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 59.00, 7900000.00, 7900000.00, 3, 0, N'Máy giặt riêng, Tủ lạnh, Ban công', N'Tòa B - Tầng 3 - Tối đa 3 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Ban công.', N'AVAILABLE'),

(N'B306', N'Phòng B306 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 59.00, 8600000.00, 8600000.00, 3, 0, N'Bình nóng lạnh, Tủ lạnh, Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi, Máy lạnh', N'Tòa B - Tầng 3 - Tối đa 3 người. Tiện nghi: Bình nóng lạnh, Tủ lạnh, Sofa & bàn trà, Giường tủ full nội thất, Bếp từ & hút mùi, Máy lạnh.', N'AVAILABLE'),

(N'B307', N'Phòng B307 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 75.00, 9900000.00, 9900000.00, 4, 0, N'Bếp từ & hút mùi, Sofa & bàn trà, Ban công, Tủ lạnh', N'Tòa B - Tầng 3 - Tối đa 4 người. Tiện nghi: Bếp từ & hút mùi, Sofa & bàn trà, Ban công, Tủ lạnh.', N'AVAILABLE'),

(N'B308', N'Phòng B308 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 3, 75.00, 10550000.00, 10550000.00, 4, 0, N'Máy lạnh, Ban công, Bếp từ & hút mùi, Máy giặt riêng, Sofa & bàn trà, Tủ lạnh', N'Tòa B - Tầng 3 - Tối đa 4 người. Tiện nghi: Máy lạnh, Ban công, Bếp từ & hút mùi, Máy giặt riêng, Sofa & bàn trà, Tủ lạnh.', N'AVAILABLE'),

(N'B401', N'Phòng B401 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 33.00, 5000000.00, 5000000.00, 1, 0, N'Máy lạnh, Sofa & bàn trà, Bình nóng lạnh, Máy giặt riêng', N'Tòa B - Tầng 4 - Tối đa 1 người. Tiện nghi: Máy lạnh, Sofa & bàn trà, Bình nóng lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'B402', N'Phòng B402 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 33.00, 5500000.00, 5500000.00, 1, 0, N'Máy giặt riêng, Tủ lạnh, Ban công, Máy lạnh, Bếp từ & hút mùi, Sofa & bàn trà', N'Tòa B - Tầng 4 - Tối đa 1 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Ban công, Máy lạnh, Bếp từ & hút mùi, Sofa & bàn trà.', N'AVAILABLE'),

(N'B403', N'Phòng B403 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 45.00, 6150000.00, 6150000.00, 2, 0, N'Tủ lạnh, Ban công, Máy lạnh', N'Tòa B - Tầng 4 - Tối đa 2 người. Tiện nghi: Tủ lạnh, Ban công, Máy lạnh.', N'AVAILABLE'),

(N'B404', N'Phòng B404 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 45.00, 6900000.00, 6900000.00, 2, 0, N'Bình nóng lạnh, Bếp từ & hút mùi, Máy lạnh, Sofa & bàn trà, Tủ lạnh, Giường tủ full nội thất', N'Tòa B - Tầng 4 - Tối đa 2 người. Tiện nghi: Bình nóng lạnh, Bếp từ & hút mùi, Máy lạnh, Sofa & bàn trà, Tủ lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'B405', N'Phòng B405 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 59.00, 8600000.00, 8600000.00, 3, 0, N'Ban công, Máy lạnh, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh, Bếp từ & hút mùi', N'Tòa B - Tầng 4 - Tối đa 3 người. Tiện nghi: Ban công, Máy lạnh, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'B406', N'Phòng B406 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 59.00, 8700000.00, 8700000.00, 3, 0, N'Giường tủ full nội thất, Máy lạnh, Bếp từ & hút mùi, Ban công, Tủ lạnh, Sofa & bàn trà', N'Tòa B - Tầng 4 - Tối đa 3 người. Tiện nghi: Giường tủ full nội thất, Máy lạnh, Bếp từ & hút mùi, Ban công, Tủ lạnh, Sofa & bàn trà.', N'AVAILABLE'),

(N'B407', N'Phòng B407 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 75.00, 9700000.00, 9700000.00, 4, 0, N'Máy lạnh, Tủ lạnh, Bếp từ & hút mùi', N'Tòa B - Tầng 4 - Tối đa 4 người. Tiện nghi: Máy lạnh, Tủ lạnh, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'B408', N'Phòng B408 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 4, 75.00, 9850000.00, 9850000.00, 4, 0, N'Sofa & bàn trà, Ban công, Máy giặt riêng', N'Tòa B - Tầng 4 - Tối đa 4 người. Tiện nghi: Sofa & bàn trà, Ban công, Máy giặt riêng.', N'AVAILABLE'),

(N'B501', N'Phòng B501 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 33.00, 5050000.00, 5050000.00, 1, 0, N'Máy giặt riêng, Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh', N'Tòa B - Tầng 5 - Tối đa 1 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh.', N'AVAILABLE'),

(N'B502', N'Phòng B502 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 33.00, 5250000.00, 5250000.00, 1, 0, N'Bếp từ & hút mùi, Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh', N'Tòa B - Tầng 5 - Tối đa 1 người. Tiện nghi: Bếp từ & hút mùi, Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Bình nóng lạnh.', N'AVAILABLE'),

(N'B503', N'Phòng B503 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 45.00, 6150000.00, 6150000.00, 2, 0, N'Máy lạnh, Bếp từ & hút mùi, Ban công', N'Tòa B - Tầng 5 - Tối đa 2 người. Tiện nghi: Máy lạnh, Bếp từ & hút mùi, Ban công.', N'AVAILABLE'),

(N'B504', N'Phòng B504 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 45.00, 6950000.00, 6950000.00, 2, 0, N'Bếp từ & hút mùi, Bình nóng lạnh, Sofa & bàn trà, Tủ lạnh, Máy giặt riêng, Giường tủ full nội thất', N'Tòa B - Tầng 5 - Tối đa 2 người. Tiện nghi: Bếp từ & hút mùi, Bình nóng lạnh, Sofa & bàn trà, Tủ lạnh, Máy giặt riêng, Giường tủ full nội thất.', N'AVAILABLE'),

(N'B505', N'Phòng B505 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 59.00, 8300000.00, 8300000.00, 3, 0, N'Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Sofa & bàn trà', N'Tòa B - Tầng 5 - Tối đa 3 người. Tiện nghi: Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh, Sofa & bàn trà.', N'AVAILABLE'),

(N'B506', N'Phòng B506 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 59.00, 8250000.00, 8250000.00, 3, 0, N'Tủ lạnh, Bình nóng lạnh, Máy lạnh, Sofa & bàn trà, Ban công', N'Tòa B - Tầng 5 - Tối đa 3 người. Tiện nghi: Tủ lạnh, Bình nóng lạnh, Máy lạnh, Sofa & bàn trà, Ban công.', N'AVAILABLE'),

(N'B507', N'Phòng B507 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 75.00, 10100000.00, 10100000.00, 4, 0, N'Máy lạnh, Sofa & bàn trà, Tủ lạnh, Máy giặt riêng', N'Tòa B - Tầng 5 - Tối đa 4 người. Tiện nghi: Máy lạnh, Sofa & bàn trà, Tủ lạnh, Máy giặt riêng.', N'AVAILABLE'),

(N'B508', N'Phòng B508 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 5, 75.00, 10250000.00, 10250000.00, 4, 0, N'Bếp từ & hút mùi, Máy giặt riêng, Sofa & bàn trà, Tủ lạnh, Ban công', N'Tòa B - Tầng 5 - Tối đa 4 người. Tiện nghi: Bếp từ & hút mùi, Máy giặt riêng, Sofa & bàn trà, Tủ lạnh, Ban công.', N'AVAILABLE'),

(N'B601', N'Phòng B601 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 33.00, 5550000.00, 5550000.00, 1, 0, N'Máy giặt riêng, Tủ lạnh, Máy lạnh, Giường tủ full nội thất, Bếp từ & hút mùi, Bình nóng lạnh', N'Tòa B - Tầng 6 - Tối đa 1 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Máy lạnh, Giường tủ full nội thất, Bếp từ & hút mùi, Bình nóng lạnh.', N'AVAILABLE'),

(N'B602', N'Phòng B602 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 33.00, 5400000.00, 5400000.00, 1, 0, N'Bếp từ & hút mùi, Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh, Ban công, Sofa & bàn trà', N'Tòa B - Tầng 6 - Tối đa 1 người. Tiện nghi: Bếp từ & hút mùi, Tủ lạnh, Giường tủ full nội thất, Bình nóng lạnh, Ban công, Sofa & bàn trà.', N'AVAILABLE'),

(N'B603', N'Phòng B603 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 45.00, 6400000.00, 6400000.00, 2, 0, N'Máy giặt riêng, Ban công, Sofa & bàn trà, Bình nóng lạnh', N'Tòa B - Tầng 6 - Tối đa 2 người. Tiện nghi: Máy giặt riêng, Ban công, Sofa & bàn trà, Bình nóng lạnh.', N'AVAILABLE'),

(N'B604', N'Phòng B604 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 45.00, 7100000.00, 7100000.00, 2, 0, N'Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi, Sofa & bàn trà, Giường tủ full nội thất, Tủ lạnh', N'Tòa B - Tầng 6 - Tối đa 2 người. Tiện nghi: Máy lạnh, Máy giặt riêng, Bếp từ & hút mùi, Sofa & bàn trà, Giường tủ full nội thất, Tủ lạnh.', N'AVAILABLE'),

(N'B605', N'Phòng B605 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 59.00, 8000000.00, 8000000.00, 3, 0, N'Ban công, Bình nóng lạnh, Bếp từ & hút mùi, Máy lạnh', N'Tòa B - Tầng 6 - Tối đa 3 người. Tiện nghi: Ban công, Bình nóng lạnh, Bếp từ & hút mùi, Máy lạnh.', N'AVAILABLE'),

(N'B606', N'Phòng B606 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 59.00, 8450000.00, 8450000.00, 3, 0, N'Bình nóng lạnh, Máy lạnh, Bếp từ & hút mùi, Sofa & bàn trà, Ban công, Tủ lạnh', N'Tòa B - Tầng 6 - Tối đa 3 người. Tiện nghi: Bình nóng lạnh, Máy lạnh, Bếp từ & hút mùi, Sofa & bàn trà, Ban công, Tủ lạnh.', N'AVAILABLE'),

(N'B607', N'Phòng B607 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 75.00, 10600000.00, 10600000.00, 4, 0, N'Bình nóng lạnh, Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Ban công, Tủ lạnh', N'Tòa B - Tầng 6 - Tối đa 4 người. Tiện nghi: Bình nóng lạnh, Sofa & bàn trà, Máy giặt riêng, Giường tủ full nội thất, Ban công, Tủ lạnh.', N'AVAILABLE'),

(N'B608', N'Phòng B608 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 6, 75.00, 9950000.00, 9950000.00, 4, 0, N'Máy lạnh, Giường tủ full nội thất, Ban công', N'Tòa B - Tầng 6 - Tối đa 4 người. Tiện nghi: Máy lạnh, Giường tủ full nội thất, Ban công.', N'AVAILABLE'),

(N'B701', N'Phòng B701 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 33.00, 5100000.00, 5100000.00, 1, 0, N'Tủ lạnh, Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất', N'Tòa B - Tầng 7 - Tối đa 1 người. Tiện nghi: Tủ lạnh, Sofa & bàn trà, Máy lạnh, Giường tủ full nội thất.', N'AVAILABLE'),

(N'B702', N'Phòng B702 (1 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 33.00, 4600000.00, 4600000.00, 1, 0, N'Bình nóng lạnh, Ban công, Sofa & bàn trà', N'Tòa B - Tầng 7 - Tối đa 1 người. Tiện nghi: Bình nóng lạnh, Ban công, Sofa & bàn trà.', N'AVAILABLE'),

(N'B703', N'Phòng B703 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 45.00, 6350000.00, 6350000.00, 2, 0, N'Sofa & bàn trà, Bình nóng lạnh, Ban công, Máy lạnh', N'Tòa B - Tầng 7 - Tối đa 2 người. Tiện nghi: Sofa & bàn trà, Bình nóng lạnh, Ban công, Máy lạnh.', N'AVAILABLE'),

(N'B704', N'Phòng B704 (2 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 45.00, 6300000.00, 6300000.00, 2, 0, N'Tủ lạnh, Bình nóng lạnh, Máy giặt riêng, Bếp từ & hút mùi', N'Tòa B - Tầng 7 - Tối đa 2 người. Tiện nghi: Tủ lạnh, Bình nóng lạnh, Máy giặt riêng, Bếp từ & hút mùi.', N'AVAILABLE'),

(N'B705', N'Phòng B705 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 59.00, 8100000.00, 8100000.00, 3, 0, N'Tủ lạnh, Ban công, Sofa & bàn trà, Máy lạnh', N'Tòa B - Tầng 7 - Tối đa 3 người. Tiện nghi: Tủ lạnh, Ban công, Sofa & bàn trà, Máy lạnh.', N'AVAILABLE'),

(N'B706', N'Phòng B706 (3 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 59.00, 8650000.00, 8650000.00, 3, 0, N'Bình nóng lạnh, Sofa & bàn trà, Giường tủ full nội thất, Máy lạnh, Tủ lạnh, Ban công', N'Tòa B - Tầng 7 - Tối đa 3 người. Tiện nghi: Bình nóng lạnh, Sofa & bàn trà, Giường tủ full nội thất, Máy lạnh, Tủ lạnh, Ban công.', N'AVAILABLE'),

(N'B707', N'Phòng B707 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 75.00, 9950000.00, 9950000.00, 4, 0, N'Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh', N'Tòa B - Tầng 7 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Giường tủ full nội thất, Tủ lạnh.', N'AVAILABLE'),

(N'B708', N'Phòng B708 (4 người)', (SELECT building_id FROM dbo.Buildings WHERE building_code = N'B'), N'B', 7, 75.00, 10100000.00, 10100000.00, 4, 0, N'Máy giặt riêng, Tủ lạnh, Máy lạnh, Sofa & bàn trà', N'Tòa B - Tầng 7 - Tối đa 4 người. Tiện nghi: Máy giặt riêng, Tủ lạnh, Máy lạnh, Sofa & bàn trà.', N'AVAILABLE');

DECLARE @room_a201 BIGINT = (SELECT room_id FROM dbo.Rooms WHERE room_code = N'A201');
INSERT INTO dbo.RoomRegistrations (room_id, user_id, full_name, phone, cccd_masked, move_in_date, lease_months, status) VALUES (@room_a201, @user_id, N'Nguyễn Văn An', N'0909123456', N'0790****02', '2026-12-01', 6, N'ACTIVE');
DECLARE @reg_a201 BIGINT = SCOPE_IDENTITY();

INSERT INTO dbo.Contracts (
    contract_code, title, contract_type, room_id, registration_id, admin_id, resident_id,
    start_date, end_date, monthly_price, deposit_amount, payment_cycle_months, terms_content, status,
    contract_hash_sha256, admin_signature_base64, admin_certificate_pem, admin_cert_serial, admin_signer_name, admin_signed_at,
    resident_signature_base64, resident_certificate_pem, resident_cert_serial, resident_signer_name, resident_signed_at,
    ca_issuer, is_verified, verified_at
) VALUES (
    N'HD-2026-A201', N'Hợp đồng thuê phòng A201 (6 tháng - Đã ký số 2 bên)', N'LEASE', @room_a201, @reg_a201, @admin_id, @user_id,
    '2026-12-01', '2027-06-01', 6450000.00, 6450000.00, 1, N'Điều 1: Bên A (Ban Quản Lý Homely) cho Bên B (Nguyễn Văn An) thuê phòng A201 (Tòa A, Tầng 2, tối đa 1 người).
Điều 2: Thời hạn thuê 6 tháng từ 2026-12-01 đến 2027-06-01.
Điều 3: Giá thuê 6,450,000 VNĐ/tháng, tiền cọc 6,450,000 VNĐ.
Điều 4: Hợp đồng được ký số 2 bên qua hệ thống CA Homely.', N'HieuLuc',
    N'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27', N'Dfv4acZafSho1kAJ+5xNkrbkmUZacsrDc0t1aR/VHJLsE0zWyLogbV2DoPx5pEYMu6wKxC7gkU02UzrEvqjQpUm/JM8cUKv4FPPg2pKYz3CtMJaD1TfwQcdZSIxThGnED5BAJ1m++nANEKTCBG3sInuH4+D4CJmZwwTAJSe+Z5yhlZh4gILscAFrR9CGVJgDggLTKGWFD9OB7BEqmhhn+0FT0uR1fgJRuDKiLckKNd5dlW+7aA/I3uhN3noFqdjtSelPcJIb8hCVgpWBt8aP0vKvlAzcrYFIiMA/+nlav/CnEwRhVbMIbXERct/Hy4Ph5fcyI0QTDoVqqg/fyqvZqg==', N'-----BEGIN CERTIFICATE-----
MIIE4jCCAsqgAwIBAgIUT28vHFyAPlM/C0/+ciiEEWR4qKYwDQYJKoZIhvcNAQEL
BQAwcDELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0ZSBQ
S0kgQXV0aG9yaXR5MR0wGwYDVQQLDBRTZWN1cml0eSBDQSBTZXJ2aWNlczEXMBUG
A1UEAwwOSG9tZWx5IFJvb3QgQ0EwHhcNMjYxMjAxMDc0MzAyWhcNMjgxMTMwMDc0
ODAyWjCBgzELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0
ZSBQS0kgQXV0aG9yaXR5MQ4wDAYDVQQLDAVBZG1pbjEVMBMGA1UEBRMMMDAxMDk5
MDAwMDAxMSIwIAYDVQQDDBlRdeG6o24gVHLhu4sgVmnDqm4gSG9tZWx5MIIBIjAN
BgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAuLSpv+5mABrbHbDG/gIk//86eT+v
RICdGjFgYccQ9t1pDBS1juGEIc3Ipq5Yh+AONKLUjAkNT4vJWjMRojOTZNK4HgRb
MQM80WNBJFjSsAujKtCT1Oqef6Q6kWq1o8z540v0167PqHfuogdUffk340UtsyTh
kGI5PNYIBjlNBY77zH0v5QECetwvO0l7mw7VBkSH40g5f19wgI1hn7uIv4K/9r5L
LomWa2pAdJ/89MmS3aanueqEtuhN8ngslEqbDGN8UrboYHOMKcimcZzmwAQNFVJX
KAMdOK6A/pDDtI3nO0Rg0P738CC65JqdPT+gCzAmF0AsmTPFNhZFJZyvjQIDAQAB
o2AwXjAMBgNVHRMBAf8EAjAAMA4GA1UdDwEB/wQEAwIF4DAdBgNVHQ4EFgQUMxG2
xjPn3FyzRo420b/Xy17X5FAwHwYDVR0jBBgwFoAULRTajObqQFMsI0H9fzA7CRpZ
bA4wDQYJKoZIhvcNAQELBQADggIBAHZBbnMRk4A+UIh9uZU0EI0gNNr+LH7rkJMG
57TI8SccKOrOwNXQC1/jQy5AoS87FlqUzRDLEiQlcJ8XmksRdVCJ8pgNvzhydLUY
VQHtpIYel6XkFjnXgj9dizXQuENyb7DKbCWypFBrMhF1LJ0SwHENd4jNU1r4FmML
yIUe0GRZdyEXA1HxKhz92xf+hPm9RTNi4qsx0GrmyA23sjIg9xTgtJgAWB2kvABq
1MUJdYFNfhptrY1ITsucAPzLiOtu4sLNugzekQnFI5wtHy/qRZ/0JqBWdf2FELoV
pdG7aGM1B5fz0nIW123KExGvYW39kXi9HHux9RyVHX0uRUc+EI4jrz5v94N+kIDb
RIGMuHh7cC6pk++LY9rr3IV/7Uyr/qURRPeiYPw3hcYqtl4t1shWyoBEzmSn5Jxa
NMU3Ar7i0rc+9j1sqXas6X34LklxGJMfj2IxQUQ7Kus/R8pA+VpRJz0jQvw/1009
VvC3RVVxNQJRNykYmo148urZEJIOV9xlHEKOkAOVOj+lScmTQbOjDqZ0nBaZ3pLT
2JQVmtFk4Yp4WNnxYppVpOT6nxrizPnxrgAGtr2EcTD0Vz3t5ma5O7/XJHmZ4a6X
7UnRXzPhFUaH6qYaN1sdd6v8br9pLr3UV2RjI2EIi5RLIrxkCCkviA3PWin02nK1
nEeYtOky
-----END CERTIFICATE-----
', N'0x4f6f2f1c5c803e533f0b4ffe722884116478a8a6', N'Quản Trị Viên Homely', SYSDATETIMEOFFSET(),
    N'e2C9t2+96uhmGRreyukrqKbrSWnAHQnJw6gQg2rZvNp/YLiKOgCsAfyQTcmJZ5sB0fauUDRDnYb7V2bK3LyPk1u+MSFluRRCtCLk2Aup8GFwVHlHpFYvGhmsnbs3xbRjZehxlIL5lHfofsIgz3HUj6/OrK80MyqFaeZ+m8K8iXVJZ9CG55oyZBubJ1846zxUwuJmekkKsynKFcOx31nmrkoDHndocDSEOIdicreryyJe/+E5E5PqlLB0cJHaRmd3+AuTzDf6QTxbqODqYL+JIYunHMfUEqyqB7HNxnhtDHqbZJHJ9iAMHvbSgt8no1HBlcPvrsc5LFt3/i3hycGe/w==', N'-----BEGIN CERTIFICATE-----
MIIE2zCCAsOgAwIBAgIUfvQzjyhNioLIPZZAsWSm9sEosMgwDQYJKoZIhvcNAQEL
BQAwcDELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0ZSBQ
S0kgQXV0aG9yaXR5MR0wGwYDVQQLDBRTZWN1cml0eSBDQSBTZXJ2aWNlczEXMBUG
A1UEAwwOSG9tZWx5IFJvb3QgQ0EwHhcNMjYxMjAxMDc0MzAyWhcNMjgxMTMwMDc0
ODAyWjB9MQswCQYDVQQGEwJWTjEpMCcGA1UECgwgSG9tZWx5IFJlYWwgRXN0YXRl
IFBLSSBBdXRob3JpdHkxETAPBgNVBAsMCFJlc2lkZW50MRUwEwYDVQQFEwwwNzkw
OTkwMDAwMDIxGTAXBgNVBAMMEE5ndXnhu4VuIFbEg24gQW4wggEiMA0GCSqGSIb3
DQEBAQUAA4IBDwAwggEKAoIBAQDGHekGvyzD80uzS7XHz282y7hMP0ryOVB0XnQr
LNlYvwC0b+sr/ITpC6bn4bvcNjy7o8ne5eXAae+widgjgy5HE2x1Wj58HdiqbeiY
8AqDkOlkOJ4N87yOo+yRN9QkN7Rsq/pyAdblby4Lccu7A3+KBx3os1O+35Hn/LLp
xsVnpJqLNhjAvys6BLmMW4rmZvZBZFeKcChzvaL9RIcnIrKxlp52BPFJPGq+30xr
tC+MIqZ4Rw6EpDQHFURpPO+ETNO7sS8e5ppumoHOfzuCTSeX9SWS2LEuXFv6I2+u
NWsXyw9couFzyIhDrQlrWASXLT/m8/eWhc3XFO5a7qVGMTGJAgMBAAGjYDBeMAwG
A1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgXgMB0GA1UdDgQWBBRUm31zuVmzssHe
k3u4Cb0D0wzHyDAfBgNVHSMEGDAWgBQtFNqM5upAUywjQf1/MDsJGllsDjANBgkq
hkiG9w0BAQsFAAOCAgEACXzn7BkpiG/+1IsOibcXd6wgdc3D0mtILVhNy0n8Ahzv
CMGeQsoqZ7eVnf70tBQcdmFtRhIcZlzm94gUZjQO9lyDoS79ia1+x02rMwN8Zm94
/kXvlMCo/EZ0z4kQ8NRYORo5HZV6jd1oCFBQLgJyZvcR8JBDzbPZLo5XTyPqzGWa
ElCwVU/1s5udhzHHixqD98jmN9KoHdcq5tblz6ojGr7Ndo82PinpztIgGRkLMpSx
0KIJmeK5xCczOzbu6o0kq9ITaCQ9IYxRcOfvhFd/KxjWyoStQLHj1HAzTCeHxaTI
R7JZN/O54R7oq0cohPx+ZVeUr7Iga78GYRoE6fY9QyLoloUOtH9M9kZ3oUH4Sk4t
qfFXAGHitUuO0bTNMrI9i/tADTslNm+IeyT3qxl7Wu9SlrAVGi4mxl08v5a843yh
iASdBOIT0ZLlU5/jZ6VS+wQrWhBf3OmFMQPZ4fczNjQwnOXZQDP63AvHYN+G3X0I
+GgPPMnddyOaPh1dxhP0M3GT4if6HNpyu140/KDmKkCrDqgueNN20Es4A5uiqKhy
OJ8aBtUL86ahr5IGF2KPUoHK8dRkcJeQKk9ju2YLTWeVcnf5lSuIcG/sr5EiWdXA
sUjRcG69wP9ajfyzsCxqkXmmlPgpnwrGCMt796zHe0mPAg62u91cFEUejhEViTY=
-----END CERTIFICATE-----
', N'0x7ef4338f284d8a82c83d9640b164a6f6c128b0c8', N'Nguyễn Văn An', SYSDATETIMEOFFSET(),
    N'Homely Root CA', 1, SYSDATETIMEOFFSET()
);
DECLARE @con_a201 BIGINT = SCOPE_IDENTITY();
INSERT INTO dbo.ContractSignatureLogs (contract_id, user_id, signer_role, signer_name, signer_email, cert_serial, ca_issuer, action, contract_hash, is_valid, details) VALUES
(@con_a201, @admin_id, N'ADMIN', N'Quản Trị Viên Homely', N'bote0366@gmail.com', N'0x4f6f2f1c5c803e533f0b4ffe722884116478a8a6', N'Homely Root CA', N'ADMIN_SIGN', N'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27', 1, N'Bên A đã ký số hợp đồng HD-2026-A201.'),
(@con_a201, @user_id, N'USER', N'Nguyễn Văn An', N'user@homely.vn', N'0x7ef4338f284d8a82c83d9640b164a6f6c128b0c8', N'Homely Root CA', N'RESIDENT_SIGN', N'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27', 1, N'Bên B đã ký số hoàn tất hợp đồng HD-2026-A201.');
IF DB_ID(N'External_CA_DB') IS NOT NULL
BEGIN
    INSERT INTO [External_CA_DB].dbo.ca_signature_logs (cccd, certificate_id, contract_hash_sha256, signature_base64, client_ip, status)
    VALUES
    ('001099000001', (SELECT TOP 1 certificate_id FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '001099000001'), 'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27', 'Dfv4acZafSho1kAJ+5xNkrbkmUZacsrDc0t1aR/VHJLsE0zWyLogbV2DoPx5pEYMu6wKxC7gkU02UzrEvqjQpUm/JM8cUKv4FPPg2pKYz3CtMJaD1TfwQcdZSIxThGnED5BAJ1m++nANEKTCBG3sInuH4+D4CJmZwwTAJSe+Z5yhlZh4gILscAFrR9CGVJgDggLTKGWFD9OB7BEqmhhn+0FT0uR1fgJRuDKiLckKNd5dlW+7aA/I3uhN3noFqdjtSelPcJIb8hCVgpWBt8aP0vKvlAzcrYFIiMA/+nlav/CnEwRhVbMIbXERct/Hy4Ph5fcyI0QTDoVqqg/fyqvZqg==', '127.0.0.1', 'SUCCESS'),
    ('079099000002', (SELECT TOP 1 certificate_id FROM [External_CA_DB].dbo.ca_certificates WHERE cccd = '079099000002'), 'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27', 'e2C9t2+96uhmGRreyukrqKbrSWnAHQnJw6gQg2rZvNp/YLiKOgCsAfyQTcmJZ5sB0fauUDRDnYb7V2bK3LyPk1u+MSFluRRCtCLk2Aup8GFwVHlHpFYvGhmsnbs3xbRjZehxlIL5lHfofsIgz3HUj6/OrK80MyqFaeZ+m8K8iXVJZ9CG55oyZBubJ1846zxUwuJmekkKsynKFcOx31nmrkoDHndocDSEOIdicreryyJe/+E5E5PqlLB0cJHaRmd3+AuTzDf6QTxbqODqYL+JIYunHMfUEqyqB7HNxnhtDHqbZJHJ9iAMHvbSgt8no1HBlcPvrsc5LFt3/i3hycGe/w==', '127.0.0.1', 'SUCCESS');
END

INSERT INTO dbo.BillingCycles (billing_month, due_date, status) VALUES ('2026-12-01', '2027-01-15', N'OPEN');
DECLARE @bc_id BIGINT = SCOPE_IDENTITY();
INSERT INTO dbo.Invoices (invoice_code, room_id, registration_id, user_id, billing_cycle_id, invoice_type, status, total_amount, paid_amount, is_demo, due_date, note, created_by, paid_at)
VALUES (N'INV-2026-A201-01', @room_a201, @reg_a201, @user_id, @bc_id, N'MONTHLY', N'PAID', 6450000.00, 6450000.00, 0, '2027-01-15', N'Hóa đơn tiền phòng A201 tháng đầu (đã thanh toán)', @admin_id, SYSDATETIMEOFFSET());
DECLARE @inv_id BIGINT = SCOPE_IDENTITY();
INSERT INTO dbo.InvoiceItems (invoice_id, fee_type, description, quantity, quantity_label, unit_price, unit)
VALUES (@inv_id, N'RENT', N'Tiền thuê phòng A201 (tháng đầu)', 1.00, N'1 tháng', 6450000.00, N'tháng');
INSERT INTO dbo.PaymentAttempts (transaction_code, payment_code, user_id, invoice_id, method, total_amount, status, paid_at)
VALUES (N'HOMELYA20101', N'HOMELYA20101', @user_id, @inv_id, N'VIETQR', 6450000.00, N'SUCCESS', SYSDATETIMEOFFSET());
DECLARE @pa_id BIGINT = SCOPE_IDENTITY();
UPDATE dbo.Invoices SET paid_payment_id = @pa_id WHERE invoice_id = @inv_id;
INSERT INTO dbo.SepayTransactions (payment_id, payment_code, sepay_tx_id, transfer_amount, content, status)
VALUES (@pa_id, N'HOMELYA20101', N'SEPAY-A201-001', 6450000.00, N'HOMELYA20101 THANH TOAN TIEN PHONG A201', N'MATCHED');


INSERT INTO dbo.Services (service_code, service_name, category, service_type, billing_unit, requires_vehicle_plate, unit, description, is_metered, requires_subscription, cho_phep_chon_so_luong, max_slots, status) VALUES
(N'ELECTRICITY', N'Điện sinh hoạt', N'UTILITY', N'Fixed', N'Tháng', 0, N'kWh', N'Tính theo chỉ số công tơ hàng tháng', 1, 0, 0, NULL, N'ACTIVE'),
(N'WATER', N'Nước sinh hoạt', N'UTILITY', N'Fixed', N'Tháng', 0, N'm3', N'Tính theo đồng hồ nước hàng tháng', 1, 0, 0, NULL, N'ACTIVE'),
(N'MANAGEMENT', N'Phí quản lý & vệ sinh', N'UTILITY', N'Fixed', N'Tháng', 0, N'tháng', N'Vệ sinh hành lang, bảo vệ 24/7, thang máy', 0, 0, 0, NULL, N'ACTIVE'),
(N'PARKING_MOTO', N'Gửi xe máy', N'PARKING', N'Option', N'Tháng', 1, N'xe/tháng', N'Thẻ gửi xe máy tầng hầm B1', 0, 1, 1, 200, N'ACTIVE'),
(N'INTERNET_FIBER', N'Internet Cáp quang 150Mbps', N'UTILITY', N'Option', N'Tháng', 0, N'tháng', N'Gói Internet tốc độ cao', 0, 1, 0, 200, N'ACTIVE'),
(N'PARKING_CAR', N'Gửi xe ô tô', N'PARKING', N'Option', N'Tháng', 1, N'xe/tháng', N'Chỗ đậu xe ô tô tầng hầm B2', 0, 1, 1, 50, N'ACTIVE'),
(N'GYM_YOGA', N'Phòng Gym & Yoga', N'AMENITY', N'Option', N'Tháng', 0, N'người/tháng', N'Sử dụng phòng tập Gym & Yoga', 0, 1, 1, 100, N'ACTIVE');

INSERT INTO dbo.ServicePrices (service_id, unit_price, effective_from, created_by)
SELECT service_id,
       CASE service_code
           WHEN N'ELECTRICITY' THEN 3500.00
           WHEN N'WATER' THEN 15000.00
           WHEN N'MANAGEMENT' THEN 250000.00
           WHEN N'PARKING_MOTO' THEN 120000.00
           WHEN N'INTERNET_FIBER' THEN 220000.00
           WHEN N'PARKING_CAR' THEN 1200000.00
           ELSE 300000.00
       END,
       '2026-01-01', @admin_id
FROM dbo.Services;

INSERT INTO dbo.PricingConfigs (fee_code, fee_name, unit, unit_price, effective_from) VALUES
(N'ELECTRICITY', N'Điện sinh hoạt', N'kWh', 3500.00, '2026-01-01'),
(N'WATER', N'Nước sinh hoạt', N'm3', 15000.00, '2026-01-01'),
(N'MANAGEMENT', N'Phí quản lý & vệ sinh', N'tháng', 250000.00, '2026-01-01'),
(N'PARKING_MOTO', N'Gửi xe máy', N'xe/tháng', 120000.00, '2026-01-01');
GO
