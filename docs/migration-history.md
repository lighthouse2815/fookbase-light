# Lịch sử migration EF Core

`scripts/check-migrations.sh` kiểm tra timestamp của migration theo múi giờ quy ước
`Asia/Ho_Chi_Minh`. Chỉ đặt `MIGRATION_TIME_ZONE` khi quy trình tạo migration có chủ đích dùng
múi giờ khác.

Hệ thống chỉ có một nguồn migration cho runtime:

```text
backend/Fookbase.Src/Code/Persistence/Migrations/
```

`FookbaseDbContext` bắt đầu từ migration `20261130144612_InitialFookbaseBaseline`.
Migration tạo toàn bộ schema, đặt `UserProfiles.DateOfBirth` thành `NOT NULL` và tạo
extension `citext`, `pg_trgm` cùng tám index tìm kiếm.

## Database mới

Database local mặc định là `fookbase_db`. Chạy `bash scripts/run-backend.sh`
để khởi động Postgres và áp dụng migration, hoặc dùng `dotnet ef database update`
với connection string trỏ đến database mới.

## Database hiện có

Baseline yêu cầu database trống. Với database còn dữ liệu từ bộ migration cũ,
cần kế hoạch chuyển dữ liệu riêng trước khi triển khai phiên bản này.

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
