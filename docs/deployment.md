# BarberLoyalty op Azure zetten

Dit maakt een **gratis testomgeving**: de app draait op een adres dat eindigt op `azurewebsites.net`, met een gratis database, en Brevo verstuurt de aanmeldcodes. Niets in deze stappen kost geld. Een eigen domein en betaalde plannen komen later, en alleen als je daar opnieuw ja op zegt.

Voer de opdrachten uit in een terminal in de map van het project.

## Eenmalig voorbereiden

### 1. Azure-account

1. Maak een account op <https://azure.microsoft.com/free>. Azure vraagt een betaalkaart om te controleren wie je bent.
2. Na 30 dagen vraagt Azure om over te stappen op "pay-as-you-go". Doe dat, anders stoppen ook de gratis diensten. Wat het script maakt, blijft gratis.
3. Aanrader: maak in de Azure-portal bij "Cost Management" een budget van een paar euro met een e-mailmelding. Dan weet je het meteen als er toch iets zou kosten.

### 2. Brevo-account (verstuurt de aanmeldcodes)

1. Maak een gratis account op <https://www.brevo.com>. Het gratis plan laat 300 e-mails per dag toe.
2. Voeg een afzender toe en bevestig die (in de instellingen: "Senders, domains & dedicated IPs"). Kies een adres waarvan je de mail kunt lezen.
3. Maak een API-sleutel ("SMTP & API", tabblad "API keys"). Je hebt de **API-sleutel** nodig (begint met `xkeysib-`), niet de SMTP-sleutel.

Bewaar de sleutel in je wachtwoordbeheerder. Zet hem nooit in een bestand van dit project en deel hem met niemand.

### 3. Azure CLI

```powershell
winget install -e --id Microsoft.AzureCLI
```

Open daarna een nieuwe terminal en meld je aan:

```powershell
az login
```

## Op Azure zetten

### 4. De omgeving maken (eenmalig)

```powershell
pwsh deploy/azure-setup.ps1
```

Het script toont je abonnement en maakt pas iets nadat je `ja` typt. Daarna vraagt het:

- je e-mailadres als beheerder
- het afzenderadres uit Brevo
- de API-sleutel (je ziet niets terwijl je plakt)
- wie het platform beheert (jij of je bedrijf) en een contactadres, voor het privacybeleid (mag leeg, maar vul ze in voor je klanten hebt)

De naam en het contactadres van je zaak staan niet in deze instellingen. Die vul je in de app zelf in: meld je aan als beheerder en open Instellingen.

Reken op 5 tot 10 minuten. De app komt in België (`belgiumcentral`) en de database in Frankrijk (`francecentral`), want Azure biedt de gratis database niet in België aan. Weigert Azure de database ook in Frankrijk, probeer dan Zweden:

```powershell
pwsh deploy/azure-setup.ps1 -SqlLocation swedencentral
```

Een andere plaats voor de app kies je met `-Location`.

Je kunt het script altijd opnieuw uitvoeren: wat al bestaat blijft, en een leeg antwoord verandert niets. Zo pas je later ook een instelling aan.

### 5. Je app toelaten in Brevo

Het script toont aan het einde een lijst internetadressen van je app. Brevo kan aanvragen van onbekende adressen weigeren, soms pas na enkele weken. Ga naar <https://app.brevo.com/security/authorised_ips> en voeg de adressen toe.

Je kunt daar ook het blokkeren van onbekende adressen uitzetten. Dat is makkelijker maar minder veilig: wie je sleutel te pakken krijgt, kan er dan van overal mee mailen.

### 6. De app erop zetten

```powershell
pwsh deploy/publish.ps1
```

Dit test de app, bouwt ze, uploadt ze en toont het adres. Daarna herstart Azure de app, en die maakt dan ook de tabellen in de database of past ze aan. Het script wacht daar niet op: open het adres na een paar minuten om te zien of alles werkt. Zie je dan een foutpagina, bekijk dan de logs (zie [Als iets niet werkt](#als-iets-niet-werkt)).

Voer deze opdracht opnieuw uit na elke wijziging. Ze zet erop wat op dat moment in de projectmap staat.

## Testen

1. Open het adres op je iPhone in Safari, tik op Deel en dan "Zet op beginscherm". Laat "Open als webapp" aan.
2. Open de app vanaf het beginscherm en kies "Create an account". Gebruik een ander adres dan dat van de beheerder. De code komt per mail; kijk ook bij ongewenste mail.
3. Open het adres op je laptop of tablet en meld je aan ("Sign in") met je beheerdersadres. Je komt op het beheerscherm.
4. Druk op "New visit" en scan de code met de iPhone. Het beheerscherm toont meteen de naam en 1/7.
5. Sluit de app op de iPhone en open ze opnieuw: je bent nog aangemeld.
6. Lees het privacybeleid na en probeer "Delete my account".

## Als iets niet werkt

- **Geen mail ontvangen.** Kijk bij ongewenste mail. Zonder eigen domein zijn vooral Outlook en Hotmail streng. In Brevo zie je bij de transactionele e-mails wat er met een bericht gebeurde.
- **"We could not send the email".** Controleer de API-sleutel, het afzenderadres en stap 5. Een nieuw Brevo-account moet soms eerst door Brevo geactiveerd worden voor transactionele mail.
- **Eerste pagina traag.** De gratis app en database gaan slapen als niemand ze gebruikt.
- **Azure kent `dotnet:11` niet.** Werk Azure CLI bij met `az upgrade` en probeer opnieuw.
- **`az` wordt niet herkend.** De twee scripts vinden Azure CLI zelf. Voor losse `az`-opdrachten, zoals `az login`: open een nieuwe terminal, of herstart de app waarin je terminal draait.
- **De logs bekijken.** Vervang `NAAM` door de naam van de app die het script toonde. De eerste opdracht is maar één keer nodig.

```powershell
az webapp log config --resource-group barberloyalty-rg --name NAAM --docker-container-logging filesystem
```

```powershell
az webapp log tail --resource-group barberloyalty-rg --name NAAM
```

## Grenzen van de gratis omgeving

Ze is om te testen, niet voor je klanten:

- De database mag per maand ongeveer 55 uur wakker zijn. Bij dagelijks gebruik in de zaak kan dat na een of twee weken op zijn, en dan staat ze stil tot de volgende maand.
- De app mag per dag maar 60 minuten rekentijd gebruiken.
- Zonder eigen domein komen de mails van een adres van Brevo en belanden ze sneller bij ongewenste mail.

## Voor echte klanten (later, kost geld)

- App Service B1 (ongeveer € 12 per maand) en Azure SQL Basic (ongeveer € 4,50 per maand), zonder btw. Prijzen van december 2026.
- Een eigen domein (ongeveer € 10 tot € 15 per jaar), ook bevestigd in Brevo.
- De Nederlandse en Franse vertaling (fase 7).
- Een jurist die het privacybeleid in de app en de [overeenkomst met elke kapperszaak](overeenkomst-kapperszaak.md) heeft nagekeken.

## Alles weer verwijderen

```powershell
az group delete --name barberloyalty-rg
```

Dit verwijdert de app en de database, **met alle klantgegevens**. Azure vraagt eerst om bevestiging.
