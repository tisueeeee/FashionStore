using FashionStore.Options;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public interface ILocalTime
{
    DateTime Now { get; }
    DateTime ToUtc(DateTime local);
    DateTime ToLocal(DateTime utc);
}

public class LocalTime : ILocalTime
{
    private readonly TimeSpan _offset;
    public LocalTime(IOptions<AppOptions> options) => _offset = TimeSpan.FromHours(options.Value.UtcOffsetHours);

    public DateTime Now => DateTime.SpecifyKind(DateTime.UtcNow + _offset, DateTimeKind.Unspecified);
    public DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local - _offset, DateTimeKind.Utc);
    public DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc + _offset, DateTimeKind.Unspecified);
}
