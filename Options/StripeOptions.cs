namespace FashionStore.Options;

/// <summary>Keep real keys in user-secrets / environment variables, never in appsettings.json.</summary>
public class StripeOptions
{
    public const string SectionName = "Stripe";
    public string SecretKey { get; set; } = "";
    public string PublishableKey { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
}
