using Fookbase.Api.Modules.Memories.Mappers;
using Fookbase.Api.Modules.Memories.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;

namespace Fookbase.Api.Modules.Memories.Services;

public sealed class MemoriesService(
    PostsRepository postsRepository,
    PostResponseLoader postResponses)
{
    public async Task<MemoryTodayResponse> GetTodayAsync(
        Guid ownerUserId, 
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var posts = await postsRepository.LoadMemoryPostsAsync(
            ownerUserId,
            today,
            cancellationToken);

        var items = await postResponses.LoadResponsesAsync(
            posts,
            ownerUserId, 
            cancellationToken);

        var years = posts.Zip(items)
            .GroupBy(item => item.First.CreatedAtUtc.Year)
            .OrderByDescending(group => group.Key)
            .Select(group => 
                MemoriesMapper.ToYearResponse(
                    group, 
                    today.Year - group.Key, 
                    group.Select(item => item.Second).ToList()))
            .ToList();

        return new MemoryTodayResponse($"{today.Month:D2}-{today.Day:D2}", years);
    }
}
