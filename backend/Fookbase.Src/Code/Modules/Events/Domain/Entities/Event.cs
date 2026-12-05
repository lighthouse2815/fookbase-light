using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Persistence.Annotations;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Entities;

[Index(nameof(Status), nameof(Privacy), nameof(StartsAtUtc))]
[IndexFilter("\"DeletedAtUtc\" IS NULL", nameof(Status), nameof(Privacy), nameof(StartsAtUtc))]
[Index(nameof(HostType), nameof(HostId), nameof(StartsAtUtc))]
[IndexFilter("\"DeletedAtUtc\" IS NULL", nameof(HostType), nameof(HostId), nameof(StartsAtUtc))]
public sealed class Event : Entity
{
    [Key]
    public Guid Id { get; private set; }

    [Required]
    [MaxLength(160)]
    public string Name { get; private set; } = string.Empty;

    [MaxLength(10_000)]
    public string? Description { get; private set; }

    public EventHostType HostType { get; private set; }

    public Guid HostId { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User CreatedByUser { get; private set; } = null!;

    public EventPrivacy Privacy { get; private set; }

    public EventLocationType LocationType { get; private set; }

    public string? LocationName { get; private set; }

    public string? Address { get; private set; }

    public string? OnlineUrl { get; private set; }

    public DateTimeOffset StartsAtUtc { get; private set; }

    public DateTimeOffset? EndsAtUtc { get; private set; }

    public Guid? CoverMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? CoverMedia { get; private set; }

    public EventStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public ICollection<EventParticipant> Participants { get; private set; } = new List<EventParticipant>();

    public ICollection<EventInvitation> Invitations { get; private set; } = new List<EventInvitation>();

    private Event() { }

    public Event(
        Guid eventId,
        string name,
        string? description,
        EventHostType eventHostType,
        Guid hostId,
        Guid createdByUserId,
        EventPrivacy eventPrivacy,
        EventLocationType eventLocationType,
        string? locationName,
        string? address,
        string? onlineUrl,
        DateTimeOffset startsAtUtc,
        DateTimeOffset? endsAtUtc,
        EventStatus eventStatus,
        DateTimeOffset currentTimeUtc)
    {
        Id = eventId;
        Name = EventNormalization.NormalizeName(name);
        Description = EventNormalization.NormalizeDescription(description);
        HostType = eventHostType;
        HostId = hostId;
        CreatedByUserId = createdByUserId;
        Privacy = eventPrivacy;
        LocationType = eventLocationType;
        SetLocation(
            locationName,
            address,
            onlineUrl);
        StartsAtUtc = startsAtUtc.ToUniversalTime();
        EndsAtUtc = EventNormalization.NormalizeEnd(
            endsAtUtc,
            StartsAtUtc);
        Status = eventStatus;
        CreatedAtUtc = currentTimeUtc;
    }

    public override object[] GetKeys() => [Id];

    public void Update(
        string name,
        string? description,
        EventPrivacy eventPrivacy,
        EventLocationType eventLocationType,
        string? locationName,
        string? address,
        string? onlineUrl,
        DateTimeOffset startsAtUtc,
        DateTimeOffset? endsAtUtc,
        DateTimeOffset currentTimeUtc)
    {
        EnsureActive();
        Name = EventNormalization.NormalizeName(name);
        Description = EventNormalization.NormalizeDescription(description);
        Privacy = eventPrivacy;
        LocationType = eventLocationType;
        SetLocation(
            locationName,
            address,
            onlineUrl);
        StartsAtUtc = startsAtUtc.ToUniversalTime();
        EndsAtUtc = EventNormalization.NormalizeEnd(
            endsAtUtc,
            StartsAtUtc);
        UpdatedAtUtc = currentTimeUtc;
    }

    public void SetCover(
        Guid? mediaId,
        DateTimeOffset currentTimeUtc)
    {
        EnsureActive();
        CoverMediaId = mediaId;
        UpdatedAtUtc = currentTimeUtc;
    }

    public void Publish(DateTimeOffset currentTimeUtc)
    {
        EnsureActive();
        if (Status != EventStatus.DRAFT)
            throw new InvalidOperationException("Chỉ có thể công bố sự kiện ở trạng thái bản nháp.");
        Status = EventStatus.PUBLISHED;
        UpdatedAtUtc = currentTimeUtc;
    }

    public void Cancel(DateTimeOffset currentTimeUtc)
    {
        EnsureActive();
        if (Status != EventStatus.PUBLISHED)
            throw new InvalidOperationException("Chỉ có thể hủy sự kiện đã được công bố.");
        Status = EventStatus.CANCELLED;
        UpdatedAtUtc = currentTimeUtc;
    }

    public void Delete(DateTimeOffset currentTimeUtc)
    {
        EnsureActive();
        DeletedAtUtc = currentTimeUtc;
        CoverMediaId = null;
        UpdatedAtUtc = currentTimeUtc;
    }

    private void EnsureActive()
    {
        if (DeletedAtUtc is not null)
            throw new InvalidOperationException("Không thể thay đổi sự kiện đã bị xóa.");
    }

    private void SetLocation(
        string? locationName,
        string? address,
        string? onlineUrl)
    {
        LocationName = TextNormalization.NormalizeOptionalText(locationName);
        Address = TextNormalization.NormalizeOptionalText(address);
        OnlineUrl = TextNormalization.NormalizeOptionalText(onlineUrl);
        if (LocationType == EventLocationType.ONLINE)
        {
            if (!Uri.TryCreate(
                OnlineUrl,
                UriKind.Absolute,
                out var onlineUri) || onlineUri.Scheme is not ("https" or "http"))
                throw new ArgumentException("Sự kiện trực tuyến cần URL http hoặc https hợp lệ.");
            LocationName = null;
            Address = null;
        }
        else
            OnlineUrl = null;
    }
}
