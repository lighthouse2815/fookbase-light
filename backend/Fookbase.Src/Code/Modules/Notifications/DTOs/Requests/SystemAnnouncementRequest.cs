using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Notifications.DTOs.Requests;

public sealed record SystemAnnouncementRequest(
    [Required, StringLength(SystemAnnouncement.TitleLimit), RegularExpression(@"^[^\x00]+$")] string Title,
    [Required, StringLength(SystemAnnouncement.BodyLimit), RegularExpression(@"^[^\x00]+$")] string Body);

public sealed record SystemAnnouncementPageRequest(
    [StringLength(128), ValidTimestampCursor] string? Cursor = null,
    [Range(1, 100)] int Limit = 25);
