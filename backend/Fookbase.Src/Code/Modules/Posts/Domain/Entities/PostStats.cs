using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Posts.Domain.Enums;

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

    internal Dictionary<string, int> GetReactionCounts()
    {
        var counts = new Dictionary<string, int>();
        foreach (var type in Enum.GetValues<ReactionType>())
        {
            if ((int)type < ReactionsByType.Length && ReactionsByType[(int)type] > 0)
                counts.Add(type.ToString().ToLowerInvariant(), ReactionsByType[(int)type]);
        }
        return counts;
    }
}
