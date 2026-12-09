# Homely Digital Contract System — Agent Guardrails & Rules

Áp dụng bắt buộc cho mọi phiên làm việc trên dự án `Homely_DigitalContract_System` (nhánh `postgres-linux`):

## 1. Chống đọc file rác & Tiết kiệm Token
- **TUYỆT ĐỐI KHÔNG** quét, liệt kê hay đọc nội dung trong các thư mục/file sau:
  - `.git/`, `venv/`, `.venv/`, `env/`, `__pycache__/`, `*.pyc`
  - `bin/`, `obj/`, `.vs/`, `packages/`, `node_modules/`
  - `*.Designer.cs`, `*.resx`, `*.exe`, `*.dll`, `*.pdb`
  - Các file media/tài liệu nhị phân: `*.jpg`, `*.png`, `*.pdf`, `*.docx`, `*.zip`
  - Thư mục `uploads/`, `static/`
- **KHÔNG** tự ý quét toàn bộ cây thư mục gốc bằng lệnh đệ quy. Chỉ đọc trực tiếp các file code logic cần thiết.

## 2. Phạm vi chỉnh sửa (Scope Lock)
- Chỉ được phép chỉnh sửa:
  - Các file script `.sql` (`Homely/Database/Homely_Contract_DB.sql`, `Thirdparty_crs/SQL/01_External_CA_DB.sql`)
  - Code trong `Homely/Backend/`
  - Code trong `Thirdparty_crs/` (chỉ phần DB PostgreSQL và cấu hình liên quan)
  - File `.env.example` (root hoặc `Homely/Backend/.env.example`, `Thirdparty_crs/BACKEND/.env.example`)
  - Thư mục `.agent/`

## 3. Tuyệt đối không đụng Frontend
- **KHÔNG** chỉnh sửa bất kỳ file C# WinForms nào (`.cs`, `.csproj`, `.sln`).
- Nếu cần đối chiếu key JSON, chỉ đọc đúng các file DTO hoặc ApiCaller bên C# (`Homely/Frontend/Homely.Client/*/Dtos/*.cs`, `*/Api/*.cs`, `Shared/Contracts/ContractModels.cs`), bỏ qua hoàn toàn form UI và `*.Designer.cs`.

## 4. Bảo toàn JSON & API Contract
- Giữ nguyên toàn bộ URL endpoint, HTTP method, status code và **tên các trường JSON trả về** (đúng chữ hoa/thường theo C# DTO).
- Lưu ý PostgreSQL tự chuyển tên cột không ngoặc kép về chữ thường (`lowercase`), nên phải alias dạng `AS "ExactColumnName"` nếu có camelCase/PascalCase, hoặc map key trong Python để không làm lệch deserialization bên WinForms.

## 5. Giữ nguyên kiến trúc Sync/Async
- Backend dùng `psycopg2-binary` đồng bộ (thay thế `pyodbc` đồng bộ), tránh viết lại toàn bộ router sang `async/await`.

## 6. Bảo mật & Terminal
- **KHÔNG** đọc, sửa hay commit file `.env` thật.
- Đọc cấu hình PostgreSQL qua biến môi trường (`DB_HOST`, `DB_PORT`, `DB_NAME`, `DB_USER`, `DB_PASSWORD`, hoặc `DATABASE_URL`) và cập nhật `.env.example`.
- Mọi lệnh terminal (nếu cần chạy) đều phải hỏi người dùng duyệt thủ công trước khi thực thi.
