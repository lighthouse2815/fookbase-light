using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record LoginRequest(

    [Required(ErrorMessage = "Nhập tên người dùng, email hoặc số điện thoại.")]
    [LoginIdentifier]
    string? Identifier,

    [Required(ErrorMessage = "Mật khẩu là bắt buộc.")]
    string? Password
);
