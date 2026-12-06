using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

public sealed record EditMessageRequest(
    [Required(ErrorMessage = "Nội dung tin nhắn là bắt buộc.")]
    [TrimmedStringLength(5_000, MinimumLength = 1, ErrorMessage = "Tin nhắn phải có từ {2} đến {1} ký tự.")]
    string Content);
