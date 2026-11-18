using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace FashionStore.Services;

public class EmailOptions
{
    public const string SectionName = "Email";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string From { get; set; } = "no-reply@luxethread.local";
    public string FromName { get; set; } = "LuxeThread";
}

public interface IAppEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody);
}

/// <summary>Sends via SMTP. If no Host is configured (typical in development) the email is written
/// to the console log instead, so you can copy the password-reset link from there.</summary>
public class SmtpEmailSender : IAppEmailSender
{
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;

    public SmtpEmailSender(IOptions<EmailOptions> options, ILogger<SmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        if (string.IsNullOrWhiteSpace(_options.Host))
        {
            _logger.LogWarning("SMTP is not configured. Email to {To} | {Subject}\n{Body}", to, subject, htmlBody);
            return;
        }

        using var message = new MailMessage
        {
            From = new MailAddress(_options.From, _options.FromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true
        };
        message.To.Add(to);

        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            EnableSsl = _options.EnableSsl,
            Credentials = string.IsNullOrEmpty(_options.User) ? null : new NetworkCredential(_options.User, _options.Password)
        };
        await client.SendMailAsync(message);
    }
}
