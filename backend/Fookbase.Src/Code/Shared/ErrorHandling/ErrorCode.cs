using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Shared.ErrorHandling;

public sealed record ErrorCode(string Code, string Message, ApplicationErrorType Type)
{
    public static readonly ErrorCode VALIDATION_FAILED = new(
        nameof(VALIDATION_FAILED),
        "Dữ liệu gửi lên có lỗi. Vui lòng kiểm tra lại.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_REQUEST = new(
        nameof(INVALID_REQUEST),
        "Nội dung yêu cầu không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INTERNAL_SERVER_ERROR = new(
        nameof(INTERNAL_SERVER_ERROR),
        "Đã xảy ra lỗi trên máy chủ.",
        ApplicationErrorType.INTERNAL_SERVER_ERROR);
    public static readonly ErrorCode FORBIDDEN = new(
        nameof(FORBIDDEN),
        "Bạn không có quyền thực hiện thao tác này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode NOT_FOUND = new(
        nameof(NOT_FOUND),
        "Không tìm thấy nội dung được yêu cầu.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode METHOD_NOT_ALLOWED = new(
        nameof(METHOD_NOT_ALLOWED),
        "Phương thức HTTP này không được hỗ trợ cho yêu cầu hiện tại.",
        ApplicationErrorType.METHOD_NOT_ALLOWED);
    public static readonly ErrorCode UNSUPPORTED_MEDIA_TYPE = new(
        nameof(UNSUPPORTED_MEDIA_TYPE),
        "Định dạng nội dung của yêu cầu không được hỗ trợ.",
        ApplicationErrorType.UNSUPPORTED_MEDIA_TYPE);
    public static readonly ErrorCode RATE_LIMIT_EXCEEDED = new(
        nameof(RATE_LIMIT_EXCEEDED),
        "Bạn đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau.",
        ApplicationErrorType.TOO_MANY_REQUESTS);
    public static readonly ErrorCode HTTP_ERROR = new(
        nameof(HTTP_ERROR),
        "Không thể xử lý yêu cầu.",
        ApplicationErrorType.INTERNAL_SERVER_ERROR);
    public static readonly ErrorCode AI_CHAT_DISABLED = HTTP_ERROR with
    {
        Message = "Tính năng trò chuyện AI chưa được bật.",
        Type = ApplicationErrorType.SERVICE_UNAVAILABLE
    };
    public static readonly ErrorCode AI_CHAT_PROVIDER_NOT_CONFIGURED = HTTP_ERROR with
    {
        Message = "Chưa cấu hình nhà cung cấp AI.",
        Type = ApplicationErrorType.SERVICE_UNAVAILABLE
    };
    public static readonly ErrorCode AI_CHAT_PROVIDER_FAILED = HTTP_ERROR with
    {
        Message = "Dịch vụ AI không thể hoàn thành yêu cầu.",
        Type = ApplicationErrorType.BAD_GATEWAY
    };
    public static readonly ErrorCode AI_CHAT_PROVIDERS_UNAVAILABLE = HTTP_ERROR with
    {
        Message = "Các dịch vụ AI hiện tạm thời không khả dụng.",
        Type = ApplicationErrorType.SERVICE_UNAVAILABLE
    };
    public static readonly ErrorCode INVALID_ACCESS_TOKEN = new(
        nameof(INVALID_ACCESS_TOKEN),
        "Cần mã truy cập hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_CREDENTIALS = new(
        nameof(INVALID_CREDENTIALS),
        "Thông tin đăng nhập không hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode ACCOUNT_INACTIVE = new(
        nameof(ACCOUNT_INACTIVE),
        "Tài khoản đã bị vô hiệu hóa.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode ACCOUNT_LOCKED_OUT = new(
        nameof(ACCOUNT_LOCKED_OUT),
        "Tài khoản đang bị khóa đăng nhập. Vui lòng thử lại sau.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode ACCOUNT_MODERATION_RESTRICTED = new(
        nameof(ACCOUNT_MODERATION_RESTRICTED),
        "Tài khoản đang bị hạn chế đăng nhập do quyết định kiểm duyệt.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_PAGINATION = new(
        nameof(INVALID_PAGINATION),
        "Tham số phân trang không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode DUPLICATE_EMAIL = new(
        nameof(DUPLICATE_EMAIL),
        "Đã có tài khoản sử dụng địa chỉ email này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode DUPLICATE_USERNAME = new(
        nameof(DUPLICATE_USERNAME),
        "Đã có tài khoản sử dụng tên người dùng này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_USERNAME = new(
        nameof(INVALID_USERNAME),
        "Tên người dùng không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode USERNAME_UNCHANGED = new(
        nameof(USERNAME_UNCHANGED),
        "Tên người dùng mới phải khác tên hiện tại.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode ACCOUNT_UPDATE_CONFLICT = new(
        nameof(ACCOUNT_UPDATE_CONFLICT),
        "Thông tin tài khoản vừa thay đổi. Vui lòng thử lại.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode VERIFIED_CONTACT_REQUIRED = new(
        nameof(VERIFIED_CONTACT_REQUIRED),
        "Tài khoản cần có email hoặc số điện thoại đã xác minh để nhận mã.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode CONTACT_UNCHANGED = new(
        nameof(CONTACT_UNCHANGED),
        "Thông tin liên hệ mới phải khác thông tin hiện tại.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode CONTACT_KIND_MISMATCH = new(
        nameof(CONTACT_KIND_MISMATCH),
        "Email hoặc số điện thoại đã nhập không khớp với loại thông tin liên hệ cần thay đổi.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode UNSUPPORTED_CONTACT_KIND = new(
        nameof(UNSUPPORTED_CONTACT_KIND),
        "Chỉ hỗ trợ gửi đến email hoặc số điện thoại.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_CONTACT_CHANGE_CODE = new(
        nameof(INVALID_CONTACT_CHANGE_CODE),
        "Mã xác minh đổi thông tin liên hệ không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode GOOGLE_UNAVAILABLE = new(
        "google_unavailable",
        "Đăng nhập bằng Google hiện không khả dụng.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_GOOGLE_CLIENT = new(
        "invalid_google_client",
        "Ứng dụng này không hỗ trợ đăng nhập bằng Google.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_GOOGLE_IDENTITY = new(
        "invalid_google_identity",
        "Thông tin xác thực Google không hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_GOOGLE_COMPLETION = new(
        "invalid_google_completion",
        "Không thể hoàn tất đăng nhập bằng Google.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_MOBILE_GOOGLE_LOGIN = new(
        "invalid_mobile_google_login",
        "Yêu cầu đăng nhập bằng Google trên ứng dụng không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode GOOGLE_LINK_FAILED = new(
        "google_link_failed",
        "Không thể liên kết tài khoản Google.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode GOOGLE_REGISTRATION_CONFLICT = new(
        "google_registration_conflict",
        "Hãy bắt đầu lại với Google để tiếp tục.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_TWO_FACTOR_CHALLENGE = new(
        nameof(INVALID_TWO_FACTOR_CHALLENGE),
        "Yêu cầu xác thực hai yếu tố không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_TWO_FACTOR_CODE = new(
        nameof(INVALID_TWO_FACTOR_CODE),
        "Mã xác thực hai yếu tố không hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_REFRESH_TOKEN = new(
        nameof(INVALID_REFRESH_TOKEN),
        "Mã làm mới phiên đăng nhập không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode TWO_FACTOR_SETUP_FAILED = new(
        nameof(TWO_FACTOR_SETUP_FAILED),
        "Không thể bắt đầu thiết lập xác thực hai yếu tố.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode TWO_FACTOR_ENABLE_FAILED = new(
        nameof(TWO_FACTOR_ENABLE_FAILED),
        "Không thể bật xác thực hai yếu tố.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode TWO_FACTOR_ALREADY_ENABLED = new(
        nameof(TWO_FACTOR_ALREADY_ENABLED),
        "Xác thực hai yếu tố đã được bật.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode TWO_FACTOR_DISABLE_FAILED = new(
        nameof(TWO_FACTOR_DISABLE_FAILED),
        "Không thể tắt xác thực hai yếu tố.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode TWO_FACTOR_NOT_ENABLED = new(
        nameof(TWO_FACTOR_NOT_ENABLED),
        "Xác thực hai yếu tố chưa được bật.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode SESSION_NOT_FOUND = new(
        nameof(SESSION_NOT_FOUND),
        "Không tìm thấy phiên đăng nhập.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode EMAIL_UNAVAILABLE = new(
        nameof(EMAIL_UNAVAILABLE),
        "Dịch vụ gửi email chưa được cấu hình hoặc đang tạm ngừng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode SMS_UNAVAILABLE = new(
        nameof(SMS_UNAVAILABLE),
        "Dịch vụ gửi SMS chưa được cấu hình hoặc đang tạm ngừng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode EMAIL_DELIVERY_UNAVAILABLE = new(
        "email_delivery_unavailable",
        "Không thể gửi mã xác minh qua email.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode SMS_DELIVERY_UNAVAILABLE = new(
        "sms_delivery_unavailable",
        "Không thể gửi mã xác minh qua SMS.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode DUPLICATE_CONTACT = new(
        "duplicate_contact",
        "Email hoặc số điện thoại này đã được dùng để đăng ký tài khoản.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode REGISTRATION_CREATION_FAILED = new(
        "registration_creation_failed",
        "Không thể tạo tài khoản.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode REGISTRATION_SEND_LIMIT = new(
        "registration_send_limit",
        "Bạn đã yêu cầu quá nhiều mã xác minh. Vui lòng thử lại sau.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode REGISTRATION_RESEND_UNAVAILABLE = new(
        "registration_resend_unavailable",
        "Chưa thể gửi mã mới. Vui lòng chờ trước khi thử lại.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_REGISTRATION_CODE = new(
        "invalid_registration_code",
        "Mã xác minh không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_PASSWORD_RESET = new(
        nameof(INVALID_PASSWORD_RESET),
        "Yêu cầu đặt lại mật khẩu không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode USER_NOT_FOUND = new(
        "user_not_found",
        "The user was not found.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode PROFILE_NOT_FOUND = new(
        nameof(PROFILE_NOT_FOUND),
        "Không tìm thấy hồ sơ người dùng.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode PROFILE_BLOCKED = new(
        nameof(PROFILE_BLOCKED),
        "Bạn không thể xem hồ sơ này do có chặn giữa hai tài khoản.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode PROFILE_INACTIVE = new(
        nameof(PROFILE_INACTIVE),
        "Tài khoản này đã bị vô hiệu hóa.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode PROFILE_MINIMUM_AGE_NOT_MET = new(
        nameof(PROFILE_MINIMUM_AGE_NOT_MET),
        "Ngày sinh phải tương ứng với độ tuổi từ 13 trở lên.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_PRIVACY_SETTING = new(
        nameof(INVALID_PRIVACY_SETTING),
        "Cài đặt quyền riêng tư chứa giá trị không được hỗ trợ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PROFILE_IMAGE_NOT_READY = new(
        nameof(PROFILE_IMAGE_NOT_READY),
        "Ảnh hồ sơ chưa sẵn sàng để sử dụng.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PROFILE_IMAGE_NOT_OWNED = new(
        nameof(PROFILE_IMAGE_NOT_OWNED),
        "Bạn chỉ có thể dùng ảnh do mình tải lên cho hồ sơ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_PROFILE_MEDIA_TYPE = new(
        nameof(INVALID_PROFILE_MEDIA_TYPE),
        "Tệp dùng cho hồ sơ phải là ảnh.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode INVALID_SEARCH_QUERY = new(
        "invalid_search_query",
        "Từ khóa tìm kiếm phải có từ 2 đến 100 ký tự sau khi bỏ khoảng trắng ở hai đầu.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SEARCH_TYPE = new(
        "invalid_search_type",
        "Chọn một loại tìm kiếm hợp lệ trong các giá trị all, people, groups, pages, posts, reels hoặc events.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SEARCH_LIMIT = new(
        "invalid_search_limit",
        "Số lượng kết quả tìm kiếm không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SEARCH_CURSOR = new(
        "invalid_search_cursor",
        "Tham số phân trang tìm kiếm không hợp lệ.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode REQUEST_NOT_FOUND = new(
        "request_not_found",
        "Không tìm thấy lời mời kết bạn.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode USER_INELIGIBLE = new(
        "user_ineligible",
        "Không thể thực hiện thao tác này với tài khoản đó.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode NOTIFICATION_NOT_FOUND = new(
        "notification_not_found",
        "Không tìm thấy thông báo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode FRIENDSHIP_NOT_FOUND = new(
        "friendship_not_found",
        "Không tìm thấy quan hệ bạn bè.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode BLOCK_NOT_FOUND = new(
        "block_not_found",
        "Không tìm thấy người dùng này trong danh sách chặn.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode BLOCK_ALREADY_EXISTS = new(
        "block_already_exists",
        "Bạn đã chặn người dùng này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode FOLLOW_NOT_FOUND = new(
        "follow_not_found",
        "Bạn chưa theo dõi người dùng này.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode FOLLOW_ALREADY_EXISTS = new(
        "follow_already_exists",
        "Bạn đã theo dõi người dùng này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode ALREADY_FRIENDS = new(
        "already_friends",
        "Hai người đã là bạn bè.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode PENDING_REQUEST_EXISTS = new(
        "pending_request_exists",
        "Đã có lời mời kết bạn đang chờ phản hồi.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode RELATIONSHIP_BLOCKED = new(
        "relationship_unavailable",
        "Không thể thực hiện thao tác này vì có chặn giữa hai tài khoản.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode FRIEND_REQUEST_RESTRICTED = new(
        "friend_request_restricted",
        "Người này chỉ nhận lời mời kết bạn từ người có bạn chung.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode REQUEST_NOT_PENDING = new(
        "request_not_pending",
        "Lời mời kết bạn này không còn chờ phản hồi.",
        ApplicationErrorType.CONFLICT);

    public static readonly ErrorCode POST_NOT_FOUND = new(
        "post_not_found",
        "Không tìm thấy bài viết.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode COMMENT_NOT_FOUND = new(
        "comment_not_found",
        "Không tìm thấy bình luận.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode PARENT_COMMENT_NOT_FOUND = new(
        "parent_comment_not_found",
        "Không tìm thấy bình luận cần trả lời.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_PARENT_COMMENT = new(
        "invalid_parent_comment",
        "Bạn chỉ có thể trả lời bình luận cấp đầu tiên trong cùng bài viết.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode MEDIA_NOT_ATTACHED = new(
        "media_not_attached",
        "Tệp này không được đính kèm vào bài viết.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_POST_TYPE = new(
        "invalid_post_type",
        "Bạn cần chỉnh sửa thước phim trong mục Reels.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode PROFILE_MEDIA_POST_NOT_EDITABLE = new(
        "profile_media_post_not_editable",
        "Không thể chỉnh sửa bài viết cập nhật ảnh đại diện hoặc ảnh bìa.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_POST_PRIVACY = new(
        "invalid_post_privacy",
        "Chọn một chế độ hiển thị cho bài viết: Công khai, Bạn bè hoặc Chỉ mình tôi.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode EMPTY_POST = new(
        "empty_post",
        "Bài viết cần có nội dung hoặc tệp đính kèm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_POST_CONTENT = new(
        "invalid_post_content",
        "Nội dung bài viết không được vượt quá 10.000 ký tự.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode TOO_MANY_ATTACHMENTS = new(
        "too_many_attachments",
        "Bài viết có quá nhiều tệp đính kèm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode DUPLICATE_ATTACHMENT = new(
        "duplicate_attachment",
        "Mỗi tệp chỉ được đính kèm một lần.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_TEXT_BACKGROUND = new(
        "invalid_text_background",
        "Chọn nền được hỗ trợ cho bài viết chỉ có văn bản.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_COMMENT_CONTENT = new(
        "invalid_comment_content",
        "Bình luận phải có từ 1 đến 5.000 ký tự.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_REACTION_TYPE = new(
        "invalid_reaction_type",
        "Loại cảm xúc không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SHARE_DESTINATION = new(
        "invalid_share_destination",
        "Hãy chọn trang cá nhân, nhóm hoặc trang hợp lệ để chia sẻ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SHARE_CAPTION = new(
        "invalid_share_caption",
        "Lời nhắn khi chia sẻ không được vượt quá 10.000 ký tự.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode SHARE_DESTINATION_FORBIDDEN = new(
        "share_destination_forbidden",
        "Bạn không có quyền chia sẻ đến nơi này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_SAVED_LIMIT = new(
        "invalid_saved_limit",
        "Số bài viết đã lưu trên mỗi trang không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_SAVED_CURSOR = new(
        "invalid_saved_cursor",
        "Thông tin phân trang bài viết đã lưu không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_HASHTAG_LIMIT = new(
        "invalid_hashtag_limit",
        "Số bài viết theo hashtag trên mỗi trang không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_HASHTAG = new(
        "invalid_hashtag",
        "Hashtag không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_HASHTAG_CURSOR = new(
        "invalid_hashtag_cursor",
        "Thông tin phân trang bài viết theo hashtag không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode GROUP_MEMBERSHIP_REQUIRED = new(
        "group_membership_required",
        "Chỉ thành viên đang hoạt động mới có thể đăng bài trong nhóm.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode PAGE_POST_FORBIDDEN = new(
        "page_post_forbidden",
        "Chỉ chủ trang, quản trị viên và biên tập viên mới có thể đăng bài trên trang.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode MEDIA_UNAVAILABLE = new(
        "media_unavailable",
        "Không thể truy cập tệp đính kèm.",
        ApplicationErrorType.NOT_FOUND);

    public static readonly ErrorCode MEDIA_NOT_FOUND = new(
        "media_not_found",
        "Không tìm thấy tệp đa phương tiện.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode MEDIA_FORBIDDEN = new(
        "media_forbidden",
        "Chỉ chủ sở hữu mới có quyền truy cập tệp này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode MEDIA_UPLOAD_CANNOT_COMPLETE = new(
        "invalid_media_status",
        "Không thể hoàn tất lượt tải lên ở trạng thái hiện tại.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MEDIA_NOT_READY_TO_DELETE = MEDIA_UPLOAD_CANNOT_COMPLETE with
    {
        Message = "Chỉ có thể xóa tệp đã xử lý xong."
    };
    public static readonly ErrorCode MEDIA_UPLOAD_EXPIRED = new(
        "upload_expired",
        "Yêu cầu tải tệp lên đã hết hạn.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MEDIA_UPLOAD_OBJECT_MISSING = new(
        "upload_object_missing",
        "Không tìm thấy tệp đã tải lên.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MEDIA_UPLOAD_SIZE_MISMATCH = new(
        "uploaded_size_mismatch",
        "Dung lượng tệp tải lên không khớp với dung lượng đã khai báo.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode MEDIA_UPLOAD_FORMAT_MISMATCH = new(
        "invalid_file_signature",
        "Định dạng tệp tải lên không khớp với loại tệp đã khai báo.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode MEDIA_IS_REFERENCED = new(
        "media_is_referenced",
        "Không thể xóa tệp đang được sử dụng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode CLOUD_VIDEO_NOTIFICATION_RETRY = HTTP_ERROR with
    {
        Message = "Chưa thể ghi nhận kết quả xử lý video. Vui lòng thử lại.",
        Type = ApplicationErrorType.SERVICE_UNAVAILABLE
    };

    public static readonly ErrorCode REEL_NOT_FOUND = new(
        "reel_not_found",
        "Không tìm thấy Reel.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_REEL_CURSOR = new(
        "invalid_reel_cursor",
        "Tham số phân trang Reel không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_WATCH_DURATION = new(
        "invalid_watch_duration",
        "Thời gian xem không được vượt quá thời lượng của Reel.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_REEL_VIDEO = new(
        "invalid_reel_video",
        "Video phải được xử lý xong trước khi đăng Reel.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode REEL_VIDEO_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể đăng Reel bằng video do mình tải lên.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_REEL_DURATION = new(
        "invalid_reel_duration",
        "Thời lượng video Reel nằm ngoài giới hạn cho phép.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode INVALID_ATTACHMENT_MEDIA = new(
        "invalid_media",
        "Tất cả tệp đính kèm phải được tải lên và xử lý xong.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode ATTACHMENT_MEDIA_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể đính kèm tệp do mình tải lên.",
        ApplicationErrorType.FORBIDDEN);

    public static readonly ErrorCode PAGE_NOT_FOUND = new(
        "page_not_found",
        "Không tìm thấy trang.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode PAGE_FORBIDDEN = FORBIDDEN with { Message = "Bạn không có quyền quản lý trang này." };
    public static readonly ErrorCode INVALID_PAGE = new(
        "invalid_page",
        "Thông tin trang không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode RESERVED_PAGE_USERNAME = new(
        "reserved_page_username",
        "Tên người dùng này được dành riêng.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PAGE_USERNAME_TAKEN = new(
        "page_username_taken",
        "Tên người dùng của trang đã được sử dụng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_PAGE_CURSOR = new(
        "invalid_cursor",
        "Thông tin phân trang không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_PAGE_ROLE = new(
        "invalid_page_role",
        "Vai trò phải là quản trị viên, biên tập viên hoặc người kiểm duyệt.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PAGE_INVITEE_NOT_FOUND = new(
        "invitee_not_found",
        "Không tìm thấy người được mời.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode ALREADY_PAGE_MEMBER = new(
        "already_page_member",
        "Người dùng này đã là thành viên quản lý trang.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode PAGE_INVITATION_PENDING = new(
        "page_invitation_pending",
        "Người dùng này đã có lời mời quản lý trang đang chờ phản hồi.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode NEW_PAGE_OWNER_MUST_BE_MEMBER = new(
        "new_owner_must_be_member",
        "Chủ trang mới phải là thành viên quản lý trang.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PAGE_IMAGE_NOT_READY = new(
        "invalid_media",
        "Ảnh của trang phải được tải lên và xử lý xong.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode PAGE_IMAGE_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể dùng ảnh do mình tải lên cho trang.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_PAGE_MEDIA_TYPE = new(
        "invalid_page_media_type",
        "Ảnh đại diện và ảnh bìa của trang phải là tệp hình ảnh.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode CONVERSATION_NOT_FOUND = new(
        "conversation_not_found",
        "Không tìm thấy cuộc trò chuyện.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode CONVERSATION_ACCESS_DENIED = new(
        "conversation_access_denied",
        "Bạn không có quyền truy cập cuộc trò chuyện này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode CANNOT_MESSAGE_SELF = new(
        "cannot_message_self",
        "Bạn không thể tạo cuộc trò chuyện với chính mình.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode CONVERSATION_CREATION_CONFLICT = new(
        "conversation_creation_conflict",
        "Có xung đột khi tạo cuộc trò chuyện. Vui lòng thử lại.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_GROUP_PARTICIPANTS = new(
        "invalid_group_participants",
        "Danh sách thành viên được mời không được chứa người tạo nhóm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode GROUP_CONVERSATION_PARTICIPANT_NOT_FOUND = new(
        "group_participant_not_found",
        "Có người dùng trong danh sách thành viên nhóm không tồn tại.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode CONVERSATION_GROUP_SIZE_LIMIT = new(
        "group_size_limit",
        "Cuộc trò chuyện nhóm đã vượt quá giới hạn số thành viên.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_CONVERSATION_TYPE = new(
        "invalid_conversation_type",
        "Thao tác này chỉ áp dụng cho cuộc trò chuyện nhóm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode CONVERSATION_PARTICIPANT_NOT_FOUND = new(
        "participant_not_found",
        "Không tìm thấy thành viên đang tham gia cuộc trò chuyện.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_CONVERSATION_OWNERSHIP_TARGET = CONVERSATION_PARTICIPANT_NOT_FOUND with
    {
        Message = "Hãy chọn một thành viên khác đang tham gia để chuyển quyền sở hữu.",
        Type = ApplicationErrorType.VALIDATION
    };
    public static readonly ErrorCode CONVERSATION_OWNER_ROLE_PROTECTED = new(
        "owner_role_protected",
        "Hãy chuyển quyền sở hữu trước khi đổi vai trò của chủ nhóm.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode CONVERSATION_OWNER_MUST_TRANSFER = new(
        "owner_must_transfer",
        "Hãy chuyển quyền sở hữu trước khi rời cuộc trò chuyện nhóm.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MESSAGING_BLOCKED = new(
        "messaging_blocked",
        "Không thể nhắn tin vì một trong hai người đã chặn người kia.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode MESSAGE_NOT_FOUND = new(
        "message_not_found",
        "Không tìm thấy tin nhắn.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode MESSAGE_ACCESS_DENIED = new(
        "message_access_denied",
        "Bạn không có quyền truy cập tin nhắn này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_MESSAGE_REPLY = new(
        "invalid_reply",
        "Bạn chỉ có thể trả lời tin nhắn trong cùng cuộc trò chuyện.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode MESSAGE_CANNOT_BE_EDITED = new(
        "message_cannot_be_edited",
        "Bạn chỉ có thể sửa tin nhắn văn bản chưa bị xóa.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MESSAGE_MEDIA_ACCESS_DENIED = new(
        "media_access_denied",
        "Bạn không có quyền truy cập tệp đính kèm trong cuộc trò chuyện này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode MESSAGE_MEDIA_NOT_FOUND = new(
        "media_not_found",
        "Không tìm thấy tệp đính kèm.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode GROUP_COVER_IMAGE_NOT_READY = new(
        "invalid_media",
        "Ảnh bìa nhóm phải được tải lên và xử lý xong.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode GROUP_COVER_IMAGE_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể dùng ảnh do mình tải lên làm ảnh bìa nhóm.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_GROUP_COVER_MEDIA_TYPE = new(
        "invalid_group_cover_media_type",
        "Ảnh bìa nhóm phải là tệp hình ảnh.",
        ApplicationErrorType.VALIDATION);

    public static readonly ErrorCode GROUP_NOT_FOUND = new(
        "group_not_found",
        "Không tìm thấy nhóm.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode GROUP_FORBIDDEN = new(
        "group_forbidden",
        "Bạn không có quyền thực hiện thao tác này trong nhóm.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode ALREADY_GROUP_MEMBER = new(
        "already_group_member",
        "Người dùng này đã là thành viên của nhóm.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode PENDING_GROUP_JOIN_REQUEST = new(
        "pending_group_join_request",
        "Đã có yêu cầu tham gia nhóm đang chờ duyệt.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode GROUP_OWNER_CANNOT_LEAVE = new(
        "owner_cannot_leave",
        "Hãy chuyển quyền sở hữu hoặc xóa nhóm trước khi rời nhóm.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode GROUP_OWNER_CANNOT_DEMOTE = new(
        "owner_cannot_demote",
        "Hãy chuyển quyền sở hữu trước khi đổi vai trò của chủ nhóm.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode USE_GROUP_LEAVE = new(
        "use_group_leave",
        "Hãy dùng chức năng Rời nhóm để rời khỏi nhóm này.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_GROUP_INVITEE = new(
        "invalid_group_invitee",
        "Bạn không thể tự mời mình vào nhóm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode GROUP_INVITEE_NOT_FOUND = new(
        "group_invitee_not_found",
        "Không tìm thấy người được mời.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode PENDING_GROUP_INVITE = new(
        "pending_group_invite",
        "Đã có lời mời tham gia nhóm đang chờ phản hồi.",
        ApplicationErrorType.CONFLICT);

    public static readonly ErrorCode ADMIN_ACTION_FORBIDDEN = new(
        "admin_action_forbidden",
        "Bạn không có quyền thực hiện thao tác quản trị này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode USER_UPDATE_FAILED = new(
        "user_update_failed",
        "Không thể cập nhật trạng thái tài khoản.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode REPORT_TARGET_NOT_FOUND = new(
        "report_target_not_found",
        "Không tìm thấy đối tượng báo cáo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode REPORT_POST_NOT_FOUND = REPORT_TARGET_NOT_FOUND with
    {
        Message = "Không tìm thấy bài viết."
    };
    public static readonly ErrorCode CANNOT_REPORT_OWN_CONTENT = VALIDATION_FAILED with
    {
        Message = "Bạn không thể báo cáo tài khoản hoặc nội dung của chính mình."
    };
    public static readonly ErrorCode ALREADY_REPORTED = new(
        "already_reported",
        "Bạn đã báo cáo nội dung này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode REPORT_NOT_FOUND = new(
        "report_not_found",
        "Không tìm thấy báo cáo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_COMMUNITY_REPORT = new(
        "invalid_community_report",
        "Chỉ có thể áp dụng hạn chế từ báo cáo về trang hoặc nhóm.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode REPORT_ALREADY_CLOSED = new(
        "report_already_closed",
        "Báo cáo này đã được đóng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MODERATION_REASON_REQUIRED = new(
        "moderation_reason_required",
        "Lý do kiểm duyệt là bắt buộc.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode COMMUNITY_RESTRICTION_CONFLICT = new(
        "community_restriction_conflict",
        "Trạng thái kiểm duyệt đã thay đổi. Vui lòng tải lại và thử lại.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode MODERATION_TARGET_NOT_FOUND = new(
        "moderation_target_not_found",
        "Không tìm thấy đối tượng bị báo cáo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode MODERATION_REPORT_NOT_FOUND = MODERATION_TARGET_NOT_FOUND with
    {
        Message = "Không tìm thấy báo cáo."
    };
    public static readonly ErrorCode MODERATION_USER_NOT_FOUND = MODERATION_TARGET_NOT_FOUND with
    {
        Message = "Không tìm thấy người dùng."
    };
    public static readonly ErrorCode MODERATION_VALIDATION_FAILED = new(
        "moderation_validation_failed",
        "Dữ liệu kiểm duyệt không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode MODERATION_ACTION_FORBIDDEN = new(
        "moderation_action_forbidden",
        "Bạn không có quyền thực hiện thao tác kiểm duyệt này.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode ANNOUNCEMENT_ALREADY_EXISTS = new(
        "announcement_already_exists",
        "Mã thông báo này đã được sử dụng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode AD_PROPOSAL_NOT_FOUND = new(
        "ad_proposal_not_found",
        "Không tìm thấy đề xuất quảng cáo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode AD_PROPOSAL_REVIEWED = new(
        "ad_proposal_reviewed",
        "Đề xuất này đã được xét duyệt.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode AD_PROPOSAL_EDIT_REQUIRES_APPROVAL = new(
        "ad_proposal_edit_requires_approval",
        "Chỉ có thể chỉnh sửa đề xuất đã được duyệt.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode AD_PROPOSAL_CONTENT_CHANGED = new(
        "ad_proposal_content_changed",
        "Đề xuất đã thay đổi. Hãy tải lại danh sách để xem nội dung mới.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode AD_PROPOSAL_NOT_APPROVED = new(
        "ad_proposal_not_approved",
        "Hãy duyệt đề xuất trước khi đưa lên bảng tin.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode AD_IMAGE_NOT_FOUND = new(
        "media_not_found",
        "Không tìm thấy ảnh quảng cáo.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_AD_USER = new(
        "invalid_ad_user",
        "Không tìm thấy tài khoản được liên kết với quảng cáo.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_AD_IMAGE = new(
        "invalid_ad_image",
        "Ảnh quảng cáo phải được tải lên và xử lý xong.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode AD_IMAGE_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể sử dụng ảnh do mình tải lên.",
        ApplicationErrorType.FORBIDDEN);

    public static readonly ErrorCode EVENT_NOT_FOUND = new(
        "event_not_found",
        "Không tìm thấy sự kiện.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode EVENT_FORBIDDEN = new(
        "event_forbidden",
        "Bạn không có quyền thực hiện thao tác này với sự kiện.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode EVENT_PARTICIPANT_NOT_FOUND = new(
        "event_participant_not_found",
        "Không tìm thấy bản ghi tham gia sự kiện.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_EVENT = new(
        "invalid_event",
        "Thông tin sự kiện không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_EVENT_STATUS = new(
        "invalid_event_status",
        "Trạng thái sự kiện không cho phép thực hiện thao tác này.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_EVENT_COVER = new(
        "invalid_event_cover",
        "Ảnh bìa sự kiện phải là ảnh sẵn sàng sử dụng do bạn tải lên.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode EVENT_POST_FAILED = new(
        "post_failed",
        "Không thể tạo bài viết trong sự kiện.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode SELF_EVENT_INVITATION_NOT_ALLOWED = new(
        "self_invite",
        "Bạn không thể mời chính mình tham gia sự kiện.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode EVENT_INVITATION_PENDING = new(
        "event_invitation_pending",
        "Đã có lời mời tham gia sự kiện đang chờ phản hồi.",
        ApplicationErrorType.CONFLICT);

    public static readonly ErrorCode STORY_NOT_FOUND = new(
        "story_not_found",
        "Không tìm thấy tin.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_STORY_CAPTION = new(
        "invalid_story_caption",
        "Chú thích của tin không được vượt quá 2.200 ký tự.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_STORY_PRIVACY = new(
        "invalid_story_privacy",
        "Quyền riêng tư của tin phải là Công khai (public), Bạn bè (friends) hoặc Chỉ mình tôi (onlyMe).",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_STORY_MEDIA = new(
        "invalid_story_media",
        "Ảnh hoặc video dùng để đăng tin phải sẵn sàng sử dụng.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode STORY_MEDIA_NOT_OWNED = new(
        "media_not_owned",
        "Bạn chỉ có thể đăng tin bằng ảnh hoặc video do mình tải lên.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_STORY_VIDEO = new(
        "invalid_story_video",
        "Video phải được xử lý xong trước khi đăng tin.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode INVALID_STORY_DURATION = new(
        "invalid_story_duration",
        "Video đăng tin vượt quá thời lượng cho phép.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode CANNOT_REPLY_TO_OWN_STORY = new(
        "cannot_reply_to_own_story",
        "Bạn không thể trả lời tin của chính mình.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode STORY_DELETE_FORBIDDEN = new(
        "story_delete_forbidden",
        "Chỉ người đăng mới có thể xóa tin.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_STORY_ARCHIVE_CURSOR = new(
        "invalid_story_archive_cursor",
        "Tham số phân trang của kho lưu trữ tin không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_STORY_VIEWER_CURSOR = new(
        "invalid_story_viewer_cursor",
        "Tham số phân trang của danh sách người xem tin không hợp lệ.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode STORY_VIEWERS_FORBIDDEN = new(
        "story_viewers_forbidden",
        "Chỉ người đăng tin mới có thể xem danh sách người đã xem.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_STORY_REACTION = new(
        "invalid_story_reaction",
        "Cảm xúc của tin phải là Thích (like), Yêu thích (love), Haha (haha), Ngạc nhiên (wow), Buồn (sad) hoặc Phẫn nộ (angry).",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode CANNOT_REACT_TO_OWN_STORY = new(
        "cannot_react_to_own_story",
        "Bạn không thể bày tỏ cảm xúc về tin của chính mình.",
        ApplicationErrorType.FORBIDDEN);

    public static readonly ErrorCode ALBUM_NOT_FOUND = new(
        "album_not_found",
        "The album was not found.",
        ApplicationErrorType.NOT_FOUND);
    public static readonly ErrorCode INVALID_ALBUM_PRIVACY = new(
        "invalid_album_privacy",
        "Album privacy is invalid.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode INVALID_ALBUM_PAGE_LIMIT = new(
        "invalid_limit",
        "Limit must be between 1 and 100.",
        ApplicationErrorType.VALIDATION);
    public static readonly ErrorCode SYSTEM_ALBUM_RESTRICTED = new(
        "system_album_restricted",
        "System albums cannot be changed this way.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode SYSTEM_ALBUM_ADD_MEDIA_RESTRICTED = SYSTEM_ALBUM_RESTRICTED with
    {
        Message = "Photos cannot be added directly to a system album."
    };
    public static readonly ErrorCode ALBUM_MEDIA_NOT_OWNED = new(
        "media_not_owned",
        "Only your image can be added to an album.",
        ApplicationErrorType.FORBIDDEN);
    public static readonly ErrorCode INVALID_ALBUM_MEDIA = new(
        "invalid_media",
        "Only ready images can be added to an album.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode ALBUM_MEDIA_EXISTS = new(
        "album_media_exists",
        "This image is already in the album.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode CUSTOM_ALBUM_MEMBERSHIP_EXISTS = new(
        "custom_album_membership_exists",
        "An image can belong to only one custom album.",
        ApplicationErrorType.CONFLICT);
    public static readonly ErrorCode ACTIVE_PROFILE_MEDIA = new(
        "active_profile_media",
        "Change the active avatar or cover before removing it from album history.",
        ApplicationErrorType.CONFLICT);

    public static readonly ErrorCode SELF_FRIEND_REQUEST_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể gửi lời mời kết bạn cho chính mình.");
    public static readonly ErrorCode SELF_UNFRIEND_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể hủy kết bạn với chính mình.");
    public static readonly ErrorCode SELF_BLOCK_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể chặn chính mình.");
    public static readonly ErrorCode SELF_UNBLOCK_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể bỏ chặn chính mình.");
    public static readonly ErrorCode SELF_FOLLOW_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể theo dõi chính mình.");
    public static readonly ErrorCode SELF_UNFOLLOW_NOT_ALLOWED = SelfRelationshipError(
        "Bạn không thể bỏ theo dõi chính mình.");
    public static readonly ErrorCode SELF_MUTUAL_FRIENDS_NOT_ALLOWED = SelfRelationshipError(
        "Không thể xem danh sách bạn chung với chính mình.");

    private static ErrorCode SelfRelationshipError(string message) =>
        new("self_relationship_not_allowed", message, ApplicationErrorType.VALIDATION);

    public static implicit operator string(ErrorCode errorCode) => errorCode.Code;
}
