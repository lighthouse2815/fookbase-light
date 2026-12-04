using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Common;

namespace Fookbase.Api.Modules.Profile.DTOs.Requests;

[ValidProfileBirthDate]
public sealed record UpdateUserProfileRequest(

    [Required(ErrorMessage = "Tên hiển thị là bắt buộc.")]
    [TrimmedStringLength(20, ErrorMessage = "Tên hiển thị không được vượt quá 20 ký tự.")]
    string DisplayName,

    [StringLength(500, ErrorMessage = "Giới thiệu không được vượt quá 500 ký tự.")]
    string? Bio,

    [property: JsonRequired]
    DateOnly DateOfBirth,

    [StringLength(100, ErrorMessage = "Thành phố hiện tại không được vượt quá 100 ký tự.")]
    string? CurrentCity,

    [StringLength(100, ErrorMessage = "Quê quán không được vượt quá 100 ký tự.")]
    string? Hometown = null,

    [StringLength(150, ErrorMessage = "Nơi làm việc không được vượt quá 150 ký tự.")]
    string? Workplace = null,

    [StringLength(150, ErrorMessage = "Học vấn không được vượt quá 150 ký tự.")]
    string? Education = null,

    [StringLength(2048, ErrorMessage = "Website không được vượt quá 2048 ký tự.")]
    [OptionalHttpUrl(ErrorMessage = "Website phải là địa chỉ HTTP hoặc HTTPS hợp lệ.")]
    string? Website = null);
