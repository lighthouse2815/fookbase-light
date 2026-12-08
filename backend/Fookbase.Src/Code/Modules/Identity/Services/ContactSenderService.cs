using System.Net;
using System.Net.Mail;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class ContactSenderService(
    IHttpClientFactory httpClientFactory,
    EmailOptions emailOptions,
    SmsOptions smsOptions)
{
    public async Task SendEmailAsync(
        string recipientEmail,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken = default)
    {
        if (!emailOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.EMAIL_UNAVAILABLE);
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var message = new MailMessage
        {
            From = new MailAddress(emailOptions.FromAddress, emailOptions.FromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true,
            To = { recipientEmail }
        };

        using var client = new SmtpClient(emailOptions.Host, emailOptions.Port)
        {
            EnableSsl = emailOptions.UseSsl,
            Credentials = new NetworkCredential(emailOptions.Username, emailOptions.Password)
        };

        var sendTask = client.SendMailAsync(message);
        await sendTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (sendTask.Exception?.InnerException is SmtpException failure)
        {
            throw new BusinessException(ErrorCode.EMAIL_UNAVAILABLE, innerException: failure);
        }

        await sendTask;
    }

    public async Task SendSmsAsync(
        string phoneNumber,
        string message,
        CancellationToken cancellationToken = default)
    {
        if (!smsOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.SMS_UNAVAILABLE);
        }

        using var client = httpClientFactory.CreateClient(nameof(ContactSenderService));

        using var response = await client.PostAsJsonAsync(
            string.Empty,
            new { to = phoneNumber, message },
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new BusinessException(ErrorCode.SMS_DELIVERY_UNAVAILABLE);
        }
    }

    public async Task SendOtpAsync(
        ContactIdentifier contact,
        string code,
        CancellationToken cancellationToken = default)
    {
        var sendTask = contact.Kind switch
        {
            ContactKind.EMAIL => SendEmailAsync(
                contact.Value,
                "Fookbase verification code",
                $"<p>mã xác nhận fookbase của chú là  <strong>{code}</strong>.</p>",
                cancellationToken),
            ContactKind.PHONE => SendSmsAsync(
                contact.Value,
                $"Ma xac nhan Fookbase cua ban la: {code}",
                cancellationToken),
            _ => throw new BusinessException(ErrorCode.UNSUPPORTED_CONTACT_KIND)
        };

        await sendTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        if (sendTask.Exception is { } failure)
        {
            throw new BusinessException(
                contact.Kind == ContactKind.EMAIL ? ErrorCode.EMAIL_DELIVERY_UNAVAILABLE : ErrorCode.SMS_DELIVERY_UNAVAILABLE,
                innerException: failure.InnerException);
        }

        // Propagate cancellation after handling delivery failures.
        await sendTask;
    }

    public Task SendPasswordResetLinkAsync(
        string email,
        string token,
        CancellationToken cancellationToken = default)
    {
        var resetUrl = $"{emailOptions.FrontendBaseUrl.TrimEnd('/')}/login?mode=reset&email={WebUtility.UrlEncode(email)}&token={WebUtility.UrlEncode(token)}";

        return SendEmailAsync(
            email,
            "Đặt lại mật khẩu Fookbase của chú",
            $"<p>Bọn anh nhận được yêu cầu đặt lại mật khẩu Fookbase của chú.</p><p><a href=\"{resetUrl}\">Đặt lại mật khẩu</a></p><p>If you did not request this, you can ignore this email.</p>",
            cancellationToken);
    }
}
