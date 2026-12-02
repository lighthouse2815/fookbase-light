using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Persistence.Annotations;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Entities;

[Index(nameof(GroupId), nameof(InviteeUserId), IsUnique = true)]
[IndexFilter("\"Status\" = 0", nameof(GroupId), nameof(InviteeUserId))]
[Index(nameof(InviteeUserId), nameof(Status), nameof(CreatedAtUtc))]
public sealed class GroupInvite : Entity
{
    [Key]
    public Guid Id { get; private set; }

    public Guid GroupId { get; private set; }

    public Group Group { get; private set; } = null!;

    public Guid InviterUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User InviterUser { get; private set; } = null!;

    public Guid InviteeUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User InviteeUser { get; private set; } = null!;

    public GroupInviteStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? RespondedAtUtc { get; private set; }

    private GroupInvite() { }

    public GroupInvite(
        Guid id,
        Guid groupId,
        Guid inviterUserId,
        Guid inviteeUserId,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        GroupId = groupId;
        InviterUserId = inviterUserId;
        InviteeUserId = inviteeUserId;
        Status = GroupInviteStatus.PENDING;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public void Accept(DateTimeOffset respondedAtUtc)
    {
        EnsurePending();
        Status = GroupInviteStatus.ACCEPTED;
        RespondedAtUtc = respondedAtUtc;
    }

    public void Decline(DateTimeOffset respondedAtUtc)
    {
        EnsurePending();
        Status = GroupInviteStatus.DECLINED;
        RespondedAtUtc = respondedAtUtc;
    }

    private void EnsurePending()
    {
        if (Status != GroupInviteStatus.PENDING)
        {
            throw new InvalidOperationException("Only pending group invites can be changed.");
        }
    }
}
