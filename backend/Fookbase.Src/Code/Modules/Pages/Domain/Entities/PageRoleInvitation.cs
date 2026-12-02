using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Entities;

[Index(nameof(PageId), nameof(InviteeUserId), IsUnique = true)]
[Index(nameof(InviteeUserId), nameof(Status), nameof(CreatedAtUtc))]
public sealed class PageRoleInvitation : Entity
{
    [Key]
    public Guid Id { get; private set; }

    public Guid PageId { get; private set; }

    public Page Page { get; private set; } = null!;

    public Guid InviterUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User InviterUser { get; private set; } = null!;

    public Guid InviteeUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User InviteeUser { get; private set; } = null!;

    public PageRole Role { get; private set; }

    public PageRoleInvitationStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? RespondedAtUtc { get; private set; }

    private PageRoleInvitation() { }

    public PageRoleInvitation(
        Guid id,
        Guid pageId,
        Guid inviterUserId,
        Guid inviteeUserId,
        PageRole role,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        PageId = pageId;
        InviterUserId = inviterUserId;
        InviteeUserId = inviteeUserId;
        Role = role;
        Status = PageRoleInvitationStatus.PENDING;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public void Accept(DateTimeOffset respondedAtUtc) => Respond(PageRoleInvitationStatus.ACCEPTED, respondedAtUtc);

    public void Decline(DateTimeOffset respondedAtUtc) => Respond(PageRoleInvitationStatus.DECLINED, respondedAtUtc);

    private void Respond(PageRoleInvitationStatus status, DateTimeOffset respondedAtUtc)
    {
        if (Status != PageRoleInvitationStatus.PENDING)
        {
            throw new InvalidOperationException("Only pending page role invitations can be responded to.");
        }

        Status = status;
        RespondedAtUtc = respondedAtUtc;
    }
}
