"""
=============================================================================
HOMELY THIRD-PARTY CERTIFICATE AUTHORITY (EXTERNAL CA) CONFIGURATION
=============================================================================
Tất cả cấu hình hệ thống được tập trung duy nhất tại file này.
Đánh dấu '# [CẦN ĐIỀN KHI TRIỂN KHAI]' cho các biến cần cấu hình khi đưa vào thực tế.
=============================================================================
"""

# [CẦN ĐIỀN KHI TRIỂN KHAI] 1. Tên máy chủ SQL Server (Mặc định 'localhost' hoặc 'DESKTOP-XXX\SQLEXPRESS')
DB_SERVER = "localhost"

# [CẦN ĐIỀN KHI TRIỂN KHAI] 2. Tên cơ sở dữ liệu chứng thực chữ ký số (Mặc định 'External_CA_DB')
DB_NAME = "External_CA_DB"

# [CẦN ĐIỀN KHI TRIỂN KHAI] 3. Địa chỉ Gmail gửi OTP (Để trống sẽ tự fallback in mã OTP ra Terminal để test ngay)
SMTP_EMAIL = "longfada001@gmail.com"

# [CẦN ĐIỀN KHI TRIỂN KHAI] 4. Mật khẩu ứng dụng Gmail (Google App Password 16 chữ cái, để trống nếu test qua Terminal)
SMTP_APP_PASSWORD = "mval xfbb iwaq sblq"

# [CẦN ĐIỀN KHI TRIỂN KHAI] 5. Địa chỉ IP lắng nghe ('0.0.0.0' để mở toàn mạng LAN, hoặc '127.0.0.1' chạy nội bộ)
CA_HOST = "127.0.0.1"

# [CẦN ĐIỀN KHI TRIỂN KHAI] 6. Cổng mạng lắng nghe của CA Server (Mặc định là 5050 theo đúng quy chuẩn dự án)
CA_PORT = 5050
