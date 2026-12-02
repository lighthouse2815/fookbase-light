namespace Fookbase.Api.Modules.Posts.Repositories;

internal sealed record ContentMentionRow(Guid SourceId, Guid UserId, int StartIndex, int Length);
