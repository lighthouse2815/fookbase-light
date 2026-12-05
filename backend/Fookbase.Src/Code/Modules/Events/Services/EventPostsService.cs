using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventPostsService(
    EventsService eventsService,
    PostsRepository postsRepository,
    EventAccessService eventAccessService,
    PostsService postsService,
    PostResponseLoader postResponseLoader)
{
    public async Task<EventPageResponse<PostResponse>> PostsAsync(
        Guid actorUserId,
        Guid eventId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanViewAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        var (eventPosts, totalCount) = await postsRepository.LoadEventPostsPageAsync(
            eventId,
            offset,
            limit,
            cancellationToken);

        return new EventPageResponse<PostResponse>(
            await postResponseLoader.LoadResponsesAsync(
                eventPosts,
                actorUserId,
                cancellationToken),
            offset,
            limit,
            totalCount);
    }

    public async Task<PostResponse> CreatePostAsync(
        Guid actorUserId,
        Guid eventId,
        CreateEventPostRequest createEventPostRequest,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanPostAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        return await postsService.CreatePostInEventAsync(
            actorUserId,
            eventId,
            createEventPostRequest.Content ?? string.Empty,
            createEventPostRequest.MediaIds ?? [],
            cancellationToken);
    }
}
