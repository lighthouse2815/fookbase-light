using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Notifications.Entities;

[Index(nameof(CreatedAtUtc), nameof(Id), AllDescending = true)]
public sealed class SystemAnnouncement : Entity<Guid>
{
    public const int TitleLimit = 120;
    public const int BodyLimit = 2000;

    [MaxLength(TitleLimit)]
    public string Title { get; private set; } = null!;

    [MaxLength(BodyLimit)]
    public string Body { get; private set; } = null!;

    public Guid SenderUserId { get; private set; }

    [MaxLength(256)]
    public string? SenderUsername { get; private set; }

    public int RecipientCount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
}
