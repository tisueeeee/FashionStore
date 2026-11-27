namespace FashionStore.Options;

/// <summary>
/// Configuration for Cloudflare Turnstile bot detection and anti-abuse verification.
/// </summary>
public class TurnstileOptions
{
    public const string SectionName = "Turnstile";

    /// <summary>Public site key used by the client-side widget.</summary>
    public string SiteKey { get; set; } = "";

    /// <summary>Private secret key used for server-side verification.</summary>
    public string SecretKey { get; set; } = "";

    /// <summary>Master switch to enable or disable bot verification.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>True if both SiteKey and SecretKey have been configured.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(SiteKey) && !string.IsNullOrWhiteSpace(SecretKey);
}
