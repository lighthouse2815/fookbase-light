namespace Fookbase.Api.Modules.Media.DTOs.Responses;

public sealed record CloudVideoRenditions(string VideoUrl, string PosterUrl, long DurationMs, int Width, int Height);
