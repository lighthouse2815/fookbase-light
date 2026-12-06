using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Common;

internal sealed class VietnameseIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() =>
        Describe(nameof(DefaultError), "Không thể xử lý yêu cầu tài khoản.");

    public override IdentityError ConcurrencyFailure() =>
        Describe(nameof(ConcurrencyFailure), "Thông tin tài khoản vừa được thay đổi. Vui lòng tải lại và thử lại.");

    public override IdentityError PasswordMismatch() =>
        Describe(nameof(PasswordMismatch), "Mật khẩu hiện tại không đúng.");

    public override IdentityError InvalidToken() =>
        Describe(nameof(InvalidToken), "Mã xác thực không hợp lệ.");

    public override IdentityError RecoveryCodeRedemptionFailed() =>
        Describe(nameof(RecoveryCodeRedemptionFailed), "Mã khôi phục không hợp lệ hoặc đã được sử dụng.");

    public override IdentityError LoginAlreadyAssociated() =>
        Describe(nameof(LoginAlreadyAssociated), "Thông tin đăng nhập này đã được liên kết với một tài khoản.");

    public override IdentityError InvalidUserName(string? userName) =>
        Describe(nameof(InvalidUserName), "Tên người dùng không hợp lệ.");

    public override IdentityError InvalidEmail(string? email) =>
        Describe(nameof(InvalidEmail), "Địa chỉ email không hợp lệ.");

    public override IdentityError DuplicateUserName(string userName) =>
        Describe(nameof(DuplicateUserName), "Tên người dùng này đã được sử dụng.");

    public override IdentityError DuplicateEmail(string email) =>
        Describe(nameof(DuplicateEmail), "Địa chỉ email này đã được sử dụng.");

    public override IdentityError InvalidRoleName(string? role) =>
        Describe(nameof(InvalidRoleName), "Tên vai trò không hợp lệ.");

    public override IdentityError DuplicateRoleName(string role) =>
        Describe(nameof(DuplicateRoleName), "Tên vai trò này đã được sử dụng.");

    public override IdentityError UserAlreadyHasPassword() =>
        Describe(nameof(UserAlreadyHasPassword), "Tài khoản này đã có mật khẩu.");

    public override IdentityError UserLockoutNotEnabled() =>
        Describe(nameof(UserLockoutNotEnabled), "Tài khoản này chưa bật tính năng khóa đăng nhập.");

    public override IdentityError UserAlreadyInRole(string role) =>
        Describe(nameof(UserAlreadyInRole), $"Tài khoản đã có vai trò «{role}».");

    public override IdentityError UserNotInRole(string role) =>
        Describe(nameof(UserNotInRole), $"Tài khoản chưa có vai trò «{role}».");

    public override IdentityError PasswordTooShort(int length) =>
        Describe(nameof(PasswordTooShort), $"Mật khẩu phải có ít nhất {length} ký tự.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Describe(nameof(PasswordRequiresUniqueChars), $"Mật khẩu phải có ít nhất {uniqueChars} ký tự khác nhau.");

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        Describe(nameof(PasswordRequiresNonAlphanumeric), "Mật khẩu phải có ít nhất một ký tự đặc biệt.");

    public override IdentityError PasswordRequiresDigit() =>
        Describe(nameof(PasswordRequiresDigit), "Mật khẩu phải có ít nhất một chữ số.");

    public override IdentityError PasswordRequiresLower() =>
        Describe(nameof(PasswordRequiresLower), "Mật khẩu phải có ít nhất một chữ cái viết thường.");

    public override IdentityError PasswordRequiresUpper() =>
        Describe(nameof(PasswordRequiresUpper), "Mật khẩu phải có ít nhất một chữ cái viết hoa.");

    private static IdentityError Describe(string code, string description) =>
        new() { Code = code, Description = description };
}
