using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Persistence.Annotations;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Entities;

[Index(nameof(UserId1), nameof(UserId2), IsUnique = true, Name = "UX_FriendRequests_PendingPair")]
[IndexFilter("\"Status\" = 0", nameof(UserId1), nameof(UserId2))]
[Index(nameof(ReceiverUserId), nameof(Status), nameof(CreatedAtUtc))]
[Index(nameof(SenderUserId), nameof(Status), nameof(CreatedAtUtc))]
[CheckConstraint("CK_FriendRequests_DifferentUsers", "\"SenderUserId\" <> \"ReceiverUserId\"")]
[CheckConstraint("CK_FriendRequests_CanonicalPair", "\"UserId1\" < \"UserId2\"")]
public sealed class FriendRequest : Entity<Guid>
{
    public Guid SenderUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User SenderUser { get; private set; } = null!;

    public Guid ReceiverUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User ReceiverUser { get; private set; } = null!;

    public Guid UserId1 { get; private set; }

    public Guid UserId2 { get; private set; }

    public FriendRequestStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? RespondedAtUtc { get; private set; }

    private FriendRequest() { }

    public FriendRequest(
        Guid senderUserId,
        Guid receiverUserId,
        DateTimeOffset createdAtUtc) : base(Guid.NewGuid())
    {
        var pair = UserPair.Create(senderUserId, receiverUserId);
        SenderUserId = senderUserId;
        ReceiverUserId = receiverUserId;
        UserId1 = pair.UserId1;
        UserId2 = pair.UserId2;
        Status = FriendRequestStatus.PENDING;
        CreatedAtUtc = createdAtUtc;
    }

    public void Accept(Guid actorUserId, DateTimeOffset respondedAtUtc)
    {
        EnsureReceiver(actorUserId);
        EnsurePending();
        Status = FriendRequestStatus.ACCEPTED;
        RespondedAtUtc = respondedAtUtc;
    }

    public void Cancel(Guid actorUserId, DateTimeOffset respondedAtUtc)
    {
        if (actorUserId != SenderUserId)
        {
            throw new UnauthorizedAccessException("Only the sender can cancel a friend request.");
        }

        EnsurePending();
        Status = FriendRequestStatus.CANCELLED;
        RespondedAtUtc = respondedAtUtc;
    }

    public void CancelBecauseBlocked(DateTimeOffset respondedAtUtc)
    {
        EnsurePending();
        Status = FriendRequestStatus.CANCELLED;
        RespondedAtUtc = respondedAtUtc;
    }

    private void EnsureReceiver(Guid actorUserId)
    {
        if (actorUserId != ReceiverUserId)
        {
            throw new UnauthorizedAccessException("Only the receiver can respond to a friend request.");
        }
    }

    private void EnsurePending()
    {
        if (Status != FriendRequestStatus.PENDING)
        {
            throw new InvalidOperationException("The friend request is no longer pending.");
        }
    }
}
