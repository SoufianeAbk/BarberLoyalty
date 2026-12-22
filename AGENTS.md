# Loyalty Card and Barber Loyalty

**Loyalty Card** is the app: what customers and barbers see is always called that. **Barber Loyalty** is the name of the separate website that promotes the app to barbershops. The code, the projects, the database and the Azure app keep their first name, `BarberLoyalty`.

Digital loyalty card platform for barbershops, replacing paper cards. Many barbershops use the same app: each shop has its own customers, its own loyalty program and its own admin, and a customer keeps one card per shop. Customers install it as a Progressive Web App (PWA) on iPhone and Android. A shop's admin (the barber) uses it on a tablet or phone at the counter.

The app started as a one-shop app and the goal is to offer it to more barbershops, so build everything for several shops. See "Shops" below and `docs/multi-shop.md`.

## Stack

- .NET 11, ASP.NET Core MVC. `BarberLoyalty.Web` is the app, for customer and admin pages. `BarberLoyalty.Site` is the website (phase 15): no database, and nothing shared with the app
- Tests: `BarberLoyalty.Tests` (xUnit)
- Entity Framework Core. SQL Server LocalDB in development, Azure SQL in production
- ASP.NET Core Identity (the solution comes from the MVC template with Individual Accounts)
- QRCoder to generate QR codes
- `barcode-detector` (npm) to scan in the browser. Do not use `html5-qrcode`
- SignalR for the live result on the admin screen
- Barlow Condensed (npm `@fontsource/barlow-condensed`) for titles, names and numbers, served from this app
- Hosting: Azure App Service with a custom domain, HTTPS only

## Shops

The app is a platform for several barbershops. Never build anything for "the" shop.

- A shop is one barbershop. It has a name, its own customers, its own loyalty program (points needed and reward) and its own agenda (opening hours, closed days, barbers and appointments).
- A shop can list its barbers. Each barber has an own agenda within the shop's opening hours, with fixed days off and leave. A customer books with one of them or with no preference. A shop that lists none has one agenda. A barber in this list is only a name, not a login.
- A shop can keep a price list: what it does and what that costs. Its customers see it when they book. A booking does not say what it is for, and always takes the shop's one length.
- Everything that belongs to a shop carries its `ShopId`: visits, visit codes, point changes, appointments, opening hours, closed days, booking settings, barbers and their leave, prices. Queries on that data are scoped to one shop by default.
- A customer has one account for the whole platform and one card per shop. Scanning a shop's visit code for the first time, after a confirmation, joins that shop.
- A shop only sees its own customers and what they did at that shop, never another shop's data.
- Roles: platform admin (the `Admin:Email` setting), shop admin (the barber of one shop, invited by email by the platform admin) and customer. The platform admin manages shops, not customers.
- Never show or send one shop's data to another shop: no `Clients.All` in SignalR (one group per shop), no unscoped queries on shop data, no shop details in settings or code (shop 1's `Shop` settings are the one exception, until phase 11).
- Every feature that touches shop data needs a test that proves a second shop cannot see or change it.
- Today's single shop becomes shop 1. Keep it working while the platform is built.

## Card rules

These are the rules every shop starts with. A shop can set its own number of points and its own reward later. N is the number of points the shop needs, 7 by default.

- Visits 1 to N each add one point.
- When a card has N points, the next accepted scan is a free visit (by default a free haircut plus a gift). It adds no point, and the card restarts at 0.
- At most one accepted scan per customer per shop per calendar day (Europe/Brussels). Enforce this in the database too.
- Calculate progress on the server from stored records. Never trust a value sent by the client. A shop that changes its program must not change what already happened on a card.
- The shop admin can add or remove points to fix mistakes, and can set 0 to N points when transferring a paper card. Log every manual change. Manual changes do not count toward the daily limit.

## Visit flow

1. Before the customer pays, the shop admin presses "New visit".
2. The server creates a random, single-use token for that shop that expires after 60 seconds. The admin screen shows it as a QR code with a short backup code.
3. The signed-in customer scans it inside the app. The QR code contains only the token, never a URL. The token tells the server which shop it is for.
4. The server checks the token (exists, unused, not expired), whether the customer has joined the shop (a first scan asks to join) and the daily limit, then records the visit.
5. That shop's admin screen updates live with the customer's name and either the progress (for example "4/7") or "FREE haircut + gift". No other shop's screen gets the message.

If two phones scan the same code, only one may succeed. Limit attempts on the backup code.

## Accounts and security

- Customers register once with name and email (one account for all shops), and sign in with an emailed one-time code. No passwords and no magic links (a link opens in the browser, not in the installed app).
- Codes expire after 10 minutes and allow a limited number of attempts. Keep customers signed in with a long-lived secure cookie.
- In development, write the code to the console log. Never do this in production.
- The platform admin role goes to the email address in the `Admin:Email` setting (user secrets locally). The platform admin creates shops and invites each shop's admin by email. That person signs in with that address and becomes admin of that shop only.
- Shop admin pages and the SignalR hub require the shop admin role and only work on the admin's own shop. Platform pages require the platform admin role. Use antiforgery protection on all POST requests.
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

## Light and dark

- Light is white and red, dark is black and red. Both keep the frosted glass.
- The app is dark for everyone, customer and barber, whatever the device is set to, until someone presses the button in the header. Light is a choice.
- The website follows the device until someone presses its button.
- Both keep the choice in a cookie for a year.
- A colour that differs gets a name with a light and a dark value at the top of the stylesheet. Rules further down use only those names.
- A QR code stays black on solid white, also in the dark.

## Privacy

- Store only name, email, which shops a customer joined, and visit records.
- A shop sees the name, email and card of its own customers only, plus what they booked at that shop.
- Of a shop's barbers, store only the name its customers see and the days they are away.
- Customers can delete their account and data in the app, or leave one shop, which removes only that shop's records. A shop admin can remove a customer from their own shop, but not delete the account.
- Include a privacy policy page. It says which shop holds which data and what the roles of the shop and of the platform are.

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

Phases 1 to 7 are done. The platform phases follow `docs/multi-shop.md`, which has the details of each:

8. **Shops foundation.** A shop record, `ShopId` on all shop data, roles (platform admin, shop admin), the shop admin screens and the live screen scoped to one shop, the existing data becomes shop 1, and tests that prove shops cannot see each other. No new screens for customers.
9. **Customer wallet.** One account, one card per shop: join a shop by scanning (with a confirmation), a list of cards, booking per shop, leave a shop.
10. **Onboarding and shop settings.** The platform admin creates a shop and invites its admin by email. Each shop sets its name, contact, points needed and reward.
11. **Privacy and legal.** A privacy policy that fits shops and the platform, and text for the agreement with each shop. Check the Dutch and French of everything new.
12. **Capacity.** Size Azure (App Service and database) by the number of shops, plus backups and monitoring. Ask before creating anything that costs money. Waits for the launch.
13. **Several barbers.** A shop lists its barbers, a customer chooses one or has no preference, and each barber has days off. Built before phase 12.
14. **Loyalty Card and dark mode.** The app is called Loyalty Card, and has a light and a dark theme with a button in the header.
15. **The website Barber Loyalty.** A separate site in Dutch, French and English that presents Loyalty Card to barbershops: home, features, about us, contact. Light and dark like the app.
16. **Price list.** A shop sets its own prices under Settings, and its customers see them when they book.

## Working rules

- One branch and one pull request per phase. Never push directly to the default branch.
- `dotnet build` and `dotnet test` must pass before you open a pull request.
- Change the database only through EF Core migrations: `dotnet ef migrations add <Name> --project BarberLoyalty.Web`.
- Write commit messages in Dutch using Conventional Commits, for example `feat: bezoek registreren via QR-code`.
- Ask before adding a dependency that is not listed above.
- End each phase by listing the steps the owner needs to test it.
