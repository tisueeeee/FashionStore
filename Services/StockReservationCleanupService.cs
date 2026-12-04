using FashionStore.Data;
using FashionStore.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace FashionStore.Services;

/// <summary>
/// Background worker that periodically checks for abandoned or expired checkout sessions
/// (e.g. buyer closed browser without completing payment) and releases their held inventory.
/// </summary>
public class StockReservationCleanupService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<StockReservationCleanupService> _logger;

    public StockReservationCleanupService(IServiceProvider services, ILogger<StockReservationCleanupService> logger)
    {
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var payments = scope.ServiceProvider.GetRequiredService<IPaymentService>();

                var now = DateTime.UtcNow;
                var expiredOrders = await db.Orders.AsNoTracking()
                    .Where(o => o.Status == OrderStatus.PendingPayment
                                && o.ReservationExpiresAt != null
                                && o.ReservationExpiresAt < now)
                    .Select(o => new { o.Id, o.OrderNumber })
                    .ToListAsync(stoppingToken);

                foreach (var exp in expiredOrders)
                {
                    _logger.LogInformation("Stock reservation expired for order {OrderNumber} (ID: {OrderId}). Automatically releasing inventory hold.", exp.OrderNumber, exp.Id);
                    await payments.CancelPendingAsync(null, exp.Id);
                }

                // Mark past-due installments as Overdue so buyers see clear reminders in My Orders
                await db.Installments
                    .Where(i => i.Status == InstallmentStatus.Pending
                                && i.DueDate < now
                                && i.InstallmentPlan.Status == InstallmentPlanStatus.Active)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InstallmentStatus.Overdue), stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "An error occurred while cleaning up expired stock reservations.");
            }

            // Run check every 60 seconds
            await Task.Delay(TimeSpan.FromSeconds(60), stoppingToken);
        }
    }
}

