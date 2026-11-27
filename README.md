# FashionStore

## Configuration
Before running the application for local development, copy or rename `appsettings.Example.json` to `appsettings.json`:

```bash
# Rename or copy the example configuration file
cp appsettings.Example.json appsettings.json
```
*(On Windows PowerShell: `Copy-Item appsettings.Example.json appsettings.json` or manually rename `appsettings.Example.json` to `appsettings.json`)*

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
## Local Environment Setup (Stripe API)

This project integrates Stripe for payments. Before running the project locally, please configure User Secrets. **DO NOT commit real API keys to the repository.**

1. Log in to the Stripe Dashboard (https://dashboard.stripe.com/).
2. Toggle on "Test mode" in the top right corner, then navigate to **Developers -> API keys** to get your test keys.
3. Open a terminal in the project root directory (the `FashionStore` folder) and run the following commands to configure your local environment variables:

```bash
dotnet add package Stripe.net
dotnet user-secrets set "Stripe:SecretKey" "sk_test_..."
dotnet user-secrets set "Stripe:PublishableKey" "pk_test_..."
```
Keys: Stripe dashboard -> Developers -> API keys (switch on "Test mode").

### Webhook (marks orders paid even if the buyer closes the tab)
## Setup Stripe CLI (For Local Webhook Testing)
Since we need to receive payment success notifications locally, you must use the Stripe CLI.

1. Go to the Stripe CLI GitHub Releases page.
2. Download the latest Windows zip file (e.g., stripe_X.X.X_windows_x86_64.zip).
3. Extract the zip and place the stripe.exe file directly into the FashionStore project root directory.
4. Important: Ensure stripe.exe is added to your .gitignore file so it doesn't get pushed to GitHub.

## Authenticate and Listen for Events
Open the Developer PowerShell in Visual Studio

1. Log in to Stripe:

```bash
.\stripe login
```
(Press Enter to open the browser and authorize the CLI).

2. Start listening to Webhook events:

```bash
.\stripe listen --forward-to http://localhost:5080/stripe/webhook --events checkout.session.completed
```
(Note: If your local port is not 5000, please change it accordingly).

3. Configure the Webhook Secret:
After running the listen command, the terminal will output a webhook signing secret starting with whsec_.... Keep the terminal running, open a new terminal tab, and run:

```bash
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..."
```
Without the webhook the payment is still confirmed when the buyer returns from Stripe (success page),
but the webhook is what makes it reliable in real life.

Test card: 4242 4242 4242 4242, any future expiry, any CVC.

## Import the old PHP data 
1. Start the app once (`dotnet run`) so the database and roles exist, then stop it.
2. Open `LegacyImport/legacy_import.sql` in Visual Studio (File > Open), connect it to the `FashionStore`
   database in (localdb)\MSSQLLocalDB and run it. Running it twice is harmless.
3. `LegacyImport/legacy_vendor_accounts.csv` holds the temporary password of each imported shop owner.
   Each owner can change it under Profile > Change my password. Delete the csv afterwards.

## Vendor Account 
Shop	         | Login email	                        | Temporary password
Hype	         | hype@legacy.luxethread.local	      | SIlzI6MCqJRn
Stone Island	| stone-island@legacy.luxethread.local	| B3Lk9xs0WE9f
Balenciaga   	| balenciaga@legacy.luxethread.local	| Rl5JES9pah53
STAUD         	| staud@legacy.luxethread.local	      | qAxaoNjCqp1Q
DÔEN	         | doen@legacy.luxethread.local	      | Qg1Xp9b3iSix
