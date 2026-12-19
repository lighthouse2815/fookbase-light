# Vận hành production V1

Fookbase V1 chạy một API ASP.NET Core duy nhất. Kiến trúc được hỗ trợ là:

```text
React clients → reverse proxy / HTTPS → one API → PostgreSQL + Cloudinary
                                      ↘ SignalR (single instance)
                                      ↘ Redis (HTTP output cache)
```

V1 chạy một API replica. SignalR và Zola Light presence giữ trạng thái trong tiến trình API. Redis lưu các response dùng chung và số liệu tổng hợp của bài viết. PostgreSQL lưu dữ liệu nghiệp vụ và jobs media.

## Thành phần và persistence

- `backend/Fookbase.Src/Dockerfile` là multi-stage image và chạy user non-root UID 10001.
- Compose giữ named volume cho PostgreSQL (`identity-postgres-data`) và Data Protection (`data-protection-keys`); hai volume này phải sống qua recreation container.
- API không ghi media vào filesystem container. Browser upload trực tiếp bằng Cloudinary signed form; asset dùng authenticated delivery.
- `/health/live` chỉ xác nhận process còn sống. `/health/ready` kiểm tra PostgreSQL và Cloudinary, nên chỉ endpoint này dùng để nhận traffic.
- Swagger UI và OpenAPI bật ở môi trường Development để tra cứu API.
- PostgreSQL chỉ bind vào `127.0.0.1` trên EC2. Khi cần truy cập từ máy cá nhân, dùng SSH tunnel; không mở cổng `5432` ra Internet.
- Redis chỉ nghe trong mạng Compose ở production. Cache có giới hạn bộ nhớ 32 MB và chạy trong RAM. API đọc PostgreSQL khi cache miss hoặc Redis không phản hồi.

## Chuẩn bị cấu hình

Tạo file môi trường ngoài Git từ `.env.example`. Không commit file này, dump, key ring, token hoặc credential.

Production fail fast khi thiếu database URL, JWT signing key, Cloudinary credential, key-ring Data Protection, origin CORS HTTPS rõ ràng hoặc `AllowedHosts` cụ thể. Thay toàn bộ giá trị mẫu. Thiết lập tối thiểu:

```dotenv
POSTGRES_USER=fookbase_prod
POSTGRES_PASSWORD=<secret>
POSTGRES_DB=fookbase_db
Cloudinary__CloudName=<cloud-name>
Cloudinary__ApiKey=<api-key>
Cloudinary__ApiSecret=<api-secret>
Jwt__SigningKey=<random-secret-at-least-32-characters>
AllowedHosts=api.example.com
Cors__AllowedOrigins__0=https://app.example.com
Cors__AllowedOrigins__1=https://admin.example.com
Cors__AllowedOrigins__2=https://zola-light.example.com
```

`DataProtection__KeyRingPath` được Compose đặt là `/var/fookbase/data-protection-keys`; backup volume này cùng application data. `Database__CommandTimeoutSeconds` mặc định 30 giây. Npgsql vẫn nhận `Connection Timeout` và `Maximum Pool Size` từ connection string; với một API instance, chỉ tăng pool sau khi tính rõ giới hạn connection PostgreSQL.

### Redis cache

Compose mặc định đặt `ConnectionStrings__OutputCacheRedis` thành `redis:6379`. Đặt biến này thành giá trị rỗng để API bỏ qua cache.

- OutputCache lưu response trong 30 giây cho các action có annotation trong Admin, Groups, Pages, Posts, Reels và Users. Chi tiết bài viết, trang, nhóm và hồ sơ cá nhân chỉ dùng chung response của khách. Khám phá nhóm dùng cùng response cho khách và người dùng đã đăng nhập. Các endpoint Admin vẫn kiểm tra quyền trước khi tra cache.
- Feed, Posts, Reels và Search dùng chung cache số liệu bài viết theo danh sách ID trong 15 giây. Quyền xem, reaction của người xem, trạng thái lưu bài và URL media có chữ ký được xử lý theo request.
- Sidebar quảng cáo dùng cache cấu hình trong 60 giây, kể cả khi banner tắt hoặc chưa được thiết lập. URL ảnh có chữ ký được tạo theo request.
- EF Core đổi phiên bản khóa của nhóm dữ liệu liên quan sau khi PostgreSQL commit qua API. Request đang chạy đồng thời chỉ có thể ghi vào khóa cũ. Các entry cũ tự hết hạn. Phiên bản khóa nằm trong tiến trình API theo mô hình một replica của V1.

### Kiểm tra Data Protection key ring

Cursor của feed, bài viết đã lưu và hashtag dùng chung key ring. Sau khi triển khai, có thể kiểm tra cursor vẫn đọc được qua lần tái tạo API mà không xóa volume:

```bash
# Đăng nhập và đặt ACCESS_TOKEN thành JWT hợp lệ trước khi chạy.
curl -fsS -H "Authorization: Bearer $ACCESS_TOKEN" \
  'https://api.example.com/api/feed?limit=1' > /tmp/feed-page.json
CURSOR=$(jq -r '.nextCursor' /tmp/feed-page.json)
docker compose -f compose.yml -f compose.prod.yml up -d --force-recreate --no-deps api
curl -fsS -H "Authorization: Bearer $ACCESS_TOKEN" --get \
  --data-urlencode "cursor=$CURSOR" --data 'limit=1' \
  'https://api.example.com/api/feed' >/dev/null
```

Lệnh cuối phải trả HTTP 200. Chỉ dùng cursor khác `null` để kiểm tra; feed cần có đủ bài viết để tạo trang tiếp theo. Không chạy `docker compose down -v` giữa hai request vì lệnh đó xóa key ring.

## Google OAuth

Google login chỉ bật khi có toàn bộ cấu hình server-side sau; không đưa client secret vào source code, static build hoặc biến `VITE_*`:

```dotenv
GoogleAuthentication__Enabled=true
GoogleAuthentication__ClientId=<google-oauth-client-id>
GoogleAuthentication__ClientSecret=<google-oauth-client-secret>
GoogleAuthentication__WebBaseUrl=https://app.example.com
GoogleAuthentication__ZolaLightBaseUrl=https://zola-light.example.com
# Chỉ bật sau khi callback HTTPS đã là Android App Link/iOS Universal Link được xác minh.
GoogleAuthentication__MobileCallbackUrl=https://mobile.example.com/auth/callback
GoogleAuthentication__ZolaMobileCallbackUrl=https://zola.example.com/auth/callback
```

Trong Google Cloud Console, cấu hình OAuth consent screen, xác minh domain HTTPS bạn sở hữu và khai báo chính xác Authorized redirect URI: `https://api.example.com/signin-google`. Dùng homepage, privacy policy và terms URL công khai thuộc domain đã xác minh khi Google yêu cầu. Không khai báo callback SPA trực tiếp: API sẽ kiểm tra Google claims (`sub`, `email`, `email_verified`) rồi redirect về một trong hai đích cố định `https://app.example.com/login` hoặc `https://zola-light.example.com/login` với completion code dùng một lần.

Thêm cả hai SPA vào `Cors__AllowedOrigins`; restart API sau khi inject secret. Mobile nhận completion code qua App Link/Universal Link; callback cho Fookbase Mobile và Zola Mobile phải khác nhau và trùng biến `EXPO_PUBLIC_MOBILE_CALLBACK_URL` trong từng app. Domain callback cần phục vụ `/.well-known/assetlinks.json` với application ID và SHA-256 certificate phát hành đúng. Với Zalo, Messenger và các embedded WebView tương tự, giao diện chỉ hướng người dùng mở Chrome/Safari cho Google OAuth. Đăng nhập mật khẩu vẫn hoạt động trong các WebView này.

## Zola Mobile push notification

Sau khi liên kết `frontend/zola-mobile` với EAS, tạo Android FCM và iOS APNs credentials trong EAS, rồi thêm vào file môi trường của API:

```dotenv
PushNotifications__Enabled=true
PushNotifications__ReceiptCheckIntervalMinutes=15
```

Đặt EAS project UUID ở biến build `EXPO_PUBLIC_EAS_PROJECT_ID`; đây là định danh công khai, không phải secret. API gửi qua Expo Push Service và xử lý receipt để vô hiệu token không còn hợp lệ. Remote push cần development/production build, không dùng Expo Go.

## OTP qua SMS

Đăng ký mới chấp nhận một email hoặc số di động Việt Nam. Email dùng SMTP; số điện thoại dùng Traccar SMS Gateway cloud service: cài app trên Android, bật Cloud Service và lưu Cloud Token vào secret store hoặc file môi trường ngoài Git. Backend deployed gọi cloud service; điện thoại không cần mở port trực tiếp ra Internet.

```dotenv
Sms__Enabled=true
Sms__Provider=Traccar
Sms__AccessToken=<traccar-cloud-token>
Sms__BaseUrl=https://www.traccar.org/sms/
```

Không đưa `Sms__AccessToken` vào source, image, log hay biến `VITE_*`. Khi `Sms__Enabled=false` (mặc định), API không gửi SMS và trả `sms_unavailable` cho yêu cầu dùng số điện thoại; đăng ký qua email vẫn dùng được nếu SMTP bật. Sau khi bật, gửi thử tới một số điện thoại thật thuộc nhóm vận hành. App điện thoại phải có mạng, SIM gửi được SMS và được tắt battery optimization.

Không dùng Traccar Local Service qua Internet công khai; nếu cần endpoint local, chỉ kết nối qua VPN và HTTPS proxy đáng tin cậy.

OTP gồm sáu số, hết hạn sau 10 phút, chỉ dùng một lần, có cooldown gửi lại 60 giây và tối đa năm lần gửi hoặc thử mã trong một giờ/challenge. Theo dõi phản hồi nhà cung cấp nhưng không log số điện thoại đầy đủ, OTP, mật khẩu hoặc Cloud Token.

## Chat Gemini và tìm người dùng

Chat chỉ dùng Gemini. Đặt các biến sau trong file môi trường production ngoài Git:

```dotenv
AiChat__Enabled=true
AiChat__Gemini__ApiKey=<gemini-api-key>
AiChat__Gemini__Model=gemini-3.5-flash-lite
```

Giữ API key ở backend, không đặt trong biến `VITE_*` hoặc bundle web. Khi đổi
key/model, recreate service `api` để container nhận cấu hình mới. Kiểm tra một
lệnh `generateContent` thực tế: model có thể còn xuất hiện trong metadata nhưng
không còn cho phép key hiện tại gọi sinh nội dung.

Người dùng đã đăng nhập có thể nhập “Tìm người dùng tên Nguyễn Văn An” trong
chat. Gemini trích xuất tên qua `search_users`; backend dùng chức năng Search
hiện có với tài khoản đang đăng nhập và trả tối đa 5 hồ sơ. Kết quả hồ sơ không
gửi lại cho Gemini. Tính năng này không cần migration database mới.

## Reverse proxy, HTTPS và CORS

Đặt proxy đáng tin cậy trước API, chuyển WebSocket cho `/hubs/messages` và `/hubs/notifications`, và không public PostgreSQL. Nếu proxy terminate TLS, bật forwarded headers và chỉ khai báo IP trực tiếp của proxy:

```dotenv
ForwardedHeaders__Enabled=true
ForwardedHeaders__KnownProxies__0=172.20.0.2
ForwardedHeaders__ForwardLimit=1
```

API không tin `X-Forwarded-*` khi setting này tắt hoặc proxy không nằm trong allow-list. HTTPS redirection trong API chỉ bật cùng forwarded headers, tránh redirect loop hoặc endpoint nội bộ không có TLS; proxy phải enforce HTTP→HTTPS khi forwarded headers không được bật. Production dùng explicit origins với credentials, không dùng `AllowAnyOrigin`. Proxy/front-end host có thể bổ sung CSP phù hợp với asset của React; API chỉ đặt header an toàn không phá SignalR: `nosniff`, `no-referrer`, frame deny, permissions policy và HSTS ở Production.

## Deploy

`compose.yml` khai báo PostgreSQL. `compose.prod.yml` thêm API và khởi tạo key ring cho production, với các service chạy trên mạng nội bộ Docker.

```bash
set -a; . ./.env.production; set +a
docker compose -f compose.yml -f compose.prod.yml config --quiet
bash scripts/check-migrations.sh
BACKUP_DIR=/srv/fookbase-backups bash scripts/backup-postgres.sh
docker compose -f compose.yml -f compose.prod.yml build api
```

Baseline mới áp dụng trên database trống. Với database production đang dùng bộ
migration cũ, chuẩn bị kế hoạch chuyển dữ liệu trước khi chạy deploy.
[Quy ước migration EF Core](migration-history.md#database-hiện-có)

Chạy migration một lần trước khi đổi traffic. `Database__ApplyMigrationsOnStartup=false` trong production để tránh race khi sau này có replica:

Image runtime không có EF tool; dùng SDK container hoặc deployment job có `dotnet-ef` cho migration, ví dụ:

```bash
docker run --rm --network <compose-network> \
  -e ConnectionStrings__FookbaseDatabase="$ConnectionStrings__FookbaseDatabase" \
  -v "$PWD:/workspace" -w /workspace mcr.microsoft.com/dotnet/sdk:10.0 \
  sh -lc 'dotnet tool restore && dotnet tool run dotnet-ef database update --project backend/Fookbase.Src --startup-project backend/Fookbase.Src'
```

Sau migration, start/recreate API rồi kiểm tra:

```bash
docker compose -f compose.yml -f compose.prod.yml up -d
curl --fail --show-error https://api.example.com/health/live
curl --fail --show-error https://api.example.com/health/ready
docker compose -f compose.yml -f compose.prod.yml logs --tail=200 api
```

Nếu deploy lỗi, giữ volume, rollback image/application tương thích schema hoặc khôi phục backup đã được diễn tập. Không force-push, không xóa volume như một bước rollback.

## GitHub Actions deploy tự động

CI tự động đang tạm dừng; workflow `.github/workflows/ci.yml` chỉ chạy thủ công từ tab Actions trên GitHub. Để bật lại CI tự động, khôi phục trigger `push` và `pull_request` cho workflow này.

Workflow `.github/workflows/deploy-ec2.yml` build API trên GitHub-hosted runner
khi push vào `main`. Image được đưa lên GHCR với tag theo commit và tag `main`.
Web, Admin và Zola vẫn build riêng trên Cloudflare Pages.

Trên EC2, service systemd chạy `scripts/deploy-ec2.sh` mỗi 5 phút. Script kéo
image từ GHCR, đối chiếu lịch sử migration với PostgreSQL, sao lưu trước khi áp
dụng migration mới và chờ readiness sau khi đổi image. Image cũ được giữ với
tag `fookbase-light-api:previous`. Khi đổi schema, migration cần tương thích với
image trước để có thể quay lại image mà vẫn giữ dữ liệu.

Cài service trên EC2 sau khi bản tương thích với database hiện tại đã có trên
`main`. Nếu image GHCR private, đăng nhập GHCR cho root bằng credential chỉ có
quyền đọc image qua `docker login --password-stdin`. Sau đó chạy:

```bash
sudo install -m 755 scripts/deploy-ec2.sh /usr/local/sbin/fookbase-deploy-image
sudo install -m 644 scripts/systemd/fookbase-image-deploy.{service,timer} /etc/systemd/system/
sudo systemctl daemon-reload
sudo systemctl start fookbase-image-deploy.service
sudo systemctl enable --now fookbase-image-deploy.timer
```

Nếu ổ đĩa đầy khiến runner không bắt đầu được job, dùng SSH kiểm tra `df -h /`,
`sudo docker system df` và health PostgreSQL. Có thể chạy riêng hai bước dọn cache:

```bash
sudo docker image prune --force
sudo docker buildx prune --all --force --max-used-space 1GB
curl --fail --show-error https://fookbase-light.duckdns.org/health/ready
```

Không dùng volume prune hoặc xóa dữ liệu PostgreSQL để giải phóng ổ đĩa. Sự cố ngày
04/10/2026 đã làm ổ root 19GB đầy 100%, PostgreSQL không ghi được checkpoint và
đăng nhập trả HTTP 500. Dọn image/cache đã phục hồi PostgreSQL và readiness HTTP 200.

Nếu ổ vẫn gần đầy sau lệnh giới hạn cache 1GB, kiểm tra `sudo docker buildx du`.
Khi không có build đang chạy, có thể dọn cache không được dùng trong 12 giờ qua:

```bash
sudo docker buildx prune --all --force --filter until=12h
df -h /
sudo docker system df
```

Theo [Docker Buildx](https://docs.docker.com/reference/cli/docker/buildx/prune/),
filter `until` giữ các record được dùng trong khoảng thời gian đã chọn.
Sau khi dọn, xác nhận PostgreSQL healthy, `/health/ready` trả HTTP 200 và web public
vẫn truy cập được. Không chạy lại deployment chỉ để dọn cache.

Ngày 07/10/2026, ổ root 19GiB lại đầy 100%, PostgreSQL unhealthy và API readiness
trả HTTP 503; RAM vẫn còn khoảng 1GiB khả dụng. Build cache chiếm 10,46GB.
Lệnh `--max-used-space 1GB` chỉ giải phóng khoảng 74MB và ổ vẫn dùng 99%; thêm
filter `until=12h` đã giải phóng gần 9GB cache, đưa ổ về 56% với 8,1GiB trống.
Cache còn 1,40GB đang được sử dụng. PostgreSQL tự trở lại healthy và readiness HTTP
200 mà không cần restart; giữ nguyên database, volume và image production/rollback.

## Jobs, shutdown và capacity

Cloudinary tạo MP4 và ảnh xem trước ở chế độ nền sau khi upload. Đặt `Cloudinary__VideoWebhookUrl` thành URL HTTPS công khai của API, ví dụ `https://api.example.com/api/media/cloudinary/video`. Nếu Cloudinary ký webhook bằng key khác với key gọi API, cấu hình `Cloudinary__VideoWebhookSecret` bằng secret của key ký webhook. API kiểm tra lại kết quả qua Admin API khi chủ file xem trạng thái, kể cả khi webhook đến trễ hoặc môi trường local chưa có URL công khai.

Trước khi chuyển phiên bản, hãy để worker FFmpeg xử lý xong hàng đợi. Migration chuyển các job cũ chưa hoàn tất sang `Failed` để người dùng có thể tải lại video theo luồng Cloudinary. Reel và Story video cần có `PosterUrl` để hiển thị sau khi chuyển phiên bản. Migration bỏ hai cột lưu khóa của MP4 và ảnh xem trước cũ trong `MediaAssets`.

API gọi Cloudinary trực tiếp khi người dùng xóa file và ghi `DeletedAtUtc` sau khi Cloudinary xác nhận. Migration bỏ bảng `ObjectDeletions` yêu cầu worker phiên bản cũ xử lý hết các lượt xóa còn chờ. API 1 CPU/1 GiB và PostgreSQL 2 CPU/2 GiB là mức khởi đầu để theo dõi tải thực tế.

Application logs JSON ra stdout ở Production, không ghi file log trong container. Runtime Docker phải cấu hình log rotation (ví dụ `json-file` với `max-size`/`max-file`) hoặc thu stdout. Log request gồm method/path/status/duration/request ID và UserId khi đã xác thực; không log body, token, password, key, recovery code hay connection string. Client có thể cung cấp `X-Request-Id` từ error ProblemDetails để operator tìm log.

## Quy trình migration

`scripts/check-migrations.sh` kiểm tra ID migration trùng/future-dated; thêm `CHECK_EF_MODEL=true` với connection string design-time để kiểm tra pending model changes. Luôn backup, migration một lần, start/restart một API, chờ readiness rồi smoke test.

## Đường scale được hoãn

Khi có bằng chứng cần nhiều API replica: thêm Redis SignalR backplane, chuyển presence sang shared ephemeral store, xác minh worker lease PostgreSQL đa-replica, sizing pool connection, thêm load balancer và load test. Sau đó mới cân nhắc worker process riêng, cache/CDN hoặc search infrastructure.
