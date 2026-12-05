using Fookbase.Api.Modules.Events.Entities;

namespace Fookbase.Api.Modules.Events.Projections;

internal sealed record ParticipantRow(
    EventParticipant Participant,
    string DisplayName);
