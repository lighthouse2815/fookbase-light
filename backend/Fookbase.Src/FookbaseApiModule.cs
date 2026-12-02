using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.AspNetCore;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Http.ProxyScripting;
using Volo.Abp.Modularity;

namespace Fookbase.Api;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(AbpEntityFrameworkCoreModule))]
public sealed class FookbaseApiModule : AbpModule
{
    public FookbaseApiModule()
    {
        // Fookbase services are registered explicitly in Program.cs.
        SkipAutoServiceRegistration = true;
    }

    public override void PostConfigureServices(ServiceConfigurationContext context)
    {
        // JavaScript proxy generation requires the API description provider from ABP MVC.
        context.Services.RemoveAll<IProxyScriptManager>();
        context.Services.RemoveAll<ProxyScriptManager>();
    }
}
