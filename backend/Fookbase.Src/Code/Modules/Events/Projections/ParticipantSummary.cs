using Fookbase.Api.Modules.Events.Domain.Enums;

namespace Fookbase.Api.Modules.Events.Projections;

internal sealed record ParticipantSummary(
    int GoingCount,
    int InterestedCount,
    EventParticipantStatus? ViewerStatus,
    DateTimeOffset? ViewerRespondedAtUtc);
