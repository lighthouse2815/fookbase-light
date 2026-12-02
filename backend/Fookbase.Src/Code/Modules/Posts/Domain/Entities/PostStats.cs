using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Modules.Posts.Entities;

public sealed class PostStats
{
    [Key]
    public Guid PostId { get; private set; }
    public int CommentCount { get; private set; }
    public int ShareCount { get; private set; }
    public int[] ReactionsByType { get; private set; } = [];
    public long ViewCount { get; private set; }
    public long CompletionCount { get; private set; }
}
