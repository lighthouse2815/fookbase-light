using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Common;

namespace Fookbase.Api.Modules.Messages.DTOs.Requests;

[MessageContent(ErrorMessage = "Tin nhắn cần nội dung hoặc tệp đính kèm.")]
public sealed record SendMessageRequest(
    [TrimmedStringLength(5_000, ErrorMessage = "Tin nhắn không được vượt quá {1} ký tự.")]
    string? Content,

    [MaxLength(SendMessageRequest.MaximumAttachmentCount, ErrorMessage = "Tin nhắn chỉ có thể đính kèm tối đa {1} tệp.")]
    [DistinctMessageIds(ErrorMessage = "Danh sách ID phải khác rỗng và không được trùng nhau.")]
    IReadOnlyList<Guid>? MediaIds = null,

    Guid? ReplyToMessageId = null)
{
    public const int MaximumAttachmentCount = 10;
}
