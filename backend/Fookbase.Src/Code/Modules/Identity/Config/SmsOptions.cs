using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.Config;

public sealed class SmsOptions
{
    public bool Enabled { get; init; }

    public string Provider { get; init; } = IdentityModuleConstants.SmsProviders.Traccar;

    public string AccessToken { get; init; } = string.Empty;

    public string BaseUrl { get; init; } = "https://www.traccar.org/sms/";

    public void Validate(bool production)
    {
        if (!Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(AccessToken))
        {
            throw new InvalidOperationException("Phải cấu hình mã truy cập (Sms:AccessToken) khi bật gửi SMS.");
        }

        if (Provider != IdentityModuleConstants.SmsProviders.Traccar)
        {
            throw new InvalidOperationException("Nhà cung cấp SMS (Sms:Provider) phải là Traccar khi bật gửi SMS.");
        }

        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new InvalidOperationException("Địa chỉ dịch vụ SMS (Sms:BaseUrl) phải là URL HTTPS tuyệt đối khi bật gửi SMS.");
        }
    }
}
