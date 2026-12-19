# Fookbase Light

Mạng xã hội dùng ASP.NET Core, PostgreSQL, Cloudinary và SignalR. Backend nằm ở
`backend/Fookbase.Src`; các client nằm trong `frontend/`.

## Cấu hình

Cần .NET SDK 10, Node.js/npm và Docker Compose. Từ thư mục gốc repository:

```bash
cp .env.example .env
```

Điền cấu hình Cloudinary trước khi chạy. SMTP, Google, push notification và AI là
các tính năng tùy chọn được cấu hình bằng biến môi trường trong `.env.example`.
Credential mẫu chỉ dùng cho development; không commit `.env` hoặc API key.

## Chạy backend

Chạy backend local từ thư mục gốc:

```bash
bash scripts/run-backend.sh
```

Script nạp `.env`, khởi động PostgreSQL và Redis bằng Docker Compose rồi chờ cả hai sẵn sàng.
Sau đó, script chạy API trên máy bằng `dotnet run` và áp dụng migration khi khởi động.
PostgreSQL và Redis mặc định nghe ở `127.0.0.1:15432` và `127.0.0.1:16379`. Có thể đổi
`POSTGRES_HOST_PORT` hoặc `REDIS_HOST_PORT` trong `.env`. API ở <http://localhost:5000>
và Swagger ở <http://localhost:5000/swagger>.

```bash
curl -fsS http://localhost:5000/health/live
curl -fsS http://localhost:5000/health/ready
docker compose logs -f postgres
```

`/health/ready` kiểm tra PostgreSQL và Cloudinary. Tài khoản quản trị cần được gán
role `Admin`; hệ thống không tự cấp quyền quản trị theo email.

## Chạy frontend

Mỗi client có package-lock riêng. Ví dụ chạy web:

```bash
cd frontend/web
npm ci
npm run dev
```

| Client | Thư mục | Local URL |
| --- | --- | --- |
| Web | `frontend/web` | <http://localhost:5173> |
| Admin | `frontend/admin` | <http://localhost:5174> |
| Zola Light | `frontend/zola-light` | <http://localhost:5175> |

Admin và Zola Light chạy bằng các lệnh tương tự trong thư mục tương ứng.
Các origin trên đã có trong `.env.example`.

App mobile cần API HTTPS và file `.env.local` riêng. Xem hướng dẫn
[Fookbase Mobile](docs/mobile-android.md) và [Zola Mobile](docs/zola-mobile.md).

## Build và kiểm tra

Từ thư mục gốc:

```bash
dotnet restore FookbaseLight.sln
dotnet build FookbaseLight.sln --no-restore

for app in web zola-light admin; do
  (cd "frontend/$app" && npm ci && npm run lint && npm run build)
done

for app in mobile zola-mobile; do
  (cd "frontend/$app" && npm ci && npm run typecheck && npm run lint)
done
```

Solution `FookbaseLight.sln` chứa project API. CI thủ công chạy build, lint và typecheck.

## Vận hành

- [Deploy, cấu hình production và xử lý sự cố EC2](docs/production-deployment.md)
- [Backup và restore PostgreSQL/media](docs/backup-restore.md)
- [Quy ước migration EF Core](docs/migration-history.md)
- [Tìm bài viết bằng ảnh trong chat AI](docs/ai-image-search.md)
