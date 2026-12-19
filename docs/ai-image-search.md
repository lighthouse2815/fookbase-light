# Tìm bài viết bằng ảnh trong chat AI

Trên web, mở Trợ lý AI, chọn một ảnh JPEG, PNG hoặc WebP tối đa 10 MB rồi bấm Gửi.
Có thể copy ảnh hoặc chụp màn hình vào clipboard rồi dán thẳng vào ô chat bằng
Ctrl + V (macOS: Command + V). Ảnh hiện trong phần xem trước trước khi gửi;
dán văn bản vẫn hoạt động bình thường.
Không bắt buộc nhập chữ. Lượt có ảnh luôn tìm bài bằng ảnh; nội dung chữ đi kèm
chưa được dùng để lọc kết quả. Kết quả gồm tối đa 5 bài viết có ảnh tương tự,
ảnh khớp và liên kết mở bài. Tìm ảnh không phụ thuộc caption của bài viết.

## Cấu hình và triển khai

Áp dụng migration `AddImageSearchEmbeddings` trước khi chạy API mới. Với cấu hình
`Database:ApplyMigrationsOnStartup=true`, API áp dụng migration khi khởi động.
Migration chỉ thêm ba cột nullable trên `MediaAssets`, không cần extension hay
dependency mới.

```dotenv
AiChat__Enabled=true
AiChat__Gemini__ApiKey=<gemini-api-key>
AiChat__ImageSearch__Enabled=true
AiChat__ImageSearch__Model=gemini-embedding-2
AiChat__ImageSearch__MinimumSimilarity=0.5
AiChat__ImageSearch__CandidateLimit=20
```

Tái sử dụng API key và base URL Gemini đang có. Key/base URL phải hỗ trợ model
embedding ảnh đã cấu hình. Không dùng model embedding chỉ nhận văn bản. Xem
[tài liệu embedding ảnh của Gemini](https://ai.google.dev/gemini-api/docs/embeddings#embed-images).
Model chat `AiChat__Gemini__Model` cũng phải hỗ trợ đầu vào ảnh và structured output
để kiểm tra lại ứng viên. Mỗi lượt có ứng viên phát sinh thêm một lần gọi model chat;
thời gian xử lý tăng do phải tải và đối chiếu ảnh.
Nếu môi trường triển khai đang đặt `MinimumSimilarity=0.75`, đổi thành `0.5`
để mở rộng ứng viên cho bước kiểm tra ảnh mới. Không cần lập lại chỉ mục vì model,
số chiều và cách tiền xử lý embedding giữ nguyên.

Khi AI và tìm ảnh được bật, worker tự xử lý cả ảnh bài viết cũ và ảnh mới,
tối đa 5 ảnh mỗi đợt. Nếu đợt xử lý đầy và không lỗi, worker tiếp tục đợt kế tiếp
sau 1 giây để giải phóng hàng đợi; khi hết việc hoặc gặp lỗi, kiểm tra theo chu kỳ
30 giây. Hàng đợi lớn vì vậy có thể dùng quota nhanh hơn trước. Tác vụ này phát sinh lượt gọi API
embedding. Có thể tắt riêng bằng `AiChat__ImageSearch__Enabled=false`.
Worker dùng lease trong database để hạn chế xử lý trùng khi chạy nhiều API,
thử lại sau lỗi và tiếp tục sau khi khởi động lại. Đổi model sẽ tự lập lại chỉ mục.

## Luồng xử lý và giới hạn

- Ảnh truy vấn dùng luồng upload hiện có; backend chỉ chấp nhận ảnh sẵn sàng
  thuộc tài khoản đăng nhập. Web gửi yêu cầu xóa ảnh truy vấn sau khi tìm xong;
  ảnh xem trước trong hội thoại dùng URL cục bộ của trình duyệt.
- Ảnh Cloudinary được đổi sang JPEG và giới hạn 1024 × 1024 trước khi gửi tới
  Gemini. Ảnh demo `seed-external/` dùng URL đã lưu, phải trả về JPEG hoặc PNG.
- Chỉ mục lưu vector 768 chiều đã chuẩn hóa và phiên bản model/xử lý ảnh.
  Backend so sánh cosine và giữ tối đa `CandidateLimit` ảnh (mặc định 20, giới hạn
  từ 5 đến 20). Giữ từng ảnh riêng tới khi kiểm tra trực quan, tránh bỏ mất ảnh đúng
  trong bài nhiều ảnh. `MinimumSimilarity` chỉ là ngưỡng lấy ứng viên, mặc định 0.5;
  đây không phải xác suất hai ảnh là một.
- Gemini đối chiếu trực tiếp ảnh truy vấn với ảnh ứng viên. Ưu tiên cùng ảnh gốc
  (kể cả crop, ảnh chụp màn hình, nén hoặc thêm watermark), sau đó cùng đối tượng/
  cảnh cụ thể có chi tiết đặc trưng trùng khớp. Ảnh chỉ cùng loại đồ vật, màu sắc
  hoặc chủ đề bị loại. Kết quả được gộp theo bài sau bước kiểm tra và giới hạn 5 bài.
  Khi model kiểm tra lỗi, API báo lỗi thay vì trả các ứng viên chưa được xác minh.
  Ảnh ứng viên tải lỗi bị bỏ qua và ghi log; nếu không tải được ảnh nào thì API báo lỗi.
  Tổng dữ liệu ảnh trong lượt kiểm tra bị giới hạn 14 MiB trước khi mã hóa base64;
  ảnh vượt phần dung lượng còn lại bị bỏ qua theo thứ tự điểm vector.
- Tái sử dụng quyền tìm bài hiện có cho profile, nhóm và page. Ảnh/bài đã xóa
  bị loại khỏi tìm kiếm. Chỉ thông báo còn ảnh đang lập chỉ mục trong phạm vi
  người dùng được phép tìm.
- Giai đoạn đầu đọc lần lượt vector của các ảnh được phép xem, giữ tối đa 20 ứng viên
  trong bộ nhớ. Thời gian tìm tăng theo số ảnh; khi dữ liệu lớn cần cân nhắc
  chỉ mục vector trong database. Ảnh mới chỉ xuất hiện sau khi worker xử lý xong.
- Độ tương đồng biểu thị đặc điểm hình ảnh, không đảm bảo tìm đúng bản gốc
  khi ảnh bị cắt nhiều, chỉnh sửa hoặc chụp lại. Bước kiểm tra trực quan cũng có thể
  nhầm hoặc bỏ sót; chưa có số liệu đánh giá độ chính xác trên dữ liệu dự án.

API `POST /api/ai/chat` giữ `message`, `history` và thêm `imageMediaId` tùy chọn.
Phải có tin nhắn hoặc ảnh. Khi có ảnh, response thêm `posts` với `postId`,
`snippet`, `authorName`, `imageUrl`. Chat văn bản và tìm người dùng giữ luồng cũ.
