using Fookbase.Api.Modules.Memories.DTOs.Responses;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Memories.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MemoriesMapper
{
    [MapProperty(nameof(IGrouping<int, (Post, PostResponse)>.Key), nameof(MemoryYearResponse.Year))]
    internal static partial MemoryYearResponse ToYearResponse(
        IGrouping<int, (Post Post, PostResponse Response)> group, int yearsAgo, IReadOnlyList<PostResponse> items);
}
