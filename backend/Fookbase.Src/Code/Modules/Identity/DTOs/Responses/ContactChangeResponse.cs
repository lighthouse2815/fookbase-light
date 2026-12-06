namespace Fookbase.Api.Modules.Identity.DTOs.Responses;

public sealed record ContactChangeResponse(Guid ChallengeId, string VerificationChannel, DateTimeOffset ExpiresAtUtc, bool RequiresCurrentVerification);
