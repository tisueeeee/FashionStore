# FashionStore

## Run
```bash
dotnet restore
dotnet run            # Development: database is created/migrated automatically
```

## First admin
```bash
dotnet user-secrets init
dotnet user-secrets set "SeedAdmin:Password" "Admin12345"
```
admin@fashion.com is created with the Admin + Buyer roles.

## Stripe (test mode)
```bash
dotnet add package Stripe.net
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
dotnet user-secrets set "Stripe:PublishableKey" "pk_test_..."
```
Keys: Stripe dashboard -> Developers -> API keys (switch on "Test mode").

### Webhook (marks orders paid even if the buyer closes the tab)
1. Install the Stripe CLI, then run `stripe login`.
2. In a second terminal: `stripe listen --forward-to http://localhost:5080/stripe/webhook`
3. It prints a signing secret `whsec_...`:
   `dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."` and restart the app.

Without the webhook the payment is still confirmed when the buyer returns from Stripe (success page),
but the webhook is what makes it reliable in real life.

Test card: 4242 4242 4242 4242, any future expiry, any CVC.
