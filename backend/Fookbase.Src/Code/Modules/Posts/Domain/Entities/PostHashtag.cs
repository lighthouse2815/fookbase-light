using Volo.Abp.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Entities;

[PrimaryKey(nameof(PostId), nameof(HashtagId))]
[Index(nameof(HashtagId), nameof(PostId))]
public sealed class PostHashtag : Entity
{
    public Guid PostId { get; private set; }

    public Post Post { get; private set; } = null!;

    public Guid HashtagId { get; private set; }

    public Hashtag Hashtag { get; private set; } = null!;

    private PostHashtag() { }

    public PostHashtag(Guid postId, Guid hashtagId)
    {
        PostId = postId;
        HashtagId = hashtagId;
    }

    public override object[] GetKeys() => [PostId, HashtagId];
}
