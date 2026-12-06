using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.DTOs.Requests;

public sealed record ChangeUsernameRequest([Required, TrimmedStringLength(256)] string Username);

public sealed record StartEmailChangeRequest([Required, TrimmedStringLength(256), EmailAddress] string Email);

public sealed record StartPhoneChangeRequest([Required, TrimmedStringLength(32), EmailOrPhoneNumber] string PhoneNumber);

public sealed record VerifyContactChangeRequest([Required, StringLength(6, MinimumLength = 6)] string Code);
