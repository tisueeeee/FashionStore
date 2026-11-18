using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Options;
using FashionStore.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Stripe;

namespace FashionStore.Controllers;

/// <summary>Stripe calls this when a payment finishes. It is the authoritative "the money arrived" signal.
/// The request is checked with Stripe's signature, so nobody else can fake a payment.</summary>
public class StripeWebhookController : Controller
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;
    private readonly StripeOptions _stripe;
    private readonly ILogger<StripeWebhookController> _logger;

    public StripeWebhookController(AppDbContext db, IPaymentService payments, IOptions<StripeOptions> stripe,
        ILogger<StripeWebhookController> logger)
    {
        _db = db;
        _payments = payments;
        _stripe = stripe.Value;
        _logger = logger;
    }

    [AllowAnonymous]
    [IgnoreAntiforgeryToken] // Stripe is not a browser; the signature below is the protection
    [HttpPost("stripe/webhook")]
    public async Task<IActionResult> Receive()
    {
        if (string.IsNullOrWhiteSpace(_stripe.WebhookSecret)) return StatusCode(503, "Webhook secret is not configured.");

        var json = await new StreamReader(Request.Body).ReadToEndAsync();
        Event stripeEvent;
        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, Request.Headers["Stripe-Signature"], _stripe.WebhookSecret,
                throwOnApiVersionMismatch: false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Rejected a webhook with a bad signature");
            return BadRequest();
        }

        // Stripe may deliver the same event twice: ignore repeats.
        if (await _db.ProcessedStripeEvents.AnyAsync(e => e.EventId == stripeEvent.Id)) return Ok();

        try
        {
            await _payments.HandleWebhookEventAsync(stripeEvent);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Webhook {EventId} ({Type}) failed", stripeEvent.Id, stripeEvent.Type);
            return StatusCode(500); // Stripe will retry later
        }

        _db.ProcessedStripeEvents.Add(new ProcessedStripeEvent { EventId = stripeEvent.Id });
        try { await _db.SaveChangesAsync(); } catch (DbUpdateException) { /* a parallel delivery recorded it first */ }
        return Ok();
    }
}
