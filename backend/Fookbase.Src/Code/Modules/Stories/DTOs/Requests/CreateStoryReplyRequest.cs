using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Services;

namespace Fookbase.Api.Modules.Stories.DTOs.Requests;

public sealed record CreateStoryReplyRequest(
    [Required(ErrorMessage = "Bạn cần nhập nội dung trả lời tin.")]
    [TrimmedStringLength(MessagesService.MaximumContentLength,
        ErrorMessage = "Nội dung trả lời tin không được vượt quá {1} ký tự.")]
    string? Content);
