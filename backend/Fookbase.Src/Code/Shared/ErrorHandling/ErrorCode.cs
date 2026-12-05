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
    public static readonly ErrorCode INVALID_ACCESS_TOKEN = new(
        nameof(INVALID_ACCESS_TOKEN),
        "Cần mã truy cập hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
    public static readonly ErrorCode INVALID_CREDENTIALS = new(
        nameof(INVALID_CREDENTIALS),
        "Thông tin đăng nhập không hợp lệ.",
        ApplicationErrorType.UNAUTHORIZED);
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
    public static readonly ErrorCode INVALID_EXTERNAL_LOGIN = new(
        nameof(INVALID_EXTERNAL_LOGIN),
        "Không thể đăng nhập qua nhà cung cấp bên ngoài.",
        ApplicationErrorType.UNAUTHORIZED);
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
    public static readonly ErrorCode INVALID_VERIFICATION_LINK = new(
        nameof(INVALID_VERIFICATION_LINK),
        "Liên kết xác minh email không hợp lệ hoặc đã hết hạn.",
        ApplicationErrorType.VALIDATION);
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
    public static readonly ErrorCode PROFILE_BIRTH_DATE_IN_FUTURE = new(
        nameof(PROFILE_BIRTH_DATE_IN_FUTURE),
        "Ngày sinh không được nằm trong tương lai.",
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
