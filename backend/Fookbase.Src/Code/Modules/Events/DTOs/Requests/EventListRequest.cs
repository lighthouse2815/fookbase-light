using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Events.Domain.Enums;

namespace Fookbase.Api.Modules.Events.DTOs.Requests;

public sealed record EventListRequest(
    [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
    int Offset = 0,

    [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
    int Limit = 20,

    DateTimeOffset? StartsFromUtc = null,
    DateTimeOffset? StartsBeforeUtc = null,
    EventLocationType? LocationType = null,
    EventParticipantStatus? Rsvp = null,
    EventListSort Sort = EventListSort.DATE) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (StartsFromUtc >= StartsBeforeUtc)
            yield return new ValidationResult(
                "Mốc kết thúc bộ lọc phải sau mốc bắt đầu.",
                [nameof(StartsBeforeUtc)]);
    }
}
