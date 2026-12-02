using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;
namespace Fookbase.Api.Modules.Events.Services;
public sealed class EventAccessService(EventsRepository repository)
{
    public async Task<bool> CanManageAsync(Event item, Guid userId, CancellationToken ct = default) => item.DeletedAtUtc is null && item.HostType switch
    { EventHostType.USER => item.HostId == userId,
      EventHostType.GROUP => await repository.CanManageGroupEventAsync(item, userId, ct),
      EventHostType.PAGE => await repository.CanManagePageEventAsync(item, userId, ct), _ => false };
    public async Task<bool> CanViewAsync(Event item, Guid? userId, CancellationToken ct = default)
    { if (item.DeletedAtUtc is not null || userId is null) return false;
      if (await CanManageAsync(item,userId.Value,ct)) return true;
      if (item.Status == EventStatus.CANCELLED)
      {
          if (item.HostType == EventHostType.USER && await IsBlockedAsync(userId.Value, item.HostId, ct)) return false;
          if (item.HostType == EventHostType.GROUP && !await repository.CanViewGroupHostAsync(item, userId.Value, ct)) return false;
          if (item.HostType == EventHostType.PAGE && !await repository.CanViewPageHostAsync(item, userId.Value, ct)) return false;
          return await repository.HasParticipationAsync(item, userId.Value, ct) ||
              await repository.HasPendingInvitationAsync(item, userId.Value, ct);
      }
      if (item.Status != EventStatus.PUBLISHED) return false;
      if (item.Privacy == EventPrivacy.PUBLIC) return item.HostType != EventHostType.USER || !await IsBlockedAsync(userId.Value,item.HostId,ct);
      return await repository.HasParticipationAsync(item, userId.Value, ct) ||
        await repository.HasPendingInvitationAsync(item, userId.Value, ct); }
    public async Task<bool> CanPostAsync(Event item, Guid userId, CancellationToken ct = default) =>
        item.Status == EventStatus.PUBLISHED && await CanViewAsync(item,userId,ct) &&
        (await CanManageAsync(item,userId,ct) || await repository.HasParticipationAsync(item, userId, ct));
    public IQueryable<Post> ApplyDirectAccess(IQueryable<Post> posts, PostViewerContext? viewer)
    { var active = posts.Where(x=>x.DeletedAtUtc==null && x.ContainerType==PostContainerType.EVENT);
      if (viewer is null) return active.Where(_=>false);
      var userId=viewer.UserId;
      return repository.ApplyPublishedEventAccess(active, userId); }
    private Task<bool> IsBlockedAsync(Guid a, Guid b, CancellationToken ct) => repository.IsBlockedAsync(a, b, ct);
}
