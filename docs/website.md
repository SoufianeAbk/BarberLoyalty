# De website Barber Loyalty

`BarberLoyalty.Site` is de promotiewebsite voor kapperszaken. Ze staat los van de app Loyalty Card (`BarberLoyalty.Web`): geen database, geen accounts en geen gedeelde code. Je kunt de ene aanpassen of online zetten zonder de andere.

## Bekijken op je computer

```powershell
dotnet run --project BarberLoyalty.Site
```

Open daarna <http://localhost:5097>. Een bericht uit het contactformulier verschijnt dan in de console en wordt niet gemaild. "Open de app" (in het menu en onderaan) en de knop "Meld je kapperszaak aan" gaan naar de app op `http://localhost:5096`, dus die werken alleen als je de app ook start.

## Pagina's

| | Nederlands | Frans | Engels |
|---|---|---|---|
| Home | `/nl` | `/fr` | `/en` |
| Functies | `/nl/functies` | `/fr/fonctionnalites` | `/en/features` |
| Over ons | `/nl/over-ons` | `/fr/a-propos` | `/en/about-us` |
| Contact | `/nl/contact` | `/fr/contact` | `/en/contact` |
| Privacy | `/nl/privacy` | `/fr/confidentialite` | `/en/privacy` |

Het adres zonder taal gaat naar de taal van de browser. Deel op sociale media dus gerust het adres met de taal erin, bijvoorbeeld `/fr` voor een Franstalig publiek: elke taal heeft een eigen voorbeeldafbeelding.

## Wat je zelf invult

Alles hieronder is leeg tot je het invult, en wat leeg is, komt niet op de website. Vul het in bij de instellingen van de server. Op Azure schrijf je twee liggende streepjes in plaats van de dubbele punt, bijvoorbeeld `Site__AppUrl`.

| Instelling | Waarvoor |
|---|---|
| `Site:Url` | Het adres van de website zelf, bijvoorbeeld `https://www.voorbeeld.be`. Nodig voor zoekmachines en voor gedeelde links |
| `Site:AppUrl` | Het adres van de app, voor "Open de app" in het menu en onderaan, en voor "Meld je kapperszaak aan". Zonder dit adres staan die links en knoppen niet op de website, alleen die naar de contactpagina |
| `Site:ContactEmail` | Een e-mailadres dat iedereen mag zien, naast het formulier |
| `Site:InstagramUrl`, `Site:FacebookUrl`, `Site:TikTokUrl` | Links onderaan elke pagina |
| `Contact:Email` | De mailbox die de berichten van het formulier krijgt. Dit adres staat nergens op de website |
| `Brevo:ApiKey`, `Brevo:SenderEmail` | Het Brevo-account dat de berichten verstuurt, zoals bij de app. De sleutel is geheim: nooit in een bestand van dit project zetten |

Zolang `Contact:Email` of een van de twee Brevo-instellingen ontbreekt, zegt het formulier op de echte website dat het bericht niet verstuurd kon worden.

## Teksten en beelden

- De teksten staan in `BarberLoyalty.Site/Resources`: `SiteTexts.resx` (Engels), `SiteTexts.nl.resx` en `SiteTexts.fr.resx`. Een test controleert dat elke tekst in de drie talen bestaat.
- Wat de app een kapperszaak kost, staat op Home bij "Wat kost het?" (`FaqPriceText`): voorlopig niets, en minstens twee maanden vooraf melden als dat verandert. Dat is hetzelfde als in [de overeenkomst](overeenkomst-kapperszaak.md). Verandert het ene, pas dan ook het andere aan.
- De beelden van de app staan in `wwwroot/images/app`, voor elke taal in licht en donker. Ze tonen een verzonnen zaak met verzonnen namen. Verandert de app zichtbaar, maak ze dan opnieuw. Gebruik nooit schermen met gegevens van echte klanten.
- De afbeeldingen voor sociale media staan in `wwwroot/images/share`, 1200 bij 630 pixels.

## Online zetten

Dat is nog niet gebeurd en er is niets voor aangemaakt. De website heeft een eigen plek op Azure nodig, los van de app, en liefst een eigen domein. Beslis dat eerst: een domein kost geld.
