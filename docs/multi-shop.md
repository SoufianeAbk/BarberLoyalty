# Multi-shop platform

Loyalty Card is a platform: many barbershops use the same app, and each shop has its own customers and its own loyalty program. This document explains how to get there from the one-shop app that exists today. `AGENTS.md` has the rules; this file has the reasons, the data model and the phases.

**Status:** plan of 2026-12-09. The owner confirmed the defaults on 2026-12-09: the decisions below and the answers assumed under Open questions. Phases 8 and 9 were built on 2026-12-09, phases 10 and 11 on 2026-12-10, and all four were published to Azure on 2026-12-10. Phase 13 was built on 2026-12-10; it is not on Azure until the owner has tested it and it is published. Phase 12 waits for the launch (the owner, 2026-12-10).

## The concept

| Role | Who | What they can do |
|---|---|---|
| Platform admin | The owner of the platform (the `Admin:Email` setting) | Create shops, invite a shop's admin by email, see shops and totals. Does not see customers. |
| Shop admin | The barber of one shop, invited by email | Run that shop: new visit, live screen, customers, point changes, agenda and opening hours. Sees only that shop. |
| Customer | Anyone with an account | Keep one card per shop, book at a shop, leave a shop, delete the account. |

A customer has one account for the whole platform. Scanning a shop's visit code for the first time joins that shop (after a confirmation), so the app needs no shop picker: the code already says which shop it is for. The app then shows all of the customer's cards.

## How the shops share the app

One deployment and one database for all shops, with a `ShopId` on every row that belongs to a shop. The alternatives were a database per shop (strong isolation, but the cost and the number of migrations grow with every shop) and one deployment per shop (what existed before phase 8: simple, but every shop costs money and needs its own updates). A shared database is the cheapest and easiest to run for many small shops. Its risk is a missed filter, so isolation is on by default and tested (see Phase 8).

## Decisions

Confirmed by the owner on 2026-12-09.

| # | Question | Default | Alternative |
|---|---|---|---|
| 1 | What is a shop? | A barbershop with one barber login and one chair. Changed in phase 13: several barbers, each with an agenda, still without logins of their own | Several barbers or chairs per shop (staff logins, an agenda per chair) |
| 2 | Customer accounts | One account for the platform, one card per shop | A separate account per shop |
| 3 | Joining a shop | Scan the shop's code, then confirm "Join X? X will see your name and email" | Join by link or by searching for the shop |
| 4 | Onboarding | The platform admin creates the shop and invites the barber. Since 2026-12-10 a barbershop can also ask to join, and is a shop only once the platform admin approves it | Shops that are live as soon as they sign up (needs checks and billing) |
| 5 | Platform admin and customers | Sees shops and totals only | Also sees customers, for support |
| 6 | Settings per shop | Name, contact email, points needed, reward | Logo and colours later |
| 7 | A shop removes a customer | Only that shop's records go; the account stays | The account goes when no shop is left |
| 8 | Time zone | Europe/Brussels for every shop | A time zone per shop when a shop outside Central Europe joins |
| 9 | Existing data | Becomes shop 1; nothing is lost | - |
| 10 | A barber who is also a customer | Not in phase 8: a shop admin sees the admin side only. Phase 9 adds a switch between the two sides | - |
| 11 | Booking before a first visit | Not in phase 8 or 9: a new account joins a shop by its first scan and can book there only after that | Choose a shop in the app, or open a shop's link, and book without a visit (not planned yet) |

## Phase 8: shops foundation

**Goal.** The data and the shop admin side know about shops. The one live shop keeps working and becomes shop 1.

**Out of scope.** Creating shops (no screen yet), shop settings, the customer wallet and the join confirmation, per-shop addresses for customer pages, billing. The privacy page, the sign-in code email and the appointment emails keep reading the `Shop` settings (`ShopOptions`) in this phase. No new dependency.

### Data model

| Table | Change |
|---|---|
| `Shops` (new) | `Id`, `Name`, `ContactEmail`, `PointsNeeded` (7), `CreatedAt` |
| `ShopAdmins` (new) | `ShopId`, `NormalizedEmail`; both together are the key. Matched by email, like `Admin:Email` is today, so an invitation works before the person has an account |
| `ShopCustomers` (new) | `ShopId`, `CustomerId`, `JoinedAt`; both ids together are the key. Created by the first scan |
| `Visits` | + `ShopId`. The unique index becomes (`ShopId`, `CustomerId`, `Day`) |
| `VisitTokens` | + `ShopId`. `Code` (the QR text) stays unique across the platform. `BackupCode` is made unique among open tokens when a token is created (see Visit flow) |
| `PointAdjustments` | + `ShopId` |
| `Appointments` | + `ShopId`. The unique index becomes (`ShopId`, `Day`, `StartsAt`) |
| `OpeningHours`, `ClosedDays` | + `ShopId`, which becomes part of the key |
| `BookingSettings` | One row per shop: `ShopId` becomes the key and the fixed id 1 goes away |

Foreign keys to `Shops` use Restrict: a shop cannot be deleted yet (phase 10 designs that). Deleting a customer still deletes their rows in every shop, as now.

### Which shop is a request about?

- A new scoped service, `ICurrentShop`, holds a nullable `ShopId` for the request.
- Shop admin pages and the hub: the shop comes from the signed-in person's email in `ShopAdmins`, read from the database on every request and not from the 180-day cookie, so removing an admin works at once. One shop: that shop. None: no access. Several: the lowest Id for now.
- Scan: the request starts without a shop. Looking up the code (QR text or backup code) is the one query that must use `IgnoreQueryFilters()`, because the token says which shop it is for. After that the current shop is the token's shop, and the member check, daily limit, card and visit all run scoped to it.
- Customer pages: the shop is the customer's one membership, or the one with the lowest Id when there are more (phase 9 replaces this by the chosen card). An account that has joined no shop yet sees an empty card with a hint to scan a shop's code, and cannot book until it has joined one (decision 11).
- `ApplicationDbContext` gets a global query filter on every shop table (`ShopId == CurrentShopId`). Without a current shop the filter returns nothing. Code that has to look across shops says so with `IgnoreQueryFilters()` and a comment saying why; a reviewer checks each one.
- `ApplicationUser` is not shop data, so a filter cannot protect it. Every action that takes a customer id first checks that the customer is a member of the current shop, and answers 404 if not.
- The `Admin` role becomes two policies: `PlatformAdmin` (the `Admin:Email` address) and `ShopAdmin` (a current shop exists). Everything that uses `AdminAccount` today moves to them: `AdminController`, `AdminHub`, `AdminClaimsPrincipalFactory`, `AccountController`, `HomeController`, `ScanController`, `AppointmentsController`, `_Layout.cshtml`, `CustomerService` and `SignInService`.
- Sign-in: an address in `ShopAdmins` can ask for a code and sign in without registering first, as the `Admin:Email` address can now (`SignInService`). Any other unknown address still gets the same answer as a known one, and no code.

### Visit flow

- New visit creates the token with the admin's `ShopId`. The six-character backup code is generated again when an open token (unused, not expired) of any shop already has it. Today the newest token with a typed code wins, which is safe with one shop but could record a visit at the wrong shop with many.
- Scan: the token gives the shop; the customer joins it if they were not a member (silently in this phase, with a confirmation in phase 9); the daily limit and the card rules run for that shop.
- `LoyaltyCard` takes the points needed as a parameter instead of the constant `MaxPoints`. The shop supplies it (`Shops.PointsNeeded`, 7).
- `SignalRVisitNotifier` sends to the group `shop-<id>` (the visit carries its shop id), and `AdminHub` adds each connection to its shop's group when it connects. No `Clients.All`.

### Existing data becomes shop 1

- Migration `AddShops` creates the new tables and inserts shop 1 with a placeholder name. It adds `ShopId` to the existing tables as nullable, sets it to 1, and only then makes it required, so no default value is left behind that could send a new row to shop 1 by accident. It rebuilds the keys and indexes above and adds every existing account to shop 1, so the customer list looks as it does today (the admin is not treated as a customer, as now).
- After migrating, an idempotent startup step makes sure the `Admin:Email` address is a shop admin of shop 1 (only when shop 1 has no admin yet) and, while shop 1 still has the placeholder name, takes its name and contact from the `Shop` settings.
- Deploy: the live database keeps 7 days of point-in-time restore (checked on 2026-12-09), so a bad migration can be undone by restoring to a new database. Publish (the app migrates at startup), and compare the numbers of customers, visits and appointments before and after.

### Tests

Every test below uses two shops.

1. A shop admin sees only their own customers, visits and agenda. A customer id from the other shop gives 404 on every action that takes one (point changes, paper card, remove).
2. A code made by shop A is recorded in A only, and the scan joins A only. A backup code that is open at A is never given to B.
3. The daily limit is per shop: one customer can have a visit in A and in B on the same day, a second one in A is refused. Also at database level, like `DatabaseRulesTests`.
4. An appointment time can be taken in A and in B, but only once in each. Also at database level.
5. Opening hours, closed days and booking settings are per shop.
6. Live screen: a visit in A reaches A's connections and not B's.
7. Roles: a customer cannot open admin pages, a shop admin cannot open platform pages, the platform admin has no way into a shop's customers, and removing a `ShopAdmins` row ends access at once.
8. Sign-in: an invited shop admin without an account can get a code and sign in. Any other unknown address still gets the same answer and no code.
9. Card rules with a number of points other than 7 (unit tests).
10. Without a current shop, queries on shop data return nothing.
11. The migration: rows made with the previous migration end up in shop 1 with nothing lost.
12. An account that has joined no shop sees the empty card and cannot book.

A Development-only tool in `DevToolsController` adds a second shop with its own barber and customers, for the manual check below. New texts, such as the empty card hint, go in the resource files in English, Dutch and French.

### Owner test steps

1. Publish, then open the app (the first start is slow, as after any pause) and sign in as the admin. The customer list, the agenda, the opening hours and the private visits are as before. Compare the number of customers and today's appointments with what you saw before.
2. Press "New visit" and scan the code with a customer's phone: the live result shows and the card moves. Scanning again the same day is still refused.
3. On a customer's phone, the card and the appointments are as before. A brand-new account shows an empty card with a hint to scan, and can book only after its first scan.
4. On your computer (Development only): use the new dev tool to add a second shop with a barber and customers. Sign in as each barber in turn (the code appears in the console) and check that each sees only their own customers, agenda and live results.

### Risks

- A missed shop scope shows one shop's data to another. Defences: filters that return nothing by default, the member check on customer ids, the two-shop tests, and a review of every `IgnoreQueryFilters()`.
- The migration runs on live data. It is additive, it makes `ShopId` required only after filling it, and the counts are compared before and after. The 7-day point-in-time restore is the way back.
- Roles in the 180-day cookie go stale. The shop therefore comes from the database on every request, and the cookie only says who the person is.
- A hub connection stays open after an admin is removed, so their open screen keeps receiving until it reconnects. Removing admins gets a screen in phase 10, which also closes their connections.
- A barber who is also a customer at another shop cannot use the customer side in phase 8 (decision 10). Phase 9 solved this.
- A customer who scans at a second shop gets a card there and the visit counts, but in phase 8 the app only shows the card, history and agenda of the first. Phase 9 solved this.

## Phase 9: customer wallet

**Goal.** One account, one card per shop, and the customer picks the card they look at. No database change.

- **Joining.** The first scan at a shop answers "Join X? X will see your name and email address." and stores nothing: the code stays unused. "Join" sends the same code again with `join=true`, and every check runs again, so a code that ran out or was taken by another phone joins nobody. A typed backup code counts as an attempt both times.
- **Addresses.** `/Cards` lists the cards, or shows an empty one with a hint to scan. `/Shops/{id}` is the card at one shop, with `/Shops/{id}/Appointments` and `/Shops/{id}/Leave` below it. `/` goes to the only card, or to the list.
- **Who may open what.** The pages of a shop answer 404 to anyone without a card there, the same as for a shop that does not exist. Whoever runs a shop has no card at it, and scanning their own code is refused.
- **Leaving.** Removes that shop's records about the customer: membership, visits, point changes and appointments. The account and the other cards stay.
- **Two sides.** A barber switches with "My cards" in the shop menu and "My shop" in the customer menu. The app starts on the shop side.
- **Emails.** Appointment emails come from the appointment's shop. The sign-in code email comes from the platform, because the account belongs to the platform.
- **Paper cards.** Nothing extra was built: the customer scans first, then the barber sets their points (open question 4).

## Phase 10: onboarding and shop settings

**Goal.** Shops can be added, set up and taken away in the app.

- **Platform pages.** `/Platform` lists the shops with totals only (customers and visits), never anything about a customer. The platform admin creates a shop with its first barber, who gets an invitation by email, and can invite more barbers or remove one. Removing a barber also closes their open counter screen.
- **Asking to join** (added 2026-12-10, migration `AddShopRequests`). "Create account" asks whether it is for a customer or for a barbershop. A barbershop makes an ordinary account and fills in its name, address and phone number. The platform admin gets an email, sees the request on the Shops page, and approves it, which makes the shop with that account as its barber, or turns it down. Either way the request is then deleted and whoever asked gets an email in their own language. A shop is never made without that approval, so nobody can open one to collect data from customers. Until then the account is an ordinary customer account.
- **Settings.** At `/Admin/Settings` a barber sets their shop's name, contact email, address, phone number, points needed (1 to 20) and what the free visit gives. Customers do not see the address or the phone number. Shop 1's name and contact are edited here too. The `Shop` settings stay until phase 11, because the privacy page still reads them.
- **A new program leaves old cards alone.** Each visit and point change stores its outcome (free or not, points after, points needed) when it happens. The migration `AddShopSettings` filled this in for older rows with each shop's number of points. A full card stays full when the number goes up; other cards keep their points, up to the new number.
- **Disabling a shop** (migration `AddShopDisabled`). Its barbers lose access at once, also on the screen they have open. Customers cannot scan or book there, and appointments that have not started are cancelled by email. Everything else is kept, and customers still see their card. Enabling the shop brings it back; cancelled appointments stay cancelled.
- **Deleting a shop.** Only a disabled one. Its cards, visits, point changes, codes, agenda, settings and list of barbers are erased in one transaction. Accounts stay. The owner chose "disable first, then delete" on 2026-12-10.
- **Shop 1** can be removed like any other. While it exists and has no barber, the app makes the `Admin:Email` address its barber again when it starts.

## Phase 11: privacy and legal

**Goal.** The privacy policy fits several shops, and there is an agreement for each shop to sign. No database change. The owner made the legal choices below on 2026-12-10. Both texts are drafts and not legal advice: a lawyer should check them before customers rely on them.

- **Who is responsible.** Each barbershop is the controller of what it keeps about its customers (cards, visits, point changes, appointments), and the platform processes that for it. The platform is the controller of the account: name, email address and signing in.
- **The policy page** names whoever runs the platform, from the settings `Platform:Name` and `Platform:ContactEmail` (both optional). A signed-in customer also sees the shops they have a card at, with each shop's contact email, and no other shop.
- **The `Shop` settings are gone.** A shop's name and contact live in the database only, and its barber edits them under Settings. So when phases 8 to 11 are published for the first time, shop 1 shows as "BarberLoyalty" until its barber fills in a name.
- **The agreement.** A draft in Dutch, [overeenkomst-kapperszaak.md](overeenkomst-kapperszaak.md): free for now, with two months' notice before charging, and the processing terms of article 28 GDPR. The parties' details are left blank.
- **A shop that stops** is disabled at once, can ask for a copy of its data for 30 days, and is then deleted. The page of a disabled shop shows the platform admin on which day. The app deletes nothing by itself, and it has no export: a copy has to be made from the database by hand.

## Phase 13: several barbers

**Goal.** A shop where several barbers work at the same time can take a booking for each of them. The owner asked for this on 2026-12-10, so it was built before phase 12, and chose: the customer picks a barber or has no preference, and each barber has own days off.

- **The barbers of a shop.** Under Agenda, Barbers, the shop lists who cuts hair: only a name, which its customers see. It is not a login; who can open the shop's screens is still decided by the invitations of phase 10.
- **An agenda per barber.** A time can be taken once for each barber, and a customer cannot have the same time twice. A shop that lists no barbers keeps its one agenda. The first barber added gets the appointments that are there already.
- **Choosing.** With two or more barbers the customer picks one, or "No preference" and gets the free barber with the fewest appointments that day. The confirmation email and the agenda say who it is.
- **Days off.** Everyone follows the shop's opening hours. Each barber has fixed days off in the week and periods of leave, up to a year ahead. Appointments already booked on such a day stay: the shop sees how many there are and cancels them itself, which emails the customer.
- **Removing a barber** is refused while a customer still has an appointment with them.
- **Database** (migration `AddBarbers`). New tables `Barbers` and `BarberLeaves`, and `Appointments.BarberId`, which stays empty in a shop without barbers. The unique index on appointments becomes (`ShopId`, `Day`, `StartsAt`, `BarberId`).

## Phase 16: price list

**Goal.** A shop sets its own prices, and its customers know what a visit costs before they come. The owner asked for this on 2026-12-22 and chose a list to read: a customer does not pick a service, and every appointment keeps the shop's one length.

- **The list.** Under Settings, Price list, the shop adds what it does with a price in euros, up to 40 lines, in the order it adds them. A comma and a point are both fine.
- **Who sees it.** Customers with a card at that shop, on the page to book: beside the days and times on a tablet, at the end on a phone with a link to it at the top. A shop without prices shows no list, and neither does a disabled shop.
- **New shops.** The email that says a barbershop is approved now also says what to set first: opening hours, prices and the loyalty card.
- **Database** (migration `AddPriceList`). A new table `PriceListItems`. Nothing that is there changes.

## Later phases

- **12. Capacity.** Size App Service and the database by the number of shops, plus backups and monitoring. Ask before creating anything that costs money.

## Open questions

The owner confirmed the assumed answers below on 2026-12-09, and answered part of question 5 on 2026-12-10.

1. Can a shop have several barbers or chairs, and can one barber run several shops? Several barbers: yes, since phase 13, each with an agenda but without a login of their own. A barber in several shops gets the lowest shop id, until a switch exists.
2. May a barber be a customer of another shop? Yes, since phase 9 (decision 10).
3. Do shops see their customers' email addresses or only names? They keep seeing both, as today, and the join confirmation says so.
4. Paper cards: a customer who has not joined a shop yet cannot be given points by its barber, so they join by scanning first, which also records that visit. This is assumed to be fine: letting the barber add a registered customer by email instead would reveal whether an address has an account. The owner confirmed this again when phase 9 was built.
5. Contracts and billing: the platform is free for now, with two months' notice before it charges (phase 11). Still open: how shops would pay then, and whether the owner needs a company first. This is outside the app; the data model leaves room for a shop plan.
6. Logo and colours per shop, or one look for all? One look for all, for now (decision 6).
