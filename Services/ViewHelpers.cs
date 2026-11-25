using FashionStore.Models.Enums;

namespace FashionStore.Services;

public static class Money
{
    /// <summary>Set once at startup from App:CurrencySymbol.</summary>
    public static string Symbol { get; set; } = "RM";

    /// <summary>149.9 -> "RM149.90" (same style as the PHP site).</summary>
    public static string Format(decimal amount) => Symbol + amount.ToString("N2");
}

public static class Stars
{
    /// <summary>4.3 -> "★★★★☆"</summary>
    public static string Text(double rating)
    {
        var filled = (int)Math.Round(rating, MidpointRounding.AwayFromZero);
        filled = Math.Clamp(filled, 0, 5);
        return new string('★', filled) + new string('☆', 5 - filled);
    }
}

public static class TextFormat
{
    /// <summary>"VendorCreated" -> "Vendor created" (for the activity feed).</summary>
    public static string Humanize(string pascal)
    {
        if (string.IsNullOrEmpty(pascal)) return "";
        var spaced = System.Text.RegularExpressions.Regex.Replace(pascal, "(?<!^)([A-Z])", " $1");
        return char.ToUpperInvariant(spaced[0]) + spaced[1..].ToLowerInvariant();
    }

    public static string RefundLabel(RefundRequestStatus status) => status switch
    {
        RefundRequestStatus.PendingVendor => "Waiting for the shop",
        RefundRequestStatus.PendingAdmin => "Admin review",
        RefundRequestStatus.Refunded => "Refunded",
        RefundRequestStatus.RejectedByAdmin => "Rejected",
        _ => "Withdrawn"
    };

    public static string Shorten(string? text, int max)
    {
        var t = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        return t.Length <= max ? t : t[..(max - 1)] + "…";
    }
}
