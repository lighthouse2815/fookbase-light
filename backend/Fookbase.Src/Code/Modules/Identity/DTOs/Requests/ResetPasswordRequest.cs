using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record ResetPasswordRequest(

    [Required(ErrorMessage = "Email hoặc số điện thoại là bắt buộc.")]
    [EmailOrPhoneNumber]
    string Identifier,

    [Required(ErrorMessage = "Token đặt lại mật khẩu là bắt buộc.")]
    string Token,

    [Required(ErrorMessage = "Mật khẩu mới là bắt buộc.")]
    [MinLength(8, ErrorMessage = "Mật khẩu mới phải có ít nhất 8 ký tự.")]
    string Password,

    [Required(ErrorMessage = "Xác nhận mật khẩu là bắt buộc.")]
    [PasswordConfirmation(nameof(Password))]
    string ConfirmPassword);
