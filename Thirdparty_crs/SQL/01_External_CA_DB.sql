-- ==============================================================================================
-- DỰ ÁN: HỆ THỐNG QUẢN LÝ CHO THUÊ CĂN HỘ & HỢP ĐỒNG ĐIỆN TỬ HOMELY
-- PHÂN HỆ: BÊN THỨ 3 CHỨNG THỰC CHỮ KÝ SỐ ĐỘC LẬP (EXTERNAL CA - THIRDPARTY_CRS)
-- FILE: 01_External_CA_DB.sql
-- MỤC ĐÍCH: Khởi tạo toàn bộ cấu trúc CSDL external_ca_db trên PostgreSQL (Ubuntu/Linux)
--           Lưu trữ danh tính, chứng thư số X.509, Private Key mã hóa AES-256, OTP và Audit Log.
-- CÁCH CHẠY TRÊN UBUNTU:
--   sudo -u postgres createdb external_ca_db
--   sudo -u postgres psql -d external_ca_db -f 01_External_CA_DB.sql
-- ==============================================================================================

-- 1. TẠO BẢNG ca_identities: Lưu trữ hồ sơ định danh cá nhân/tổ chức tại CA
CREATE TABLE IF NOT EXISTS ca_identities (
    cccd                VARCHAR(20)     NOT NULL, -- Số CCCD định danh duy nhất (12 số)
    full_name           VARCHAR(200)    NOT NULL, -- Họ và tên chủ thể chứng thư
    email               VARCHAR(200)    NOT NULL, -- Email nhận mã OTP và thông báo
    phone               VARCHAR(20)     NULL,     -- Số điện thoại liên hệ
    role                VARCHAR(50)     NOT NULL, -- Vai trò trong hệ thống: 'Admin' hoặc 'Resident'
    pin_hash            VARCHAR(64)     NULL,     -- Mã băm SHA-256 của mã PIN 6 số (dùng kiểm tra bảo mật)
    status              VARCHAR(20)     NOT NULL DEFAULT 'ACTIVE', -- Trạng thái: 'ACTIVE', 'LOCKED', 'SUSPENDED'
    created_at          TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),
    updated_at          TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_ca_identities PRIMARY KEY (cccd)
);

-- 2. TẠO BẢNG ca_certificates: Lưu trữ chứng thư X.509 v3 và Private Key mã hóa AES-256
CREATE TABLE IF NOT EXISTS ca_certificates (
    certificate_id              SERIAL          NOT NULL,
    cccd                        VARCHAR(20)     NOT NULL, -- Khóa ngoại tham chiếu danh tính
    serial_number               VARCHAR(100)    NOT NULL, -- Số serial chứng thư số dạng Hex
    subject_dn                  VARCHAR(500)    NOT NULL, -- DN: CN=FullName, SERIALNUMBER=CCCD, OU=Role, ...
    issuer_dn                   VARCHAR(500)    NOT NULL, -- DN của Root CA
    public_key_pem              TEXT            NOT NULL, -- Khóa công khai RSA-2048 (PEM SubjectPublicKeyInfo)
    encrypted_private_key_pem   TEXT            NOT NULL, -- Khóa bí mật PKCS#8 mã hóa AES-256 bằng mã PIN 6 số
    certificate_pem             TEXT            NOT NULL, -- Chứng thư số X.509 v3 hoàn chỉnh (.crt PEM)
    not_before                  TIMESTAMPTZ(0)  NOT NULL, -- Ngày bắt đầu hiệu lực
    not_after                   TIMESTAMPTZ(0)  NOT NULL, -- Ngày hết hạn (hiệu lực 2 năm)
    status                      VARCHAR(20)     NOT NULL DEFAULT 'ACTIVE', -- 'ACTIVE', 'REVOKED', 'EXPIRED'
    revoked_at                  TIMESTAMPTZ(0)  NULL,     -- Thời điểm thu hồi chứng thư (nếu có)
    revocation_reason           VARCHAR(255)    NULL,     -- Lý do thu hồi chứng thư
    created_at                  TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_ca_certificates PRIMARY KEY (certificate_id),
    CONSTRAINT uq_ca_certificates_serial UNIQUE (serial_number),
    CONSTRAINT fk_ca_certificates_identities FOREIGN KEY (cccd)
        REFERENCES ca_identities (cccd) ON UPDATE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_ca_certificates_cccd ON ca_certificates (cccd, status);

-- 3. TẠO BẢNG ca_otps: Lưu trữ mã xác thực OTP đa nhân tố phục vụ Đăng ký cert và Ký hợp đồng
CREATE TABLE IF NOT EXISTS ca_otps (
    otp_id                  SERIAL          NOT NULL,
    cccd                    VARCHAR(20)     NOT NULL, -- CCCD người nhận OTP
    otp_code                VARCHAR(6)      NOT NULL, -- Mã OTP gồm 6 chữ số ngẫu nhiên
    purpose                 VARCHAR(20)     NOT NULL, -- Mục đích: 'REGISTER' (cấp chứng thư) hoặc 'SIGN' (ký số)
    contract_hash_sha256    VARCHAR(64)     NULL,     -- Bắt buộc khi purpose='SIGN' để gắn chặt OTP với hợp đồng
    email_sent_to           VARCHAR(200)    NOT NULL, -- Email gửi mã đến
    is_used                 BOOLEAN         NOT NULL DEFAULT FALSE, -- FALSE: Chưa dùng, TRUE: Đã dùng
    expires_at              TIMESTAMPTZ(0)  NOT NULL, -- Hết hạn sau 5 phút kể từ khi sinh mã
    created_at              TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),
    used_at                 TIMESTAMPTZ(0)  NULL,     -- Thời điểm sử dụng

    CONSTRAINT pk_ca_otps PRIMARY KEY (otp_id),
    CONSTRAINT fk_ca_otps_identities FOREIGN KEY (cccd)
        REFERENCES ca_identities (cccd) ON UPDATE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_ca_otps_lookup ON ca_otps (cccd, purpose, otp_code, is_used, expires_at);

-- 4. TẠO BẢNG ca_signature_logs: Lưu trữ lịch sử ký số từ xa bảo vệ bởi CA
CREATE TABLE IF NOT EXISTS ca_signature_logs (
    signature_id            SERIAL          NOT NULL,
    cccd                    VARCHAR(20)     NOT NULL, -- CCCD người thực hiện ký số
    certificate_id          INTEGER         NULL,     -- Chứng thư số đã dùng để ký
    contract_hash_sha256    VARCHAR(64)     NOT NULL, -- Mã băm SHA-256 của hợp đồng được ký
    signature_base64        TEXT            NOT NULL, -- Chuỗi Base64 của chữ ký số RSA-2048 PKCS#1 v1.5
    client_ip               VARCHAR(50)     NULL,     -- IP gọi ký số
    signed_at               TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),
    status                  VARCHAR(20)     NOT NULL DEFAULT 'SUCCESS', -- 'SUCCESS', 'FAILED'

    CONSTRAINT pk_ca_signature_logs PRIMARY KEY (signature_id),
    CONSTRAINT fk_ca_signature_logs_cert FOREIGN KEY (certificate_id)
        REFERENCES ca_certificates (certificate_id)
);
CREATE INDEX IF NOT EXISTS ix_ca_sig_logs_hash ON ca_signature_logs (contract_hash_sha256, cccd);

-- 5. TẠO BẢNG ca_audit_logs: Lưu vết kiểm toán an ninh hệ thống CA (Audit Trail)
CREATE TABLE IF NOT EXISTS ca_audit_logs (
    audit_id            SERIAL          NOT NULL,
    action              VARCHAR(100)    NOT NULL, -- 'ROOT_CA_INIT', 'SEND_OTP', 'REGISTER_CERT', 'SIGN_HASH', 'VERIFY_CONTRACT', 'REVOKE_CERT'
    performed_by        VARCHAR(50)     NULL,     -- CCCD người thao tác hoặc 'SYSTEM'
    client_ip           VARCHAR(50)     NULL,     -- Địa chỉ IP gọi API
    status              VARCHAR(20)     NOT NULL, -- 'SUCCESS', 'FAILED'
    details             TEXT            NULL,     -- Dữ liệu JSON mô tả chi tiết ngữ cảnh thao tác
    created_at          TIMESTAMPTZ(0)  NOT NULL DEFAULT NOW(),

    CONSTRAINT pk_ca_audit_logs PRIMARY KEY (audit_id)
);
CREATE INDEX IF NOT EXISTS ix_ca_audit_logs_action ON ca_audit_logs (action, created_at);

-- ==============================================================================================
-- 6. CHÈN DỮ LIỆU MẪU ĐỂ TEST NHANH HỆ THỐNG (Mã PIN mặc định: 123456)
--    SHA-256('123456') = 8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92
-- ==============================================================================================
TRUNCATE TABLE ca_audit_logs, ca_signature_logs, ca_otps, ca_certificates, ca_identities RESTART IDENTITY CASCADE;

INSERT INTO ca_identities (cccd, full_name, email, phone, role, pin_hash, status)
VALUES
    ('001099000001', 'Quản Trị Viên Homely', 'bote0366@gmail.com', '0901112233', 'Admin', '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92', 'ACTIVE'),
    ('079099000002', 'Nguyễn Văn An', 'user@homely.vn', '0909123456', 'Resident', '8d969eef6ecad3c29a3a629280e686cf0c3f5d5a86aff3ca12020c923adc6c92', 'ACTIVE')
ON CONFLICT (cccd) DO UPDATE SET
    full_name = EXCLUDED.full_name,
    email = EXCLUDED.email,
    phone = EXCLUDED.phone,
    role = EXCLUDED.role,
    pin_hash = EXCLUDED.pin_hash,
    status = EXCLUDED.status,
    updated_at = NOW();

INSERT INTO ca_certificates (
    cccd, serial_number, subject_dn, issuer_dn, public_key_pem,
    encrypted_private_key_pem, certificate_pem, not_before, not_after, status
) VALUES (
    '001099000001',
    '0x4f6f2f1c5c803e533f0b4ffe722884116478a8a6',
    'CN=Quản Trị Viên Homely,2.5.4.5=001099000001,OU=Admin,O=Homely Real Estate PKI Authority,C=VN',
    'CN=Homely Root CA,OU=Security CA Services,O=Homely Real Estate PKI Authority,C=VN',
    '-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAuLSpv+5mABrbHbDG/gIk
//86eT+vRICdGjFgYccQ9t1pDBS1juGEIc3Ipq5Yh+AONKLUjAkNT4vJWjMRojOT
ZNK4HgRbMQM80WNBJFjSsAujKtCT1Oqef6Q6kWq1o8z540v0167PqHfuogdUffk3
40UtsyThkGI5PNYIBjlNBY77zH0v5QECetwvO0l7mw7VBkSH40g5f19wgI1hn7uI
v4K/9r5LLomWa2pAdJ/89MmS3aanueqEtuhN8ngslEqbDGN8UrboYHOMKcimcZzm
wAQNFVJXKAMdOK6A/pDDtI3nO0Rg0P738CC65JqdPT+gCzAmF0AsmTPFNhZFJZyv
jQIDAQAB
-----END PUBLIC KEY-----
',
    '-----BEGIN ENCRYPTED PRIVATE KEY-----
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
',
    '-----BEGIN CERTIFICATE-----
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
',
    '2026-12-01 07:43:02+00',
    '2028-11-30 07:48:02+00',
    'ACTIVE'
);

INSERT INTO ca_certificates (
    cccd, serial_number, subject_dn, issuer_dn, public_key_pem,
    encrypted_private_key_pem, certificate_pem, not_before, not_after, status
) VALUES (
    '079099000002',
    '0x7ef4338f284d8a82c83d9640b164a6f6c128b0c8',
    'CN=Nguyễn Văn An,2.5.4.5=079099000002,OU=Resident,O=Homely Real Estate PKI Authority,C=VN',
    'CN=Homely Root CA,OU=Security CA Services,O=Homely Real Estate PKI Authority,C=VN',
    '-----BEGIN PUBLIC KEY-----
MIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEAxh3pBr8sw/NLs0u1x89v
Nsu4TD9K8jlQdF50KyzZWL8AtG/rK/yE6Qum5+G73DY8u6PJ3uXlwGnvsInYI4Mu
RxNsdVo+fB3Yqm3omPAKg5DpZDieDfO8jqPskTfUJDe0bKv6cgHW5W8uC3HLuwN/
igcd6LNTvt+R5/yy6cbFZ6SaizYYwL8rOgS5jFuK5mb2QWRXinAoc72i/USHJyKy
sZaedgTxSTxqvt9Ma7QvjCKmeEcOhKQ0BxVEaTzvhEzTu7EvHuaabpqBzn87gk0n
l/UlktixLlxb+iNvrjVrF8sPXKLhc8iIQ60Ja1gEly0/5vP3loXN1xTuWu6lRjEx
iQIDAQAB
-----END PUBLIC KEY-----
',
    '-----BEGIN ENCRYPTED PRIVATE KEY-----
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
',
    '-----BEGIN CERTIFICATE-----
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
',
    '2026-12-01 07:43:02+00',
    '2028-11-30 07:48:02+00',
    'ACTIVE'
);

INSERT INTO ca_signature_logs (cccd, certificate_id, contract_hash_sha256, signature_base64, client_ip, status)
VALUES
(
    '001099000001',
    (SELECT certificate_id FROM ca_certificates WHERE cccd = '001099000001' ORDER BY certificate_id DESC LIMIT 1),
    'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27',
    'Dfv4acZafSho1kAJ+5xNkrbkmUZacsrDc0t1aR/VHJLsE0zWyLogbV2DoPx5pEYMu6wKxC7gkU02UzrEvqjQpUm/JM8cUKv4FPPg2pKYz3CtMJaD1TfwQcdZSIxThGnED5BAJ1m++nANEKTCBG3sInuH4+D4CJmZwwTAJSe+Z5yhlZh4gILscAFrR9CGVJgDggLTKGWFD9OB7BEqmhhn+0FT0uR1fgJRuDKiLckKNd5dlW+7aA/I3uhN3noFqdjtSelPcJIb8hCVgpWBt8aP0vKvlAzcrYFIiMA/+nlav/CnEwRhVbMIbXERct/Hy4Ph5fcyI0QTDoVqqg/fyqvZqg==',
    '127.0.0.1',
    'SUCCESS'
),
(
    '079099000002',
    (SELECT certificate_id FROM ca_certificates WHERE cccd = '079099000002' ORDER BY certificate_id DESC LIMIT 1),
    'c0810e45f1332b78ca7a50d0237105086eb744694b2bceeac6d1eea462862a27',
    'e2C9t2+96uhmGRreyukrqKbrSWnAHQnJw6gQg2rZvNp/YLiKOgCsAfyQTcmJZ5sB0fauUDRDnYb7V2bK3LyPk1u+MSFluRRCtCLk2Aup8GFwVHlHpFYvGhmsnbs3xbRjZehxlIL5lHfofsIgz3HUj6/OrK80MyqFaeZ+m8K8iXVJZ9CG55oyZBubJ1846zxUwuJmekkKsynKFcOx31nmrkoDHndocDSEOIdicreryyJe/+E5E5PqlLB0cJHaRmd3+AuTzDf6QTxbqODqYL+JIYunHMfUEqyqB7HNxnhtDHqbZJHJ9iAMHvbSgt8no1HBlcPvrsc5LFt3/i3hycGe/w==',
    '127.0.0.1',
    'SUCCESS'
);
