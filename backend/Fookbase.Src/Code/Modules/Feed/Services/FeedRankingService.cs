using Fookbase.Api.Modules.Feed.Config;
using Fookbase.Api.Modules.Feed.Repositories;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;

namespace Fookbase.Api.Modules.Feed.Services;

public sealed class FeedRankingService(FeedRepository repository, FeedRankingOptions options)
{
    // All interaction queries are grouped in PostgreSQL and constrained to candidate authors/sources,
    // the bounded lookback window, and the cursor snapshot. No per-candidate query is issued here.
    internal async Task<List<FeedCandidate>> RankCandidatesAsync(
        List<FeedCandidate> candidates,
        Guid viewerUserId,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
        {
            return candidates;
        }

        var candidatePostIds = candidates.Select(candidate => candidate.Post.Id).Distinct().ToArray();
        var creatorIds = candidates.Where(candidate => candidate.Post.ContainerType == PostContainerType.PROFILE)
            .Select(candidate => candidate.Post.AuthorUserId).Distinct().ToArray();
        var sourceKeys = candidates.Where(candidate => candidate.Post.ContainerType is PostContainerType.GROUP or PostContainerType.PAGE)
            .Select(candidate => new SourceKey(candidate.Post.ContainerType, candidate.Post.ContainerId)).Distinct().ToArray();
        var sourceIds = sourceKeys.Select(key => key.Id).Distinct().ToArray();
        var lookbackStart = asOfUtc.AddDays(-options.InteractionLookbackDays);
        var creatorSignals = new Dictionary<Guid, int>();
        var sourceSignals = new Dictionary<SourceKey, int>();

        var reactions = await repository.LoadReactionSignalsAsync(viewerUserId, lookbackStart, asOfUtc, creatorIds, sourceIds, cancellationToken);
        AddSignals(reactions, options.ReactionAffinityWeight, creatorSignals, sourceSignals, creatorIds, sourceKeys);

        var comments = await repository.LoadCommentSignalsAsync(viewerUserId, lookbackStart, asOfUtc, creatorIds, sourceIds, cancellationToken);
        AddSignals(comments, options.CommentAffinityWeight, creatorSignals, sourceSignals, creatorIds, sourceKeys);

        var saves = await repository.LoadSaveSignalsAsync(viewerUserId, lookbackStart, asOfUtc, creatorIds, sourceIds, cancellationToken);
        AddSignals(saves, options.SaveAffinityWeight, creatorSignals, sourceSignals, creatorIds, sourceKeys);

        var shares = await repository.LoadShareSignalsAsync(viewerUserId, lookbackStart, asOfUtc, creatorIds, sourceIds, cancellationToken);
        AddSignals(shares, options.ShareAffinityWeight, creatorSignals, sourceSignals, creatorIds, sourceKeys);

        var sourcePosts = await repository.LoadSourceActivityAsync(viewerUserId, lookbackStart, asOfUtc, sourceIds, cancellationToken);
        foreach (var sourcePost in sourcePosts)
        {
            var key = new SourceKey(sourcePost.ContainerType, sourcePost.ContainerId);
            if (sourceKeys.Contains(key)) Add(sourceSignals, key, sourcePost.Count * options.CommentAffinityWeight);
        }

        var watches = await repository.LoadWatchSignalsAsync(viewerUserId, lookbackStart, asOfUtc, creatorIds, options.ReelStrongCompletionThreshold, cancellationToken);
        var watchSignals = watches.ToDictionary(
            watch => watch.AuthorUserId,
            watch => Math.Clamp(
                watch.StrongCount * options.ReelCompletionWeight - watch.EarlyExitCount * options.ReelEarlyExitPenalty,
                -options.ReelWatchAffinityCap,
                options.ReelWatchAffinityCap));

        var reactionEngagement = await repository.LoadReactionEngagementAsync(candidatePostIds, asOfUtc, cancellationToken);
        var commentEngagement = await repository.LoadCommentEngagementAsync(candidatePostIds, asOfUtc, cancellationToken);
        var shareEngagement = await repository.LoadShareEngagementAsync(candidatePostIds, asOfUtc, cancellationToken);

        var scoreTicksPerPoint = (long)options.FreshnessHoursPerPoint * TimeSpan.TicksPerHour;
        return candidates.Select(candidate =>
        {
            var post = candidate.Post;
            var creatorAffinity = post.ContainerType == PostContainerType.PROFILE
                ? Math.Min(options.CreatorAffinityCap, creatorSignals.GetValueOrDefault(post.AuthorUserId))
                : 0;
            var sourceAffinity = post.ContainerType is PostContainerType.GROUP or PostContainerType.PAGE
                ? Math.Min(options.SourceAffinityCap, sourceSignals.GetValueOrDefault(new SourceKey(post.ContainerType, post.ContainerId)))
                : 0;
            var watchAffinity = post.ContainerType == PostContainerType.PROFILE
                ? watchSignals.GetValueOrDefault(post.AuthorUserId)
                : 0;
            var engagement = Math.Min(options.EngagementNormalizationCap, reactionEngagement.GetValueOrDefault(post.Id)) * options.ReactionEngagementWeight +
                Math.Min(options.EngagementNormalizationCap, commentEngagement.GetValueOrDefault(post.Id)) * options.CommentEngagementWeight +
                Math.Min(options.EngagementNormalizationCap, shareEngagement.GetValueOrDefault(post.Id)) * options.ShareEngagementWeight;
            var score = (candidate.BaseAffinity + creatorAffinity + sourceAffinity + watchAffinity) * scoreTicksPerPoint +
                (long)engagement * options.EngagementMinutesPerPoint * TimeSpan.TicksPerMinute -
                (asOfUtc.Ticks - candidate.CreatedAtUtc.Ticks);
            return candidate with { Score = score };
        }).ToList();
    }

    private static void AddSignals(
        IReadOnlyList<FeedRepository.InteractionAggregate> aggregates,
        int weight,
        Dictionary<Guid, int> creatorSignals,
        Dictionary<SourceKey, int> sourceSignals,
        IReadOnlyCollection<Guid> creatorIds,
        IReadOnlyCollection<SourceKey> sourceKeys)
    {
        foreach (var aggregate in aggregates)
        {
            var amount = aggregate.Count * weight;
            if (creatorIds.Contains(aggregate.AuthorUserId)) Add(creatorSignals, aggregate.AuthorUserId, amount);
            var source = new SourceKey(aggregate.ContainerType, aggregate.ContainerId);
            if (sourceKeys.Contains(source)) Add(sourceSignals, source, amount);
        }
    }

    private static void Add<TKey>(Dictionary<TKey, int> values, TKey key, int amount) where TKey : notnull =>
        values[key] = values.GetValueOrDefault(key) + amount;

    private sealed record SourceKey(PostContainerType ContainerType, Guid Id);
}

internal sealed record FeedCandidate(
    Post Post,
    PostShare? Share,
    DateTimeOffset CreatedAtUtc,
    Guid SortId,
    long Score,
    bool IsSuggested,
    int BaseAffinity = 0);
