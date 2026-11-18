using FashionStore.Data;
using FashionStore.Models.Entities;

namespace FashionStore.Services;

public interface IActivityLogger
{
    Task LogAsync(int? userId, string action, string? entityType = null, int? entityId = null, string? details = null);
}

/// <summary>Writes the platform activity feed shown on the admin dashboard (step 6).</summary>
public class ActivityLogger : IActivityLogger
{
    private readonly AppDbContext _db;
    public ActivityLogger(AppDbContext db) => _db = db;

    public async Task LogAsync(int? userId, string action, string? entityType = null, int? entityId = null, string? details = null)
    {
        _db.ActivityLogs.Add(new ActivityLog
        {
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Details = details?.Length > 1000 ? details[..1000] : details
        });
        await _db.SaveChangesAsync();
    }
}
