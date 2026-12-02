using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Stories.Entities;

[PrimaryKey(nameof(StoryId), nameof(ViewerUserId))]
[Index(nameof(StoryId), nameof(ViewedAtUtc), nameof(ViewerUserId))]
[Index(nameof(ViewerUserId), nameof(ViewedAtUtc))]
public sealed class StoryView : Entity
{
    public Guid StoryId { get; private set; }

    public Story Story { get; private set; } = null!;

    public Guid ViewerUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User ViewerUser { get; private set; } = null!;

    public DateTimeOffset ViewedAtUtc { get; private set; }

    private StoryView() { }

    public StoryView(Guid storyId, Guid viewerUserId, DateTimeOffset viewedAtUtc)
    {
        StoryId = storyId;
        ViewerUserId = viewerUserId;
        ViewedAtUtc = viewedAtUtc;
    }

    public override object[] GetKeys() => [StoryId, ViewerUserId];

    public void Refresh(DateTimeOffset viewedAtUtc) => ViewedAtUtc = viewedAtUtc;
}
