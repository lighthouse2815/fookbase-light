using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Entities;

[PrimaryKey(nameof(PostId), nameof(StartIndex))]
[Index(nameof(PostId), nameof(MentionedUserId))]
[Index(nameof(MentionedUserId))]
public sealed class PostMention : Entity
{
    public Guid PostId { get; private set; }

    public Post Post { get; private set; } = null!;

    public Guid MentionedUserId { get; private set; }

    public User MentionedUser { get; private set; } = null!;

    public int StartIndex { get; private set; }

    public int Length { get; private set; }

    private PostMention() { }

    public PostMention(Guid postId, Guid mentionedUserId, int startIndex, int length)
    {
        PostId = postId;
        MentionedUserId = mentionedUserId;
        StartIndex = startIndex;
        Length = length;
    }

    public override object[] GetKeys() => [PostId, StartIndex];
}
