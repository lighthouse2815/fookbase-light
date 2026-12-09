using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Stories.DTOs.Requests;

public sealed record CreateStoryReplyRequest(
    [Required(ErrorMessage = "Bạn cần nhập nội dung trả lời tin.")]
    [TrimmedStringLength(5_000, ErrorMessage = "Nội dung trả lời tin không được vượt quá {1} ký tự.")]
    string? Content);
