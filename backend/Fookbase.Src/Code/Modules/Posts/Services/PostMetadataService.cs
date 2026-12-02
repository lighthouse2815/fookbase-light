using Fookbase.Api.Modules.Posts.Repositories;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostMetadataService(
    PostsRepository postsRepository,
    MentionsService mentionsService,
    HashtagsService hashtagsService,
    FookbaseUnitOfWork unitOfWork)
{
    public async Task SynchronizeAsync(
        Guid postId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var post = await postsRepository.FindActivePostForUpdateAsync(postId, cancellationToken);
        if (post is null)
        {
            return;
        }

        await mentionsService.SynchronizePostMentionsAsync(post, actorUserId, cancellationToken);
        await hashtagsService.SynchronizeAsync(post, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
