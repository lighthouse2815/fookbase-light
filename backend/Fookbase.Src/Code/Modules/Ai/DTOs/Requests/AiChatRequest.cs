using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Ai.Common;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

namespace Fookbase.Api.Modules.Ai.DTOs.Requests;

public sealed record AiChatRequest(
    [AiInputLength]
    string? Message,

    // History is filtered by the service so invalid entries do not reject the current message.
    [ValidateNever]
    IReadOnlyList<AiChatHistoryMessage>? History,
    Guid? ImageMediaId = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Message) && ImageMediaId is null)
        {
            yield return new ValidationResult("Hãy nhập tin nhắn hoặc chọn một ảnh.", [nameof(Message)]);
        }
    }
}
