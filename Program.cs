using FashionStore.Data;
using FashionStore.Models.Entities;
using FashionStore.Options;
using FashionStore.Services;
using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
AppDomain.CurrentDomain.SetData("DataDirectory",
    Path.Combine(builder.Environment.ContentRootPath, "App_Data"));

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.Configure<ShippingOptions>(builder.Configuration.GetSection(ShippingOptions.SectionName));
builder.Services.Configure<InstallmentOptions>(builder.Configuration.GetSection(InstallmentOptions.SectionName));
builder.Services.Configure<StripeOptions>(builder.Configuration.GetSection(StripeOptions.SectionName));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection(EmailOptions.SectionName));
builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.SectionName));
builder.Services.Configure<RefundOptions>(builder.Configuration.GetSection(RefundOptions.SectionName));
builder.Services.Configure<TurnstileOptions>(builder.Configuration.GetSection(TurnstileOptions.SectionName));

builder.Services.AddIdentity<ApplicationUser, ApplicationRole>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedEmail = true;
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.AllowedForNewUsers = true;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

// Accept old PHP bcrypt hashes and upgrade them on first login (must come after AddIdentity).
builder.Services.AddScoped<IPasswordHasher<ApplicationUser>, LegacyPasswordHasher>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    // on a real site the login cookie must only travel over HTTPS
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// Role / deactivation changes reach logged-in users within a minute.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.AddScoped<IActivityLogger, ActivityLogger>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<ICheckoutService, CheckoutService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IOrderNotifier, OrderNotifier>();
builder.Services.AddScoped<IRefundWorkflow, RefundWorkflow>();

// Session keeps the promo codes and address a buyer typed during checkout.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromMinutes(30); // 30-minute idle window reduces exposure of abandoned sessions
    o.Cookie.Name = builder.Environment.IsDevelopment() ? ".FashionStore.Session" : "__Host-FashionStore.Session";
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddScoped<ISecurityTokenService, SecurityTokenService>();
builder.Services.AddScoped<IVendorOnboardingService, VendorOnboardingService>();
builder.Services.AddScoped<IAppEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<IImageStorage, ImageStorage>();
builder.Services.AddScoped<IDocumentStorage, DocumentStorage>();
builder.Services.AddSingleton<ILocalTime, LocalTime>();
builder.Services.AddHttpClient<ITurnstileService, TurnstileService>();
builder.Services.AddHostedService<StockReservationCleanupService>();

// CSRF protection on every POST (the Stripe webhook in step 5 will opt out explicitly).
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));

Money.Symbol = builder.Configuration["App:CurrencySymbol"] ?? "RM";
// fully qualified on purpose: "using Stripe;" would clash with our ShippingOptions / CheckoutService names
Stripe.StripeConfiguration.ApiKey = builder.Configuration["Stripe:SecretKey"];

var app = builder.Build();

// Catch anything that slips past normal error handling (e.g. a stale CSRF token on an old tab)
// and send the person home instead of a blank browser error page.
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception) when (!context.Response.HasStarted)
    {
        context.Response.Clear();
        context.Response.StatusCode = 400;
        context.Response.Redirect("/Home/Status?code=400");
        return;
    }

    if (!context.Response.HasStarted && context.Response.StatusCode == 400)
    {
        context.Response.Redirect("/Home/Status?code=400");
    }
});

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    // Creates / updates the database automatically while developing.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

await IdentitySeeder.SeedAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");

// basic browser-side protections on every response
app.Use(async (context, next) =>
{
    var h = context.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";                      // do not guess file types
    h["X-Frame-Options"] = "DENY";                                // nobody can put the site in an iframe (clickjacking)
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

app.UseHttpsRedirection();
app.UseStaticFiles();
// Fixed culture so prices / dates are always read as 149.99 and 2026-11-15, whatever the server's regional settings.
var culture = new CultureInfo("en-US");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = new List<CultureInfo> { culture },
    SupportedUICultures = new List<CultureInfo> { culture }
});

app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Run();
