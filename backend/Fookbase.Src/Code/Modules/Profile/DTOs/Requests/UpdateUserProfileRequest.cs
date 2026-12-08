using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Common;
using Nedo.AspNet.Request.Validation.Attributes.Date;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

public sealed record UpdateUserProfileRequest
{
    [Required(ErrorMessage = "Tên hiển thị là bắt buộc.")]
    [TrimmedStringLength(50, ErrorMessage = "Tên hiển thị không được vượt quá {1} ký tự.")]
    public string DisplayName { get; init; } = string.Empty;

    [StringLength(500, ErrorMessage = "Giới thiệu không được vượt quá 500 ký tự.")]
    public string? Bio { get; init; }

    [Required(ErrorMessage = "Ngày sinh là bắt buộc.")]
    [MinAge(13)]
    public DateOnly? DateOfBirth { get; init; }

    [StringLength(100, ErrorMessage = "Thành phố hiện tại không được vượt quá 100 ký tự.")]
    public string? CurrentCity { get; init; }

    [StringLength(100, ErrorMessage = "Quê quán không được vượt quá 100 ký tự.")]
    public string? Hometown { get; init; }

    [StringLength(150, ErrorMessage = "Nơi làm việc không được vượt quá 150 ký tự.")]
    public string? Workplace { get; init; }

    [StringLength(150, ErrorMessage = "Học vấn không được vượt quá 150 ký tự.")]
    public string? Education { get; init; }

    [StringLength(2048, ErrorMessage = "Website không được vượt quá 2048 ký tự.")]
    [OptionalHttpUrl(ErrorMessage = "Website phải là địa chỉ HTTP hoặc HTTPS hợp lệ.")]
    public string? Website { get; init; }
}
