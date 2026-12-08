using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Shared.Common;
using Nedo.AspNet.Request.Validation.Attributes.Date;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record RegistrationStartRequest
{
    [Required(ErrorMessage = "Tên là bắt buộc.")]
    [TrimmedStringLength(20, ErrorMessage = "Tên không được vượt quá {1} ký tự.")]
    public string FirstName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Họ là bắt buộc.")]
    [TrimmedStringLength(20, ErrorMessage = "Họ không được vượt quá {1} ký tự.")]
    public string LastName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Ngày sinh là bắt buộc.")]
    [MinAge(13)]
    public DateOnly? DateOfBirth { get; init; }

    [Required(ErrorMessage = "Giới tính là bắt buộc.")]
    [EnumDataType(typeof(Gender), ErrorMessage = "Giới tính không hợp lệ.")]
    [JsonConverter(typeof(NullableEnumTextJsonConverter<Gender>))]
    public Gender? Gender { get; init; }

    [Required(ErrorMessage = "Email hoặc số điện thoại là bắt buộc.")]
    [EmailOrPhoneNumber]
    public string Contact { get; init; } = string.Empty;

    [Required(ErrorMessage = "Mật khẩu là bắt buộc.")]
    [MinLength(8, ErrorMessage = "Mật khẩu phải có ít nhất 8 ký tự.")]
    public string Password { get; init; } = string.Empty;
}
