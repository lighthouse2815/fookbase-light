using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class ContactChangeTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    ILogger<DataProtectorTokenProvider<User>> logger)
    : DataProtectorTokenProvider<User>(
        dataProtectionProvider,
        OptionsFactory.Create(new DataProtectionTokenProviderOptions
        {
            Name = ProviderName,
            TokenLifespan = Lifetime
        }),
        logger)
{
    internal const string ProviderName = "Fookbase.ContactChange.v1";
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
}
