using Fookbase.Api.Modules.Notifications.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Repositories;

public sealed class PushDevicesRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PushDevice>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<PushDevice?> FindDeviceAsync(string token, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.ExpoPushToken == token, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<PushDevice?> FindDeviceForUnregisterZolaDeviceAsync(
        Guid userId,
        string token,
        CancellationToken cancellationToken) =>
        FindAsync(
            item => item.UserId == userId && item.ExpoPushToken == token, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<List<PushDevice>> LoadDevicesAsync(
        IReadOnlyCollection<Guid> recipientUserIds,
        CancellationToken cancellationToken) =>
        dbContext.PushDevices
            .Where(device => recipientUserIds.Contains(device.UserId) && device.DisabledAtUtc == null)
            .ToListAsync(cancellationToken);

    internal Task<List<PushDeliveryReceipt>> LoadReceiptsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.PushDeliveryReceipts
            .Where(receipt => receipt.CheckedAtUtc == null && receipt.AvailableAtUtc <= now)
            .OrderBy(receipt => receipt.AvailableAtUtc)
            .Take(1_000)
            .ToListAsync(cancellationToken);

    internal Task<Dictionary<Guid, PushDevice>> LoadDevicesWithReceiptsAsync(
        List<PushDeliveryReceipt> receipts,
        CancellationToken cancellationToken) =>
        dbContext.PushDevices.Where(device =>
                receipts.Select(receipt => receipt.PushDeviceId).Contains(device.Id))
            .ToDictionaryAsync(device => device.Id, cancellationToken);

    internal void AddPushDeliveryReceipt(PushDeliveryReceipt item) =>
        dbContext.PushDeliveryReceipts.Add(item);
}
