# Lịch sử migration EF Core

`scripts/check-migrations.sh` kiểm tra timestamp của migration theo múi giờ quy ước
`Asia/Ho_Chi_Minh`. Chỉ đặt `MIGRATION_TIME_ZONE` khi quy trình tạo migration có chủ đích dùng
múi giờ khác.

Hệ thống chỉ có một nguồn migration cho runtime:

```text
backend/Fookbase.Src/Code/Persistence/Migrations/
```

`FookbaseDbContext` bắt đầu từ migration `20261206053221_InitialFookbaseBaseline`.
Migration tạo schema theo model hiện tại, cài extension `citext` và `pg_trgm`, tạo
bảy index tìm kiếm và các trigger thống kê, rồi khởi tạo role `User` và `Admin`.

## Database mới

Database local mặc định là `fookbase_db`. Nếu database này đã áp dụng migration cũ,
tạo một database mới và đặt `POSTGRES_DB` trong `.env` trỏ đến database đó. Chạy
`bash scripts/run-backend.sh` để khởi động Postgres và áp dụng migration, hoặc dùng
`dotnet ef database update` với connection string trỏ đến database mới.

## Database hiện có

Baseline yêu cầu database trống. Với database còn dữ liệu từ bộ migration cũ,
cần kế hoạch chuyển dữ liệu riêng trước khi triển khai phiên bản này.

### Quy trình lưu trữ cho baseline trước đây

Phần dưới áp dụng cho phiên bản có baseline `20261203053846_InitialFookbaseBaseline`.
Tiện ích nâng cấp cũ chỉ ghi lịch sử cho baseline đó. Để triển khai baseline hiện tại
trên môi trường có dữ liệu cũ, cần quy trình chuyển dữ liệu riêng.

Lấy tên database nguồn từ cấu hình của **API đang chạy**. Giá trị `POSTGRES_DB`
bên trong container PostgreSQL có thể là tên dùng khi khởi tạo volume. Sao lưu
database nguồn bằng `pg_dump -Fc` và dùng `pg_restore` để khôi phục vào một database
mới. Dùng .NET SDK 10. Đặt `ConnectionStrings__FookbaseDatabase` trỏ tới database
nguồn và nạp `Cloudinary__CloudName`, `Cloudinary__ApiKey`, `Cloudinary__ApiSecret`
của production từ cấu hình đang dùng.

```bash
dotnet run --file scripts/upgrade-postgres-baseline.cs -- fookbase_restored_baseline
```

Tiện ích chỉ nâng cấp bản sao có đúng lịch sử production tới `AddSystemAnnouncements`.
Nó giữ ID và liên kết của media, ký URL từ các Cloudinary object đã lưu, giữ media
upload thất bại ở trạng thái ẩn và chuyển lịch sử EF sang baseline sau khi thay đổi
schema thành công. Tiện ích dừng nếu media đang xử lý hoặc còn lượt xóa chờ xử lý.

Khi image mới sẵn sàng, tạm dừng timer deploy và chờ job đang chạy kết thúc.
Dừng API cũ để ngừng ghi, lấy backup mới, khôi phục vào một database riêng rồi chạy
lại tiện ích trên bản sao đó. Đặt `POSTGRES_DB` trong `.env.production` sang database
vừa nâng cấp và chạy deploy để áp dụng các migration sau baseline. Kiểm tra
`/health/ready` rồi bật lại timer. Nếu quay lại trước khi có dữ liệu ghi vào
database mới, khôi phục cả tên database và image cũ.

## Thay đổi tiếp theo

Tiếp tục tạo migration bằng EF trong cùng thư mục và namespace:

```bash
dotnet tool run dotnet-ef migrations add TenThayDoi \
  --context FookbaseDbContext --project backend/Fookbase.Src \
  --startup-project backend/Fookbase.Src \
  --output-dir Code/Persistence/Migrations \
  --namespace Fookbase.Api.Persistence.Migrations
```

Tạo migration trong cùng thư mục để EF dùng chung model snapshot.
`Down` của migration nền xóa các bảng do migration đó tạo.
