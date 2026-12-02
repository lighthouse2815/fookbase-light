using Fookbase.Api.Modules.Posts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Entities;

[PrimaryKey(nameof(Day), nameof(HashtagId), nameof(ContainerType), nameof(ContainerId))]
internal sealed class HashtagDailyStats
{
    public DateOnly Day { get; private set; }
    public Guid HashtagId { get; private set; }
    public PostContainerType ContainerType { get; private set; }
    public Guid ContainerId { get; private set; }
    public int PostCount { get; private set; }
}
