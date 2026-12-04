namespace Fookbase.Api.Modules.Friends.Projections;

internal sealed record PendingRequestRow(
    Guid Id,
    Guid SenderUserId,
    Guid ReceiverUserId);
