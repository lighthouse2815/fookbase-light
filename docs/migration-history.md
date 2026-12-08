# Lịch sử migration EF Core

`scripts/check-migrations.sh` kiểm tra timestamp của migration theo múi giờ quy ước
`Asia/Ho_Chi_Minh`. Chỉ đặt `MIGRATION_TIME_ZONE` khi quy trình tạo migration có chủ đích dùng
múi giờ khác.

Hệ thống chỉ có một nguồn migration cho runtime:

```text
backend/Fookbase.Src/Code/Persistence/Migrations/
```

`FookbaseDbContext` bắt đầu từ migration `20261208145615_InitialFookbaseBaseline`.
Migration tạo schema theo model hiện tại, cài extension `citext` và `pg_trgm`, tạo
bảy index tìm kiếm và các trigger thống kê, rồi khởi tạo role `User` và `Admin`.
Nạp bộ dữ liệu demo bằng `backend/Fookbase.Src/Code/Persistence/seed-demo.sql`
sau khi áp dụng migration nếu cần dữ liệu mẫu.

## Database mới

Database local mặc định là `fookbase_db`. Nếu database này đã áp dụng migration cũ,
tạo một database mới và đặt `POSTGRES_DB` trong `.env` trỏ đến database đó. Chạy
`bash scripts/run-backend.sh` để khởi động Postgres và áp dụng migration, hoặc dùng
`dotnet ef database update` với connection string trỏ đến database mới.

## Database hiện có

Baseline tạo schema trên database trống. Với database đã áp dụng baseline ngày
06/12/2026 và migration `AddAccountContactChangeChallenges`, dùng script
`scripts/upgrade-fookbase-december-baseline.sql` để nâng cấp bản sao trước khi
chuyển API sang image mới. Script áp dụng phần còn thiếu của chuỗi migration
trong một giao dịch và ghi lại lịch sử theo baseline mới.

Trong thời gian bảo trì, dừng API cũ để ngừng ghi, sao lưu PostgreSQL bằng
`pg_dump -Fc`, rồi khôi phục bản sao bằng `pg_restore` vào một database riêng.
Chạy script bằng `psql -X -v ON_ERROR_STOP=1 -d <database-ban-sao> -f scripts/upgrade-fookbase-december-baseline.sql`.
Kiểm tra số lượng bản ghi và `/health/ready` của image mới trên bản sao trước khi
đổi database cho API production. Giữ database nguồn và bản sao lưu để phục hồi.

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
