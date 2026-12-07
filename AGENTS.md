# BarberLoyalty

Digital loyalty card for one barbershop, replacing paper cards. Customers install it as a Progressive Web App (PWA) on iPhone and Android. The shop owner is the only admin and uses it on a tablet or phone at the counter.

## Stack

- .NET 11, ASP.NET Core MVC. One web project, `BarberLoyalty.Web`, for customer and admin pages
- Tests: `BarberLoyalty.Tests` (xUnit)
- Entity Framework Core. SQL Server LocalDB in development, Azure SQL in production
- ASP.NET Core Identity (the solution comes from the MVC template with Individual Accounts)
- QRCoder to generate QR codes
- `barcode-detector` (npm) to scan in the browser. Do not use `html5-qrcode`
- SignalR for the live result on the admin screen
- Hosting: Azure App Service with a custom domain, HTTPS only

## Card rules

- Visits 1 to 7 each add one point.
- When a card has 7 points, the next accepted scan is a free visit (free haircut plus a gift). It adds no point, and the card restarts at 0.
- At most one accepted scan per customer per calendar day (Europe/Brussels). Enforce this in the database too.
- Calculate progress on the server from stored records. Never trust a value sent by the client.
- The admin can add or remove points to fix mistakes, and can set 0 to 7 points when transferring a paper card. Log every manual change. Manual changes do not count toward the daily limit.

## Visit flow

1. Before the customer pays, the admin presses "New visit".
2. The server creates a random, single-use token that expires after 60 seconds. The admin screen shows it as a QR code with a short backup code.
3. The signed-in customer scans it inside the app. The QR code contains only the token, never a URL.
4. The server checks the token (exists, unused, not expired) and the daily limit, then records the visit.
5. The admin screen updates live with the customer's name and either the progress (for example "4/7") or "FREE haircut + gift".

If two phones scan the same code, only one may succeed. Limit attempts on the backup code.

## Accounts and security

- Customers register with name and email, and sign in with an emailed one-time code. No passwords and no magic links (a link opens in the browser, not in the installed app).
- Codes expire after 10 minutes and allow a limited number of attempts. Keep customers signed in with a long-lived secure cookie.
- In development, write the code to the console log. Never do this in production.
- The admin role goes to the email address in the `Admin:Email` setting (user secrets locally).
- Admin pages and the SignalR hub require the admin role. Use antiforgery protection on all POST requests.
- Never commit secrets.

## PWA and camera

- Mobile-first UI with a web app manifest, icons and a service worker.
- Never cache sign-in pages, admin pages or scan requests.
- Serve the scanner library, including any file it loads at runtime, from this app and not from a CDN.
- If the camera is denied or fails, offer the backup code field. iPhone may ask for camera permission again.
- Include installation instructions:
  - iPhone: Safari, Share, "Add to Home Screen", keep "Open as Web App" on.
  - Android: Chrome, "Install app".
- Tell customers to register inside the installed app, because on iPhone its storage is separate from Safari.

## Privacy

- Store only name, email and visit records.
- Customers can delete their account and data in the app. The admin can delete customers too.
- Include a privacy policy page.

## UI language

English for now. Keep all UI text in resource files so Dutch and French can be added.

## Phases

Do one phase at a time, then stop and wait for the owner's approval.

1. **Scan test.** A public page with a Scan button that opens the rear camera and shows the scanned text, a second page that shows a test QR code, and a manifest with icons so the app can be installed. The owner tests this on an iPhone before anything else is built.
2. Data model, card rules, unit tests, and a GitHub Actions workflow that builds and tests every pull request.
3. Admin screen: new visit, live result, manual changes, customer list, delete customer.
4. Customer registration and sign-in, loyalty card, scanner.
5. Installation instructions, privacy page, account deletion, polish.
6. Deployment to Azure. Ask which email service to use, and ask before creating anything that costs money.
7. Dutch and French translations, before customers use the app.

## Working rules

- One branch and one pull request per phase. Never push directly to the default branch.
- `dotnet build` and `dotnet test` must pass before you open a pull request.
- Change the database only through EF Core migrations: `dotnet ef migrations add <Name> --project BarberLoyalty.Web`.
- Write commit messages in Dutch using Conventional Commits, for example `feat: bezoek registreren via QR-code`.
- Ask before adding a dependency that is not listed above.
- End each phase by listing the steps the owner needs to test it.
