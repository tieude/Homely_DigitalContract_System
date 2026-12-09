-- ==============================================================================================
-- DỰ ÁN: HỆ THỐNG QUẢN LÝ CHO THUÊ CĂN HỘ & HỢP ĐỒNG ĐIỆN TỬ HOMELY
-- PHÂN HỆ: BÊN THỨ 3 CHỨNG THỰC CHỮ KÝ SỐ ĐỘC LẬP (EXTERNAL CA - THIRDPARTY_CRS)
-- FILE: 01_External_CA_DB.sql
-- MỤC ĐÍCH: Khởi tạo toàn bộ cấu trúc CSDL External_CA_DB trên SQL Server (SSMS)
--           Lưu trữ danh tính, chứng thư số X.509, Private Key mã hóa AES-256, OTP và Audit Log.
-- ==============================================================================================

USE master;
GO

-- 1. TẠO CƠ SỞ DỮ LIỆU EXTERNAL_CA_DB (NẾU CHƯA TỒN TẠI)
IF NOT EXISTS (SELECT * FROM sys.databases WHERE name = N'External_CA_DB')
BEGIN
    CREATE DATABASE [External_CA_DB]
    COLLATE Vietnamese_CI_AS;
    PRINT N'>>> Đã tạo thành công cơ sở dữ liệu [External_CA_DB].';
END
ELSE
BEGIN
    PRINT N'>>> Cơ sở dữ liệu [External_CA_DB] đã tồn tại sẵn.';
END
GO

USE [External_CA_DB];
GO

-- 2. TẠO BẢNG [ca_identities]: Lưu trữ hồ sơ định danh cá nhân/tổ chức tại CA
IF OBJECT_ID(N'dbo.ca_identities', N'U') IS NOT NULL
BEGIN
    PRINT N'>>> Bảng [ca_identities] đã tồn tại.';
END
ELSE
BEGIN
    CREATE TABLE dbo.ca_identities (
        cccd                VARCHAR(20)     NOT NULL, -- Số CCCD định danh duy nhất (12 số)
        full_name           NVARCHAR(200)   NOT NULL, -- Họ và tên chủ thể chứng thư
        email               NVARCHAR(200)   NOT NULL, -- Email nhận mã OTP và thông báo
        phone               VARCHAR(20)     NULL,     -- Số điện thoại liên hệ
        role                VARCHAR(50)     NOT NULL, -- Vai trò trong hệ thống: 'Admin' hoặc 'Resident'
        pin_hash            VARCHAR(64)     NULL,     -- Mã băm SHA-256 của mã PIN 6 số (dùng kiểm tra bảo mật)
        status              VARCHAR(20)     NOT NULL DEFAULT 'ACTIVE', -- Trạng thái: 'ACTIVE', 'LOCKED', 'SUSPENDED'
        created_at          DATETIME2(0)    NOT NULL DEFAULT SYSUTCDATETIME(),
        updated_at          DATETIME2(0)    NOT NULL DEFAULT SYSUTCDATETIME(),

        CONSTRAINT PK_ca_identities PRIMARY KEY CLUSTERED (cccd)
    );
    PRINT N'>>> Đã tạo bảng [ca_identities] thành công.';
END
GO

-- 3. TẠO BẢNG [ca_certificates]: Lưu trữ chứng thư X.509 v3 và Private Key mã hóa AES-256
IF OBJECT_ID(N'dbo.ca_certificates', N'U') IS NOT NULL
BEGIN
    PRINT N'>>> Bảng [ca_certificates] đã tồn tại.';
END
ELSE
BEGIN
    CREATE TABLE dbo.ca_certificates (
        certificate_id              INT IDENTITY(1,1)   NOT NULL,
        cccd                        VARCHAR(20)         NOT NULL, -- Khóa ngoại tham chiếu danh tính
        serial_number               VARCHAR(100)        NOT NULL, -- Số serial chứng thư số dạng Hex
        subject_dn                  NVARCHAR(500)       NOT NULL, -- DN: CN=FullName, SERIALNUMBER=CCCD, OU=Role, ...
        issuer_dn                   NVARCHAR(500)       NOT NULL, -- DN của Root CA
        public_key_pem              VARCHAR(MAX)        NOT NULL, -- Khóa công khai RSA-2048 (PEM SubjectPublicKeyInfo)
        encrypted_private_key_pem   VARCHAR(MAX)        NOT NULL, -- Khóa bí mật PKCS#8 mã hóa AES-256 bằng mã PIN 6 số
        certificate_pem             VARCHAR(MAX)        NOT NULL, -- Chứng thư số X.509 v3 hoàn chỉnh (.crt PEM)
        not_before                  DATETIME2(0)        NOT NULL, -- Ngày bắt đầu hiệu lực
        not_after                   DATETIME2(0)        NOT NULL, -- Ngày hết hạn (hiệu lực 2 năm)
        status                      VARCHAR(20)         NOT NULL DEFAULT 'ACTIVE', -- 'ACTIVE', 'REVOKED', 'EXPIRED'
        revoked_at                  DATETIME2(0)        NULL,     -- Thời điểm thu hồi chứng thư (nếu có)
        revocation_reason           NVARCHAR(255)       NULL,     -- Lý do thu hồi chứng thư
        created_at                  DATETIME2(0)        NOT NULL DEFAULT SYSUTCDATETIME(),

        CONSTRAINT PK_ca_certificates PRIMARY KEY CLUSTERED (certificate_id),
        CONSTRAINT UQ_ca_certificates_serial UNIQUE (serial_number),
        CONSTRAINT FK_ca_certificates_identities FOREIGN KEY (cccd) 
            REFERENCES dbo.ca_identities (cccd) ON UPDATE CASCADE
    );
    CREATE NONCLUSTERED INDEX IX_ca_certificates_cccd ON dbo.ca_certificates (cccd, status);
    PRINT N'>>> Đã tạo bảng [ca_certificates] thành công.';
END
GO

-- 4. TẠO BẢNG [ca_otps]: Lưu trữ mã xác thực OTP đa nhân tố phục vụ Đăng ký cert và Ký hợp đồng
IF OBJECT_ID(N'dbo.ca_otps', N'U') IS NOT NULL
BEGIN
    PRINT N'>>> Bảng [ca_otps] đã tồn tại.';
END
ELSE
BEGIN
    CREATE TABLE dbo.ca_otps (
        otp_id                  INT IDENTITY(1,1)   NOT NULL,
        cccd                    VARCHAR(20)         NOT NULL, -- CCCD người nhận OTP
        otp_code                VARCHAR(6)          NOT NULL, -- Mã OTP gồm 6 chữ số ngẫu nhiên
        purpose                 VARCHAR(20)         NOT NULL, -- Mục đích: 'REGISTER' (cấp chứng thư) hoặc 'SIGN' (ký số)
        contract_hash_sha256    VARCHAR(64)         NULL,     -- Bắt buộc khi purpose='SIGN' để gắn chặt OTP với hợp đồng
        email_sent_to           NVARCHAR(200)       NOT NULL, -- Email gửi mã đến
        is_used                 BIT                 NOT NULL DEFAULT 0, -- 0: Chưa dùng, 1: Đã dùng
        expires_at              DATETIME2(0)        NOT NULL, -- Hết hạn sau 60 giây kể từ khi sinh mã
        created_at              DATETIME2(0)        NOT NULL DEFAULT SYSUTCDATETIME(),
        used_at                 DATETIME2(0)        NULL,     -- Thời điểm sử dụng

        CONSTRAINT PK_ca_otps PRIMARY KEY CLUSTERED (otp_id),
        CONSTRAINT FK_ca_otps_identities FOREIGN KEY (cccd) 
            REFERENCES dbo.ca_identities (cccd) ON UPDATE CASCADE
    );
    CREATE NONCLUSTERED INDEX IX_ca_otps_lookup ON dbo.ca_otps (cccd, purpose, otp_code, is_used, expires_at);
    PRINT N'>>> Đã tạo bảng [ca_otps] thành công.';
END
GO

-- 5. TẠO BẢNG [ca_signature_logs]: Lưu trữ lịch sử ký số từ xa bảo vệ bởi CA
IF OBJECT_ID(N'dbo.ca_signature_logs', N'U') IS NOT NULL
BEGIN
    PRINT N'>>> Bảng [ca_signature_logs] đã tồn tại.';
END
ELSE
BEGIN
    CREATE TABLE dbo.ca_signature_logs (
        signature_id            INT IDENTITY(1,1)   NOT NULL,
        cccd                    VARCHAR(20)         NOT NULL, -- CCCD người thực hiện ký số
        certificate_id          INT                 NULL,     -- Chứng thư số đã dùng để ký
        contract_hash_sha256    VARCHAR(64)         NOT NULL, -- Mã băm SHA-256 của hợp đồng được ký
        signature_base64        VARCHAR(MAX)        NOT NULL, -- Chuỗi Base64 của chữ ký số RSA-2048 PKCS#1 v1.5
        client_ip               VARCHAR(50)         NULL,     -- IP gọi ký số
        signed_at               DATETIME2(0)        NOT NULL DEFAULT SYSUTCDATETIME(),
        status                  VARCHAR(20)         NOT NULL DEFAULT 'SUCCESS', -- 'SUCCESS', 'FAILED'

        CONSTRAINT PK_ca_signature_logs PRIMARY KEY CLUSTERED (signature_id),
        CONSTRAINT FK_ca_signature_logs_cert FOREIGN KEY (certificate_id) 
            REFERENCES dbo.ca_certificates (certificate_id)
    );
    CREATE NONCLUSTERED INDEX IX_ca_sig_logs_hash ON dbo.ca_signature_logs (contract_hash_sha256, cccd);
    PRINT N'>>> Đã tạo bảng [ca_signature_logs] thành công.';
END
GO

-- 6. TẠO BẢNG [ca_audit_logs]: Lưu vết kiểm toán an ninh hệ thống CA (Audit Trail)
IF OBJECT_ID(N'dbo.ca_audit_logs', N'U') IS NOT NULL
BEGIN
    PRINT N'>>> Bảng [ca_audit_logs] đã tồn tại.';
END
ELSE
BEGIN
    CREATE TABLE dbo.ca_audit_logs (
        audit_id            INT IDENTITY(1,1)   NOT NULL,
        action              VARCHAR(100)        NOT NULL, -- 'ROOT_CA_INIT', 'SEND_OTP', 'REGISTER_CERT', 'SIGN_HASH', 'VERIFY_CONTRACT', 'REVOKE_CERT'
        performed_by        VARCHAR(50)         NULL,     -- CCCD người thao tác hoặc 'SYSTEM'
        client_ip           VARCHAR(50)         NULL,     -- Địa chỉ IP gọi API
        status              VARCHAR(20)         NOT NULL, -- 'SUCCESS', 'FAILED'
        details             NVARCHAR(MAX)       NULL,     -- Dữ liệu JSON mô tả chi tiết ngữ cảnh thao tác
        created_at          DATETIME2(0)        NOT NULL DEFAULT SYSUTCDATETIME(),

        CONSTRAINT PK_ca_audit_logs PRIMARY KEY CLUSTERED (audit_id)
    );
    CREATE NONCLUSTERED INDEX IX_ca_audit_logs_action ON dbo.ca_audit_logs (action, created_at);
    PRINT N'>>> Đã tạo bảng [ca_audit_logs] thành công.';
END
GO

-- ==============================================================================================
-- 7. CHÈN DỮ LIỆU MẪU ĐỂ TEST NHANH HỆ THỐNG
-- ==============================================================================================
-- Thêm 2 tài khoản định danh mẫu: 1 Quản trị viên (Admin) và 1 Cư dân (Resident)
-- Mã PIN mặc định là 123456 -> SHA-256: 8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92

IF EXISTS (SELECT 1 FROM dbo.ca_identities WHERE cccd = '001099000001')
BEGIN
    UPDATE dbo.ca_identities
    SET full_name = N'Trần Quản Trị',
        email = N'dongtrithien42@gmail.com',
        phone = '0901112233',
        role = 'Admin',
        pin_hash = '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92',
        status = 'ACTIVE',
        updated_at = SYSUTCDATETIME()
    WHERE cccd = '001099000001';
    PRINT N'>>> Đã cập nhật định danh Admin: CCCD 001099000001';
END
ELSE
BEGIN
    INSERT INTO dbo.ca_identities (cccd, full_name, email, phone, role, pin_hash, status)
    VALUES (
        '001099000001',
        N'Trần Quản Trị',
        N'dongtrithien42@gmail.com',
        '0901112233',
        'Admin',
        '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92',
        'ACTIVE'
    );
    PRINT N'>>> Đã thêm tài khoản mẫu Quản Trị Viên (Admin): CCCD 001099000001';
END
GO

DELETE FROM dbo.ca_signature_logs WHERE cccd = '001099000001';
DELETE FROM dbo.ca_certificates WHERE cccd = '001099000001';
INSERT INTO dbo.ca_certificates (
    cccd, serial_number, subject_dn, issuer_dn, public_key_pem,
    encrypted_private_key_pem, certificate_pem, not_before, not_after, status
)
VALUES (
    '001099000001',
    '0x31bcc626f4144527a05be53d4ab14de72cee59d4',
    N'CN=Trần Quản Trị,2.5.4.5=001099000001,OU=Admin,O=Homely Real Estate PKI Authority,C=VN',
    N'CN=Homely Root CA,OU=Security CA Services,O=Homely Real Estate PKI Authority,C=VN',
    '-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAwan0QkohT/4JI3BRBKcK
PA0hDjL4lIJRJigOHLxd7QoR2IRpbHRn59JFNEDvd8p5avbgcufZuxQF47hgjmtX
vhrs/lukHnJaH4dZsWR0iIvb2JD5jUHdtSrGo9dYsOTNGEPNzeddywlGcB0/Qz/B
yu2mmYfpAqIEjkLVcr7/EQgQxXffD5seajyZvNnVtnSz7JmRHCec3kzpC4eK/vH7
29LH2r/wok/+wdQg2ukIcv8ppHSBtsHPMcJl3366VQZmeesHsFz+zkdx+GYfh8NO
KKRJ8dIATuaSXNSxX2ieoS1ZSMsgUVSzLi0y+km4SiQF1U0JmuNrAOaGVEXVBwqU
QwIDAQAB
-----END PUBLIC KEY-----
',
    '-----BEGIN ENCRYPTED PRIVATE KEY-----
MIIFNTBfBgkqhkiG9w0BBQ0wUjAxBgkqhkiG9w0BBQwwJAQQCX0IqFKk1Ueias7g
50aO7QICCAAwDAYIKoZIhvcNAgkFADAdBglghkgBZQMEASoEEP5+aq7BikFMOCbK
QAsDXIgEggTQfw+M6QN27twi9U0PE4wEn200+bc05Rx8BX0acqeegLVrflDu9j7U
EjTxcXaLO5HqeeFx1yZkMqF2UpM6P6fqA1FZBn9WeytUOhoSfUlK0l7UeWt5l9y5
TQpi98SjnmwHPoh7FizFuEI6vPVu3c2i1Xbu+bAh9iWpTC6VJw769VQJFppjodHQ
6EUDQ+N31r6VdgjGtOLR/OaNGeAXgSUy3N2FUizgN86QGNuqud00QBmYUrCSyx7t
WyJu6KY19dskAH0GrQGowfREUobdhjEXwYz8W+9prW3eM90zPqv7HWJ4s3f6XoOS
MnNRAYDCVSQdLGtOPIJUXYPw2VT2MUjlRPNBFWmeJxE5UckiMZcUeqFXJWFj31J8
0FOMFwJ2HJIvaEDXdt6xigacifUzwK5eyTFvqDJGUDexnfljmGuZWTOpXltp4wV9
9eiN5KG57R5ZQacaj4dzVA/BCali3CFwqOl8lNWSBb0eCwrosCgp7tBjgvwmzPXW
zCaLLaGTxqoShDzKClug24SRqIONrtBaOXcd8f3EfpSun1QSCbBSdwEzcz4W9u3e
NyEggsd0XCzcJfGM4grOfCxKirEqgWZbESCcRpc/p8cacitJwsOudrEwYhHF1/L4
PyDLdrRzck2Q52mR2bsxvYyD1oHhMoAZD2yqOBxQzrTGgCAa1FJfFh65RbP7iDYO
0iBgiBySxE253WvRoaE5/lHdMyGL3ZKj65sect/4yNmLuV0Axjcw/SZcYVhAgcFf
mThFHGxRZrqVZDmfbtWJcm+dPrrhxjlw8wk2CR36z8ASqR2yWecI1Sv5B04R+PHB
obNdgJHbulGQXx+UI5tm1jBaZ/ynaZX4rvNdhmssJ8Qa6GmJ30496LVV6pVIJq8B
1ZYA5R3i8g9mE+qSytaWwdfY2Q6NAmSlwepBzarwLxcntfLKqdH24Bx188/YsApU
HNUxcDQrI9T1uXM7TSk/vgSyjtep1SD1tfXA+aNlMkpGn8fk/pZp9sWAHGwuujzj
XOS9LPf/osj3g+I0io/54IHaqELnkWuHkRHlLk//qQ1P4mcfOzsX+FKd9YnwOW2i
prpT9Vc7zjWlohj/KcaVsrrGfK4ju89PhfvJesYwbgTxobs0CeaDwHDUJSBIpYen
GtETRGRiQwMcYqmz6FY6Tfqhs4+35AHK6qCQ3wg10dj946OGKxQogpxzA6jvtvpU
w+kNb+vM+RgszrvpWN2sNjrCa8dAJBW+pGoL8DbIO3p10sFg9dWpq9AkJzl3tVv3
lRSYnHl6x6pSMs4lKsIn8oS+QCKJIjDYolB661koIYB5CK5DbbpS42NmQF3TzZgE
p7ZCc6CiCuF2rCVVChN/mzosJSgdTlfbX6U0ynlCJDxM1UWeRno77/KtME2owqHl
brgAxG1YM7UEgonpmhLfO0NIyrkrZ0uwrTUTA1ebvzNyrE8LOX269Bj9IEXTIWne
k6DSzMf6pNklwit7SHrfhkPyASlP1HHIU/S3s6whrwILfPorRBqWcz7FSIf5g3uC
tsgcfMOrWKnJl18pF/ndvCXqUnOTjU5r8jskNFaFww8wZvy1Z6Vb3Mk1kgI+nS87
hOHYxfz9O2n0UJDOObNF5M/7d59m0LUh5r8DfuoVXt13YE5BFX5KdFM=
-----END ENCRYPTED PRIVATE KEY-----
',
    '-----BEGIN CERTIFICATE-----
MIIE2zCCAsOgAwIBAgIUMbzGJvQURSegW+U9SrFN5yzuWdQwDQYJKoZIhvcNAQEL
BQAwcDELMAkGA1UEBhMCVk4xKTAnBgNVBAoMIEhvbWVseSBSZWFsIEVzdGF0ZSBQ
S0kgQXV0aG9yaXR5MR0wGwYDVQQLDBRTZWN1cml0eSBDQSBTZXJ2aWNlczEXMBUG
A1UEAwwOSG9tZWx5IFJvb3QgQ0EwHhcNMjYxMjA2MDE1MDE3WhcNMzYxMjAzMDE1
NTE3WjB9MQswCQYDVQQGEwJWTjEpMCcGA1UECgwgSG9tZWx5IFJlYWwgRXN0YXRl
IFBLSSBBdXRob3JpdHkxDjAMBgNVBAsMBUFkbWluMRUwEwYDVQQFEwwwMDEwOTkw
MDAwMDExHDAaBgNVBAMME1Ry4bqnbiBRdeG6o24gVHLhu4swggEiMA0GCSqGSIb3
DQEBAQUAA4IBDwAwggEKAoIBAQDBqfRCSiFP/gkjcFEEpwo8DSEOMviUglEmKA4c
vF3tChHYhGlsdGfn0kU0QO93ynlq9uBy59m7FAXjuGCOa1e+Guz+W6Qeclofh1mx
ZHSIi9vYkPmNQd21Ksaj11iw5M0YQ83N513LCUZwHT9DP8HK7aaZh+kCogSOQtVy
vv8RCBDFd98Pmx5qPJm82dW2dLPsmZEcJ5zeTOkLh4r+8fvb0sfav/CiT/7B1CDa
6Qhy/ymkdIG2wc8xwmXffrpVBmZ56wewXP7OR3H4Zh+Hw04opEnx0gBO5pJc1LFf
aJ6hLVlIyyBRVLMuLTL6SbhKJAXVTQma42sA5oZURdUHCpRDAgMBAAGjYDBeMAwG
A1UdEwEB/wQCMAAwDgYDVR0PAQH/BAQDAgXgMB0GA1UdDgQWBBQHzQPuj2vhku0Z
WW3GjNKItPvHYTAfBgNVHSMEGDAWgBQtFNqM5upAUywjQf1/MDsJGllsDjANBgkq
hkiG9w0BAQsFAAOCAgEAXGFlAFc0IAIdeKO99gE9PZQ1d0vbNNvU5yTtGFyrvXai
9XOsR16X9yY6VO8WccC8Ut4JoZmsn3/G+GAK3HqTmNbuEdj/jDWDfWEA0pwWMtI2
nk5reyAPLpgD+QdgzJEm3/rDm0/Y+lINv9pnRueMRrKMxXeGQbzPGTIVBA9LeEAf
B79pT3glnjQ4377xCNv0qzOtlDF8g6wpa0yBXRKYAIPX93Vka1Dths7TWssUn2Am
t0ikd6BB3V2PfLnR52BvOtOhHYqVNB4jn1sdZyeDNe0kAcKKgNf3mupqX1AZXGCU
s8xF53LMbBanQcwdUBKl4vdmvide+49HW85HrHO9noHEnTby3++kJCqRv5iON5i7
g+8Um1UA47YpuH7yNZJIxfH6HzIKTzu5qpzXAqKyGpSuoBUbMKL8qFluIWmh+7jC
C5cjQUI1S045bSLN7JFDyEG8MzHo5Sg/JlGyfSh0uWpiW8reL3VIXVyOkZKfJlnO
ANyIpbZ3MyhhDa+RYtN1AJ7HxveRae71wh1M2JAdrhxmMPqtdT0Q9qDC8BcxBnzg
hEc3dYZA/qi0npz8jI9BNozN4+dtEe/J23ofXnMDkPSdyFkeYcnbrMSjjRYcth2j
HkKoKn+KClsfoWYiKN5W3NCd4y6VTpxG0jTOZPxOG/0T1A+tBi0auxSe/yuOURo=
-----END CERTIFICATE-----
',
    '2026-12-06 01:50:17',
    '2036-12-03 01:55:17',
    'ACTIVE'
);
PRINT N'>>> Đã nạp chứng thư số X.509 cố định cho Admin (001099000001).';
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ca_identities WHERE cccd = '079099000002')
BEGIN
    INSERT INTO dbo.ca_identities (cccd, full_name, email, phone, role, pin_hash, status)
    VALUES (
        '079099000002',
        N'Nguyễn Văn Cư Dân',
        'resident.homely@gmail.com',
        '0908889900',
        'Resident',
        '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92',
        'ACTIVE'
    );
    PRINT N'>>> Đã thêm tài khoản mẫu Cư Dân (Resident): CCCD 079099000002';
END
GO

PRINT N'==============================================================================================';
PRINT N'>>> HOÀN TẤT THIẾT LẬP CƠ SỞ DỮ LIỆU [External_CA_DB] CHO PHÂN HỆ THIRDPARTY_CRS!';
PRINT N'==============================================================================================';
