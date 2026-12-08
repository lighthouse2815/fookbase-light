using System.Text.Json.Serialization;

namespace Fookbase.Api.Modules.Identity.DTOs.Responses;

[JsonDerivedType(typeof(AuthenticationResponse))]
[JsonDerivedType(typeof(BrowserAuthenticationResponse))]
[JsonDerivedType(typeof(TwoFactorChallengeResponse))]
public abstract record LoginResponse;
