namespace Fookbase.Api.Modules.Identity.DTOs.Responses;

public sealed record ContactChangeResponse(string VerificationChannel, DateTimeOffset ExpiresAtUtc, bool RequiresCurrentVerification);
