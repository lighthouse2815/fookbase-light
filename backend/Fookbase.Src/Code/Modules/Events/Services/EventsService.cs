using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Events.Common.EventErrors;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventsService(
    EventsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    EventAccessService access,
    EventResponseLoader eventResponses,
    NotificationService notifications,
    PostsService posts,
    PostResponseLoader postResponses,
    Fookbase.Api.Modules.Media.Services.MediaService media,
    PostMetadataService postMetadataService,
    TimeProvider time)
{
    public const int DefaultPageSize = 20, MaximumPageSize = 100;
    public async Task<ApplicationResult<EventResponse>> CreateAsync(Guid actor, CreateEventRequest request, CancellationToken ct = default)
    {
        var hostType = Enum.Parse<EventHostType>(request.HostType, true);
        var privacy = Enum.Parse<EventPrivacy>(request.Privacy, true);
        var locationType = Enum.Parse<EventLocationType>(request.LocationType, true);
        var status = string.IsNullOrWhiteSpace(request.Status) ? EventStatus.PUBLISHED : Enum.Parse<EventStatus>(request.Status, true);
        var hostId = hostType == EventHostType.USER ? actor : request.HostId!.Value;
        if (!await CanCreateForHostAsync(actor, hostType, hostId, ct))
            return Forbidden<EventResponse>();
        if (request.CoverMediaId is not null)
        {
            var cover = await ValidateCoverAsync(actor, request.CoverMediaId.Value, ct);
            if (cover is not null)
                return ApplicationResult<EventResponse>.Failure(cover);
        }
        try
        {
            await using var tx = await unitOfWork.BeginTransactionAsync(ct);
            var item = new Event(
                Guid.NewGuid(),
                request.Name,
                request.Description,
                hostType,
                hostId,
                actor,
                privacy,
                locationType,
                request.LocationName,
                request.Address,
                request.OnlineUrl,
                request.StartsAtUtc,
                request.EndsAtUtc,
                status,
                time.GetUtcNow());
            await repository.InsertAsync(item, cancellationToken: ct);
            item.SetCover(request.CoverMediaId, time.GetUtcNow());
            await unitOfWork.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return ApplicationResult<EventResponse>.Success(await eventResponses.LoadAsync(item, actor, ct));
        }
        catch (ArgumentException ex) { return Bad<EventResponse>("invalid_event", ex.Message); }
    }
    public async Task<ApplicationResult<EventResponse>> GetAsync(Guid id, Guid? viewer, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null || !await access.CanViewAsync(item, viewer, ct))
            return NotFound<EventResponse>();
        return ApplicationResult<EventResponse>.Success(await eventResponses.LoadAsync(item, viewer, ct));
    }
    public async Task<ApplicationResult<Guid>> GetCoverMediaIdAsync(Guid id, Guid? viewer, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item?.CoverMediaId is null || !await access.CanViewAsync(item, viewer, ct))
            return NotFound<Guid>();
        return ApplicationResult<Guid>.Success(item.CoverMediaId.Value);
    }
    public async Task<ApplicationResult<EventResponse>> UpdateAsync(Guid actor, Guid id, UpdateEventRequest request, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null)
            return NotFound<EventResponse>();
        if (!await access.CanManageAsync(item, actor, ct))
            return Forbidden<EventResponse>();
        var privacy = Enum.Parse<EventPrivacy>(request.Privacy, true);
        var location = Enum.Parse<EventLocationType>(request.LocationType, true);
        var desired = request.RemoveCover ? null : request.CoverMediaId ?? item.CoverMediaId;
        if (request.CoverMediaId is not null)
        {
            var cover = await ValidateCoverAsync(actor, request.CoverMediaId.Value, ct);
            if (cover is not null)
                return ApplicationResult<EventResponse>.Failure(cover);
        }
        try
        {
            var previousDetails = (item.StartsAtUtc, item.EndsAtUtc, item.LocationType, item.LocationName, item.Address, item.OnlineUrl);
            await using var tx = await unitOfWork.BeginTransactionAsync(ct);
            item.Update(
                request.Name,
                request.Description,
                privacy,
                location,
                request.LocationName,
                request.Address,
                request.OnlineUrl,
                request.StartsAtUtc,
                request.EndsAtUtc,
                time.GetUtcNow());
            var changed = previousDetails != (item.StartsAtUtc, item.EndsAtUtc, item.LocationType, item.LocationName, item.Address, item.OnlineUrl);
            item.SetCover(desired, time.GetUtcNow());
            var queuedNotifications = changed ? await QueueParticipantNotificationsAsync(item, NotificationType.EVENT_UPDATED, ct) : new List<Notification>();
            await unitOfWork.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            foreach (var notification in queuedNotifications)
                await notifications.PublishAsync(notification, ct);
            return ApplicationResult<EventResponse>.Success(await eventResponses.LoadAsync(item, actor, ct));
        }
        catch (ArgumentException ex) { return Bad<EventResponse>("invalid_event", ex.Message); }
    }
    public async Task<ApplicationResult<EventResponse>> PublishAsync(Guid actor, Guid id, CancellationToken ct = default) => await TransitionAsync(actor, id, false, ct);
    public async Task<ApplicationResult<EventResponse>> CancelAsync(Guid actor, Guid id, CancellationToken ct = default) => await TransitionAsync(actor, id, true, ct);
    public async Task<ApplicationResult> DeleteAsync(Guid actor, Guid id, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null)
            return NotFound();
        if (!await access.CanManageAsync(item, actor, ct))
            return Forbidden();
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        item.Delete(time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ApplicationResult.Success();
    }
    public Task<ApplicationResult<EventCursorPageResponse<EventResponse>>> GetMineAsync(
        Guid actor, string? cursor, int limit, CancellationToken ct = default) =>
        ListAsync(repository.QueryManagedEvents(actor), actor, cursor, limit, ct);

    public Task<ApplicationResult<EventCursorPageResponse<EventResponse>>> UpcomingAsync(
        Guid actor, string? cursor, int limit, CancellationToken ct = default) =>
        ListAsync(repository.QueryUpcomingEvents(actor, time.GetUtcNow()), actor, cursor, limit, ct);

    public async Task<ApplicationResult<EventCursorPageResponse<EventResponse>>> DiscoverAsync(Guid actor, string? query, string? cursor, int limit, CancellationToken ct = default)
    {
        var now = time.GetUtcNow();
        var q = Active().Where(x => x.Status == EventStatus.PUBLISHED && x.Privacy == EventPrivacy.PUBLIC && x.StartsAtUtc >= now);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim().ToLower();
            q = q.Where(x => x.Name.ToLower().Contains(term) || (x.Description ?? "").ToLower().Contains(term) || (x.LocationName ?? "").ToLower().Contains(term));
        }
        return await ListAsync(q, actor, cursor, limit, ct);
    }
    public async Task<ApplicationResult<EventCursorPageResponse<PostResponse>>> PostsAsync(Guid actor, Guid id, string? cursor, int limit, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null || !await access.CanViewAsync(item, actor, ct))
            return NotFound<EventCursorPageResponse<PostResponse>>();
        var after = EventCursor.DecodeOrNull(cursor);
        var query = repository.QueryEventPosts(id);
        if (after is not null)
            query = query.Where(x => x.CreatedAtUtc < after.Timestamp || x.CreatedAtUtc == after.Timestamp && x.Id.CompareTo(after.Id) < 0);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Take(limit + 1).ToListAsync(ct);
        return ApplicationResult<EventCursorPageResponse<PostResponse>>.Success(new(
            await postResponses.LoadResponsesAsync(rows.Take(limit).ToList(), actor, ct),
            rows.Count > limit ? new EventCursor(rows[limit - 1].CreatedAtUtc, rows[limit - 1].Id).Encode() : null));
    }
    public async Task<ApplicationResult<PostResponse>> CreatePostAsync(Guid actor, Guid id, CreateEventPostRequest request, CancellationToken ct = default)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null)
            return NotFound<PostResponse>();
        if (!await access.CanPostAsync(item, actor, ct))
            return Forbidden<PostResponse>();
        var ids = request.MediaIds ?? [];
        var mediaValidation = await media.ValidatePostMediaAsync(actor, ids, ct);
        if (!mediaValidation.Succeeded)
            return ApplicationResult<PostResponse>.Failure(mediaValidation.Error!);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var created = await posts.CreatePostInContainerCoreAsync(
            actor,
            request.Content ?? string.Empty,
            PostPrivacy.PUBLIC,
            PostContainerType.EVENT,
            id,
            ids,
            ct);
        if (!created.Succeeded)
        {
            await tx.RollbackAsync(ct);
            return ApplicationResult<PostResponse>.Failure(new ApplicationError("post_failed", "Event post could not be created.", ApplicationErrorType.CONFLICT));
        }
        await postMetadataService.SynchronizeAsync(created.Value!.Id, actor, ct);
        await tx.CommitAsync(ct);
        return ApplicationResult<PostResponse>.Success((await postResponses.LoadResponsesAsync(
            [await repository.LoadCreatedPostAsync(created, ct)],
            actor,
            ct))[0]);
    }
    private IQueryable<Event> Active() => repository.QueryEvents();
    private async Task<ApplicationResult<EventResponse>> TransitionAsync(Guid actor, Guid id, bool cancel, CancellationToken ct)
    {
        var item = await Active().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null)
            return NotFound<EventResponse>();
        if (!await access.CanManageAsync(item, actor, ct))
            return Forbidden<EventResponse>();
        try
        {
            List<Notification> queuedNotifications = [];
            if (cancel)
            {
                item.Cancel(time.GetUtcNow());
                queuedNotifications = await QueueParticipantNotificationsAsync(item, NotificationType.EVENT_CANCELLED, ct);
            }
            else
                item.Publish(time.GetUtcNow());
            await unitOfWork.SaveChangesAsync(ct);
            foreach (var notification in queuedNotifications)
                await notifications.PublishAsync(notification, ct);
            return ApplicationResult<EventResponse>.Success(await eventResponses.LoadAsync(item, actor, ct));
        }
        catch (InvalidOperationException ex) { return Bad<EventResponse>("invalid_event_status", ex.Message, ApplicationErrorType.CONFLICT); }
    }
    private async Task<bool> CanCreateForHostAsync(Guid actor, EventHostType type, Guid hostId, CancellationToken ct)
    {
        var probe = new Event(
            Guid.NewGuid(),
            "probe",
            null,
            type,
            hostId,
            actor,
            EventPrivacy.PUBLIC,
            EventLocationType.PHYSICAL,
            null,
            null,
            null,
            time.GetUtcNow(),
            null,
            EventStatus.DRAFT,
            time.GetUtcNow());
        return await access.CanManageAsync(probe, actor, ct);
    }
    private async Task<ApplicationError?> ValidateCoverAsync(Guid actor, Guid mediaId, CancellationToken ct)
    {
        var asset = await repository.FindCoverAssetAsync(mediaId, ct);
        return asset is null || asset.OwnerUserId != actor || asset.MediaType != MediaType.IMAGE || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null ? new ApplicationError("invalid_event_cover", "Event cover must be your ready image.", ApplicationErrorType.VALIDATION) : null;
    }
    private async Task<List<Notification>> QueueParticipantNotificationsAsync(Event item, NotificationType type, CancellationToken ct)
    {
        var userIds = await repository.LoadParticipantUserIdsAsync(item, ct);
        var queuedNotifications = new List<Notification>();
        foreach (var userId in userIds)
        {
            var notification = await notifications.QueueAsync(
                userId,
                item.CreatedByUserId,
                type,
                NotificationEntityType.EVENT,
                item.Id,
                ct);
            if (notification is not null)
                queuedNotifications.Add(notification);
        }
        return queuedNotifications;
    }
    private async Task<ApplicationResult<EventCursorPageResponse<EventResponse>>> ListAsync(IQueryable<Event> query, Guid actor, string? cursor, int limit, CancellationToken ct)
    {
        var after = EventCursor.DecodeOrNull(cursor);
        if (after is not null)
            query = query.Where(x => x.StartsAtUtc > after.Timestamp || x.StartsAtUtc == after.Timestamp && x.Id.CompareTo(after.Id) > 0);
        var rows = await query.OrderBy(x => x.StartsAtUtc).ThenBy(x => x.Id).Take(limit + 1).ToListAsync(ct);
        var items = new List<EventResponse>();
        foreach (var row in rows.Take(limit)) items.Add(await eventResponses.LoadAsync(row, actor, ct));
        return ApplicationResult<EventCursorPageResponse<EventResponse>>.Success(new(
            items,
            rows.Count > limit ? new EventCursor(rows[limit - 1].StartsAtUtc, rows[limit - 1].Id).Encode() : null));
    }
}
