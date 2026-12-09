namespace Fookbase.Api.Modules.Identity.DTOs.Responses;

public sealed record ContactChangeResponse(Guid OtpId, string VerificationChannel, DateTimeOffset ExpiresAtUtc);
