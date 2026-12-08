using Fookbase.Api.Modules.Mobile.Repositories;
using System.Text.Json;
using Fookbase.Api.Modules.Mobile.Config;
using Fookbase.Api.Modules.Mobile.DTOs.Requests;
using Fookbase.Api.Modules.Mobile.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Mobile.Services;

public sealed class PushNotificationService(
    PushDevicesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IHttpClientFactory httpClientFactory,
    PushNotificationOptions options,
    TimeProvider timeProvider,
    ILogger<PushNotificationService> logger)
{
    public async Task RegisterDeviceAsync(Guid userId, PushTokenRequest request, CancellationToken cancellationToken = default)
    {
        var token = request.Token;

        var now = timeProvider.GetUtcNow();
        var device = await repository.FindDeviceAsync(token, cancellationToken);
        if (device is null)
        {
            await repository.InsertAsync(new PushDevice(Guid.NewGuid(), userId, token, now), cancellationToken: cancellationToken);
        }
        else
        {
            device.Register(userId, now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task UnregisterDeviceAsync(Guid userId, PushTokenRequest request, CancellationToken cancellationToken = default)
    {
        var token = request.Token;

        var device = await repository.FindDeviceForUserAsync(userId, token, cancellationToken);
        if (device is null)
        {
            return;
        }

        device.Disable(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task SendMessageAsync(
        IReadOnlyCollection<Guid> recipientUserIds,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        if (!options.Enabled || recipientUserIds.Count == 0)
        {
            return;
        }

        try
        {
            var devices = await repository.LoadDevicesAsync(recipientUserIds, cancellationToken);
            if (devices.Count == 0)
            {
                return;
            }

            var messages = devices.Select(device => new ExpoPushMessage(
                device.ExpoPushToken,
                "Tin nhắn mới",
                "Bạn có một tin nhắn mới.",
                "default",
                new { conversationId })).ToArray();
            using var response = await httpClientFactory.CreateClient("expo-push")
                .PostAsJsonAsync(options.ExpoPushApiUrl, messages, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Expo push request failed with status {StatusCode}.", response.StatusCode);
                return;
            }

            using var payload = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
            if (!payload.RootElement.TryGetProperty("data", out var tickets) || tickets.ValueKind != JsonValueKind.Array)
            {
                logger.LogWarning("Expo push response did not include ticket data.");
                return;
            }

            var now = timeProvider.GetUtcNow();
            foreach (var (device, ticket) in devices.Zip(tickets.EnumerateArray()))
            {
                if (HasError(ticket, "DeviceNotRegistered"))
                {
                    device.Disable(now);
                    continue;
                }

                if (ticket.TryGetProperty("status", out var status) && status.GetString() == "ok" &&
                    ticket.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(id.GetString()))
                {
                    repository.AddPushDeliveryReceipt(new PushDeliveryReceipt(
                        Guid.NewGuid(), device.Id, id.GetString()!, now.AddMinutes(15)));
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or DbUpdateException)
        {
            logger.LogWarning(exception, "Expo push delivery failed; persisted messages remain available to the recipient.");
        }
    }

    public async Task CheckReceiptsAsync(CancellationToken cancellationToken = default)
    {
        if (!options.Enabled)
        {
            return;
        }

        try
        {
            var now = timeProvider.GetUtcNow();
            var receipts = await repository.LoadReceiptsAsync(now, cancellationToken);
            if (receipts.Count == 0)
            {
                return;
            }

            using var response = await httpClientFactory.CreateClient("expo-push")
                .PostAsJsonAsync(options.ExpoPushReceiptsUrl,
                    new { ids = receipts.Select(receipt => receipt.ExpoReceiptId).ToArray() }, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Expo receipt request failed with status {StatusCode}.", response.StatusCode);
                return;
            }

            using var payload = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
            if (!payload.RootElement.TryGetProperty("data", out var result) || result.ValueKind != JsonValueKind.Object)
            {
                logger.LogWarning("Expo receipt response did not include receipt data.");
                return;
            }

            var devices = await repository.LoadDevicesWithReceiptsAsync(receipts, cancellationToken);
            foreach (var receipt in receipts)
            {
                if (!result.TryGetProperty(receipt.ExpoReceiptId, out var item))
                {
                    if (receipt.CheckAttempts >= 12)
                    {
                        receipt.MarkChecked(now);
                    }
                    else
                    {
                        receipt.RetryAt(now.AddMinutes(5));
                    }
                    continue;
                }

                receipt.MarkChecked(now);
                if (HasError(item, "DeviceNotRegistered") && devices.TryGetValue(receipt.PushDeviceId, out var device))
                {
                    device.Disable(now);
                }
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or DbUpdateException)
        {
            logger.LogWarning(exception, "Expo push receipt check failed.");
        }
    }

    private static bool HasError(JsonElement item, string expected) =>
        item.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object &&
        details.TryGetProperty("error", out var error) && error.GetString() == expected;
}
