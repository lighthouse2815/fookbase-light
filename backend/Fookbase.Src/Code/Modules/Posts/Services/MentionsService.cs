using System.Text.RegularExpressions;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class MentionsService(
    MentionsRepository repository,
    PostsRepository postsRepository,
    PostCommentsRepository commentsRepository,
    PostAccessService postAccess,
    NotificationService notificationService,
    FookbaseUnitOfWork unitOfWork)
{
    private const int MaximumMentionsPerContent = 20;

    private static readonly Regex MentionPattern = new(
        @"(?<![\p{L}\p{N}_.-])@(?<username>[A-Za-z0-9_.-]{3,32})(?![A-Za-z0-9_.-])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    internal Task SynchronizePostMentionsAsync(Post post, Guid actorUserId, CancellationToken cancellationToken) =>
        SynchronizeMentionsAsync(NotificationEntityType.POST, post.Id, post.Content, actorUserId, post, cancellationToken);

    public async Task SynchronizeCommentMentionsAsync(
        Guid commentId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var comment = await commentsRepository.FindActiveCommentForUpdateAsync(commentId, cancellationToken);
        if (comment is null)
        {
            return;
        }

        var post = await postsRepository.FindActivePostAsync(comment.PostId, cancellationToken);
        if (post is null)
        {
            return;
        }

        await SynchronizeMentionsAsync(
            NotificationEntityType.COMMENT, comment.Id, comment.Content, actorUserId, post, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task SynchronizeMentionsAsync(
        NotificationEntityType entityType,
        Guid sourceId,
        string content,
        Guid actorUserId,
        Post accessiblePost,
        CancellationToken cancellationToken)
    {
        var isPost = entityType == NotificationEntityType.POST;
        HashSet<Guid> previouslyMentioned;
        if (isPost)
        {
            var existing = await repository.LoadPostMentionsForUpdateAsync(sourceId, cancellationToken);
            previouslyMentioned = existing.Select(mention => mention.MentionedUserId).ToHashSet();
            await repository.DeleteManyAsync(existing, cancellationToken: cancellationToken);
        }
        else
        {
            var existing = await repository.LoadCommentMentionsForUpdateAsync(sourceId, cancellationToken);
            previouslyMentioned = existing.Select(mention => mention.MentionedUserId).ToHashSet();
            await repository.RemoveCommentMentionsAsync(existing);
        }

        var parsed = ParseMentions(content);
        if (parsed.Count == 0)
        {
            return;
        }

        var requestedUsernames = parsed.Select(mention => mention.Username.ToLowerInvariant()).Distinct().ToArray();
        var profiles = await (await repository.QueryMentionedProfilesAsync(requestedUsernames))
            .Select(user => new MentionedProfile(user.Id, user.UserName!))
            .ToListAsync(cancellationToken);
        var profileByUsername = profiles.ToDictionary(profile => profile.Username, StringComparer.OrdinalIgnoreCase);
        var viewerByTarget = new Dictionary<Guid, PostViewerContext>();
        var canAccessByTarget = new Dictionary<Guid, bool>();
        var resolved = new List<ResolvedMention>();
        foreach (var mention in parsed)
        {
            if (!profileByUsername.TryGetValue(mention.Username, out var profile))
            {
                continue;
            }

            if (!viewerByTarget.TryGetValue(profile.UserId, out var targetViewer))
            {
                targetViewer = await postAccess.CreateViewerContextAsync(profile.UserId, cancellationToken);
                viewerByTarget[profile.UserId] = targetViewer;
                canAccessByTarget[profile.UserId] = await postAccess.CanViewNonEventPostAsync(
                    accessiblePost, targetViewer, cancellationToken);
            }

            if (!canAccessByTarget[profile.UserId] || targetViewer.BlockedUserIds.Contains(actorUserId))
            {
                continue;
            }

            resolved.Add(new(profile.UserId, mention.StartIndex, mention.Length));
        }

        if (isPost)
        {
            await repository.InsertManyAsync(
                resolved.Select(mention => new PostMention(sourceId, mention.UserId, mention.StartIndex, mention.Length)),
                cancellationToken: cancellationToken);
        }
        else
        {
            await repository.AddCommentMentionsAsync(resolved.Select(mention => new CommentMention(
                sourceId, mention.UserId, mention.StartIndex, mention.Length)));
        }

        var notificationType = isPost
            ? NotificationType.POST_MENTION
            : NotificationType.COMMENT_MENTION;
        var notifications = new List<Notification>();
        foreach (var recipientUserId in resolved.Select(mention => mention.UserId).Distinct()
                     .Where(userId => !previouslyMentioned.Contains(userId)))
        {
            var notification = await notificationService.QueueAsync(
                recipientUserId, actorUserId, notificationType, entityType, sourceId, cancellationToken);
            if (notification is not null)
            {
                notifications.Add(notification);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var notification in notifications)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }
    }

    private static List<ParsedMention> ParseMentions(string content) =>
        MentionPattern.Matches(content)
            .Take(MaximumMentionsPerContent)
            .Select(match => new ParsedMention(match.Groups["username"].Value, match.Index, match.Length))
            .ToList();

    private sealed record ParsedMention(string Username, int StartIndex, int Length);
    private sealed record ResolvedMention(Guid UserId, int StartIndex, int Length);
    private sealed record MentionedProfile(Guid UserId, string Username);
}
