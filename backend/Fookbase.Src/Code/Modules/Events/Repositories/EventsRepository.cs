using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Repositories;

public sealed class EventsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Event>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<bool> CanManageGroupEventAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.GroupMembers.AsNoTracking().AnyAsync(x => x.GroupId == item.HostId && x.UserId == userId && (x.Role == GroupMemberRole.OWNER || x.Role == GroupMemberRole.ADMIN || x.Role == GroupMemberRole.MODERATOR), ct);

    internal Task<bool> CanManagePageEventAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.PageMembers.AsNoTracking().AnyAsync(x => x.PageId == item.HostId && x.UserId == userId && (x.Role == PageRole.OWNER || x.Role == PageRole.ADMIN || x.Role == PageRole.EDITOR), ct);

    internal Task<bool> CanViewGroupHostAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.Groups.AsNoTracking().AnyAsync(group =>
            group.Id == item.HostId && group.DeletedAtUtc == null &&
            (group.Privacy == GroupPrivacy.PUBLIC || dbContext.GroupMembers.Any(member =>
                member.GroupId == group.Id && member.UserId == userId)), ct);

    internal Task<bool> CanViewPageHostAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.Pages.AsNoTracking().AnyAsync(page =>
            page.Id == item.HostId && page.DeletedAtUtc == null &&
            (page.Status == PageStatus.PUBLISHED || dbContext.PageMembers.Any(member =>
                member.PageId == page.Id && member.UserId == userId)), ct);

    internal Task<bool> HasParticipationAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.EventParticipants.AsNoTracking().AnyAsync(participant =>
            participant.EventId == item.Id && participant.UserId == userId, ct);

    internal Task<bool> HasPendingInvitationAsync(Event item, Guid userId, CancellationToken ct) =>
        dbContext.EventInvitations.AsNoTracking().AnyAsync(invitation =>
            invitation.EventId == item.Id && invitation.InviteeUserId == userId &&
            invitation.Status == EventInvitationStatus.PENDING, ct);

    internal IQueryable<Post> ApplyPublishedEventAccess(IQueryable<Post> active, Guid userId) =>
        active.Where(post => dbContext.Events.Any(item => item.Id == post.ContainerId && item.DeletedAtUtc == null && item.Status == EventStatus.PUBLISHED &&
          (item.Privacy == EventPrivacy.PUBLIC || dbContext.EventParticipants.Any(p => p.EventId == item.Id && p.UserId == userId) || dbContext.EventInvitations.Any(i => i.EventId == item.Id && i.InviteeUserId == userId && i.Status == EventInvitationStatus.PENDING) ||
           (item.HostType == EventHostType.USER && item.HostId == userId) || (item.HostType == EventHostType.GROUP && dbContext.GroupMembers.Any(m => m.GroupId == item.HostId && m.UserId == userId && (m.Role == GroupMemberRole.OWNER || m.Role == GroupMemberRole.ADMIN || m.Role == GroupMemberRole.MODERATOR))) ||
           (item.HostType == EventHostType.PAGE && dbContext.PageMembers.Any(m => m.PageId == item.HostId && m.UserId == userId && (m.Role == PageRole.OWNER || m.Role == PageRole.ADMIN || m.Role == PageRole.EDITOR))))));

    internal Task<bool> IsBlockedAsync(Guid a, Guid b, CancellationToken ct) =>
        dbContext.BlockedUsers.AsNoTracking().AnyAsync(x => (x.BlockerUserId == a && x.BlockedAccountId == b) || (x.BlockerUserId == b && x.BlockedAccountId == a), ct);

    internal Task<EventParticipant?> FindRsvpForUpdateAsync(Guid id, Guid actor, CancellationToken ct) =>
        dbContext.EventParticipants.SingleOrDefaultAsync(x => x.EventId == id && x.UserId == actor, ct);

    internal Task<bool> ActiveUserExistsAsync(Guid invitee, CancellationToken ct) =>
        dbContext.Users.AsNoTracking().AnyAsync(x => x.Id == invitee, ct);

    internal Task<bool> HasExistingInvitationAsync(Guid id, Guid invitee, CancellationToken ct) =>
        dbContext.EventInvitations.AnyAsync(x => x.EventId == id && x.InviteeUserId == invitee && x.Status == EventInvitationStatus.PENDING, ct);

    internal Task<EventInvitation?> FindInvitationForUpdateAsync(Guid inviteId, Guid actor, CancellationToken ct) =>
        dbContext.EventInvitations.SingleOrDefaultAsync(x => x.Id == inviteId && x.InviteeUserId == actor, ct);

    internal Task<EventParticipant?> FindRsvpForInvitationAsync(Event item, Guid actor, CancellationToken ct) =>
        dbContext.EventParticipants.SingleOrDefaultAsync(x => x.EventId == item.Id && x.UserId == actor, ct);

    internal IQueryable<EventInvitation> QueryReceivedInvitations(Guid actor) =>
        dbContext.EventInvitations.AsNoTracking().Where(x => x.InviteeUserId == actor && x.Status == EventInvitationStatus.PENDING);

    internal IQueryable<Post> QueryEventPosts(Guid id) =>
        dbContext.Posts.AsNoTracking().Where(x => x.ContainerType == PostContainerType.EVENT && x.ContainerId == id && x.DeletedAtUtc == null);

    internal Task<Post> LoadCreatedPostAsync(PostsServiceResult<PostResponse> created, CancellationToken ct) =>
        dbContext.Posts.AsNoTracking().SingleAsync(x => x.Id == created.Value!.Id, ct);

    internal IQueryable<Event> QueryEvents() =>
        dbContext.Events.Where(x => x.DeletedAtUtc == null);

    internal Task<MediaAsset?> FindCoverAssetAsync(Guid mediaId, CancellationToken ct) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == mediaId, ct);

    internal Task<List<Guid>> LoadParticipantUserIdsAsync(Event item, CancellationToken ct) =>
        dbContext.EventParticipants.AsNoTracking().Where(x => x.EventId == item.Id).Select(x => x.UserId).ToListAsync(ct);

    internal IQueryable<IGrouping<EventParticipantStatus, EventParticipant>> QueryParticipantCounts(Event item) =>
        dbContext.EventParticipants.AsNoTracking().Where(x => x.EventId == item.Id).GroupBy(x => x.Status);

    internal Task<EventParticipant?> FindParticipationStatusAsync(Event item, Guid? viewer, CancellationToken ct) =>
        dbContext.EventParticipants.AsNoTracking().SingleOrDefaultAsync(x => x.EventId == item.Id && x.UserId == viewer, ct);

    internal IQueryable<Group> QueryGroupHost(Event item) =>
        dbContext.Groups.AsNoTracking().Where(x => x.Id == item.HostId);

    internal IQueryable<Page> QueryPageHost(Event item) =>
        dbContext.Pages.AsNoTracking().Where(x => x.Id == item.HostId);

    internal IQueryable<UserProfile> QueryUserHost(Event item) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => profile.UserId == item.HostId);

    internal void AddEventParticipant(EventParticipant item) =>
        dbContext.EventParticipants.Add(item);

    internal void RemoveEventParticipant(EventParticipant item) =>
        dbContext.EventParticipants.Remove(item);

    internal void AddEventInvitation(EventInvitation item) =>
        dbContext.EventInvitations.Add(item);

    internal IQueryable<Event> QueryManagedEvents(Guid actor) =>
        QueryEvents().Where(item => item.CreatedByUserId == actor ||
            (item.HostType == EventHostType.GROUP && dbContext.GroupMembers.Any(member =>
                member.GroupId == item.HostId && member.UserId == actor &&
                (member.Role == GroupMemberRole.OWNER || member.Role == GroupMemberRole.ADMIN || member.Role == GroupMemberRole.MODERATOR))) ||
            (item.HostType == EventHostType.PAGE && dbContext.PageMembers.Any(member =>
                member.PageId == item.HostId && member.UserId == actor &&
                (member.Role == PageRole.OWNER || member.Role == PageRole.ADMIN || member.Role == PageRole.EDITOR))));

    internal IQueryable<Event> QueryUpcomingEvents(Guid actor, DateTimeOffset now) =>
        QueryEvents().Where(item => item.StartsAtUtc >= now &&
            (dbContext.EventParticipants.Any(participant => participant.EventId == item.Id && participant.UserId == actor) ||
            item.CreatedByUserId == actor));

    internal Task<List<ParticipantRow>> LoadParticipantsAsync(
        Guid actor, Guid id, EventCursor? after, int limit, CancellationToken ct)
    {
        var query =
            from p in dbContext.EventParticipants.AsNoTracking()
            join profile in dbContext.UserProfiles.AsNoTracking() on p.UserId equals profile.UserId
            where p.EventId == id && !dbContext.BlockedUsers.Any(block =>
                (block.BlockerUserId == actor && block.BlockedAccountId == p.UserId) ||
                (block.BlockerUserId == p.UserId && block.BlockedAccountId == actor))
            select new { p, Username = profile.User.UserName, profile.DisplayName, profile.AvatarMediaId };
        if (after is not null)
            query = query.Where(x => x.p.RespondedAtUtc < after.Timestamp || x.p.RespondedAtUtc == after.Timestamp && x.p.UserId.CompareTo(after.Id) < 0);
        return query.OrderByDescending(x => x.p.RespondedAtUtc).ThenByDescending(x => x.p.UserId).Take(limit + 1)
            .Select(x => new ParticipantRow(x.p, x.Username, x.DisplayName, x.AvatarMediaId))
            .ToListAsync(ct);
    }

    internal sealed record ParticipantRow(EventParticipant Participant, string? Username, string DisplayName, Guid? AvatarMediaId);
}
