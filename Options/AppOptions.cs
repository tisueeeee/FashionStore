namespace FashionStore.Options;

public class AppOptions
{
    public const string SectionName = "App";
    /// <summary>Site time zone as a fixed offset from UTC (Malaysia = +8, no daylight saving).
    /// All dates are stored in UTC; this offset is used to show and enter dates.</summary>
    public double UtcOffsetHours { get; set; } = 8;

    /// <summary>Shown in front of prices.</summary>
    public string CurrencySymbol { get; set; } = "RM";
}
