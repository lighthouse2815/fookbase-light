using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Stories.DTOs.Requests;

public sealed record CreateStoryRequest(
    [NonEmptyGuid(ErrorMessage = "Bạn cần chọn ảnh hoặc video để đăng tin.")]
    Guid MediaId,

    [TrimmedStringLength(2_200,
        ErrorMessage = "Chú thích của tin không được vượt quá {1} ký tự.")]
    string? Caption,

    [Required(ErrorMessage = "Bạn cần chọn quyền riêng tư cho tin.")]
    string? Privacy);
