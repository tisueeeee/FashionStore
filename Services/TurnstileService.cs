using System.Text.Json;
using System.Text.Json.Serialization;
using FashionStore.Options;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public interface ITurnstileService
{
    bool IsConfigured { get; }
    bool IsEnabled { get; }
    string SiteKey { get; }

    /// <summary>
    /// Verifies the Cloudflare Turnstile token submitted by the browser.
    /// Returns true if valid, or if Turnstile is disabled / not yet configured in development.
    /// </summary>
    Task<bool> VerifyTokenAsync(string? token, string? remoteIp = null);
}

public class TurnstileService : ITurnstileService
{
    private const string VerifyEndpoint = "https://challenges.cloudflare.com/turnstile/v0/siteverify";
    private readonly HttpClient _http;
    private readonly TurnstileOptions _options;
    private readonly ILogger<TurnstileService> _logger;

    public TurnstileService(HttpClient http, IOptions<TurnstileOptions> options, ILogger<TurnstileService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _http.Timeout = TimeSpan.FromSeconds(10);
    }

    public bool IsConfigured => _options.IsConfigured;
    public bool IsEnabled => _options.Enabled;
    public string SiteKey => _options.SiteKey;

    public async Task<bool> VerifyTokenAsync(string? token, string? remoteIp = null)
    {
        // 1. If feature is disabled by configuration, pass through.
        if (!_options.Enabled)
        {
            _logger.LogDebug("Turnstile verification skipped: feature is disabled.");
            return true;
        }

        // 2. If keys are not configured yet, log a warning and allow the request so local dev is not blocked.
        if (!_options.IsConfigured)
        {
            _logger.LogWarning("Turnstile is enabled but SiteKey / SecretKey are not configured in appsettings.json. Verification bypassed.");
            return true;
        }

        // 3. If keys are configured, token is strictly required.
        if (string.IsNullOrWhiteSpace(token))
        {
            _logger.LogWarning("Turnstile verification failed: missing or empty cf-turnstile-response token from client.");
            return false;
        }

        try
        {
            var formValues = new Dictionary<string, string>
            {
                ["secret"] = _options.SecretKey,
                ["response"] = token
            };

            if (!string.IsNullOrWhiteSpace(remoteIp))
            {
                formValues["remoteip"] = remoteIp;
            }

            using var content = new FormUrlEncodedContent(formValues);
            var response = await _http.PostAsync(VerifyEndpoint, content);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Cloudflare Turnstile API returned HTTP status {StatusCode}", response.StatusCode);
                return false;
            }

            var json = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<TurnstileVerifyResponse>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (result == null || !result.Success)
            {
                var errorCodes = result?.ErrorCodes != null ? string.Join(", ", result.ErrorCodes) : "unknown_error";
                _logger.LogWarning("Turnstile verification rejected token. Errors: {Errors}", errorCodes);
                return false;
            }

            _logger.LogInformation("Turnstile verification succeeded for hostname: {Hostname}", result.Hostname);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error occurred during Cloudflare Turnstile verification.");
            // On catastrophic connectivity failure to Cloudflare, fail closed for security (or log and return false)
            return false;
        }
    }
}

public class TurnstileVerifyResponse
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("error-codes")]
    public List<string>? ErrorCodes { get; set; }

    [JsonPropertyName("challenge_ts")]
    public string? ChallengeTs { get; set; }

    [JsonPropertyName("hostname")]
    public string? Hostname { get; set; }

    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("cdata")]
    public string? Cdata { get; set; }
}
