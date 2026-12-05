using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Entities;

[PrimaryKey(nameof(EventId), nameof(UserId))]
[Index(nameof(UserId), nameof(Status))]
public sealed class EventParticipant : Entity
{
    public Guid EventId { get; private set; }

    public Event Event { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public EventParticipantStatus Status { get; private set; }

    public DateTimeOffset RespondedAtUtc { get; private set; }

    private EventParticipant() { }

    public EventParticipant(
        Guid eventId,
        Guid userId,
        EventParticipantStatus eventParticipantStatus,
        DateTimeOffset currentTimeUtc)
    {
        EventId = eventId;
        UserId = userId;
        Status = eventParticipantStatus;
        RespondedAtUtc = currentTimeUtc;
    }

    public override object[] GetKeys() => [EventId, UserId];

    public void SetStatus(
        EventParticipantStatus eventParticipantStatus,
        DateTimeOffset currentTimeUtc)
    {
        Status = eventParticipantStatus;
        RespondedAtUtc = currentTimeUtc;
    }
}
