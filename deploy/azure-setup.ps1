#Requires -Version 7.4
<#
.SYNOPSIS
    Maakt de gratis testomgeving van BarberLoyalty op Azure, of werkt de instellingen bij.
.DESCRIPTION
    Alles staat op het gratis niveau: een App Service (F1, Linux) en een Azure SQL-database uit
    het gratis aanbod. Die database stopt als het maandtegoed op is, in plaats van te betalen.
    Je kunt het script opnieuw uitvoeren: wat al bestaat, blijft. Zie docs/deployment.md.
#>
param(
    [string]$Name = 'barberloyalty',
    [string]$Location = 'belgiumcentral',
    # Azure biedt de gratis database niet aan in België (december 2026), in Frankrijk wel.
    [string]$SqlLocation = 'francecentral'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

function Read-Secret([string]$Prompt) {
    [Net.NetworkCredential]::new('', (Read-Host -Prompt $Prompt -AsSecureString)).Password
}

# Voert SQL uit in de database, met de aanmelding van az. De database kan nog aan het wakker
# worden zijn, en de eerste keer moet deze pc even door de firewall.
function Invoke-DatabaseSql([string]$Group, [string]$Server, [string]$Database, [string]$Sql) {
    $connection = [System.Data.SqlClient.SqlConnection]::new(
        "Server=tcp:$Server.database.windows.net,1433;Initial Catalog=$Database;Encrypt=True;Connect Timeout=60")
    $connection.AccessToken =
        az account get-access-token --resource 'https://database.windows.net/' --query accessToken -o tsv

    try {
        for ($attempt = 1; ; $attempt++) {
            try {
                $connection.Open()
                break
            }
            catch {
                if ($attempt -ge 15) { throw }
                if ($_.Exception.Message -match "Client with IP address '([0-9.]+)'") {
                    az sql server firewall-rule create --resource-group $Group --server $Server --name SetupPc `
                        --start-ip-address $Matches[1] --end-ip-address $Matches[1] -o none
                }
                Write-Host '    De database is nog niet bereikbaar, even wachten...'
                Start-Sleep -Seconds 20
            }
        }

        $command = $connection.CreateCommand()
        $command.CommandText = $Sql
        [void]$command.ExecuteNonQuery()
    }
    finally {
        $connection.Dispose()
    }
}

# Een terminal van vóór de installatie van Azure CLI kent az nog niet: neem dan de vaste map.
$azureCli = Join-Path $env:ProgramFiles 'Microsoft SDKs\Azure\CLI2\wbin'
if (-not (Get-Command az -ErrorAction Ignore) -and (Test-Path $azureCli)) { $env:Path += ";$azureCli" }
if (-not (Get-Command az -ErrorAction Ignore)) {
    throw 'Azure CLI ontbreekt. Installeer ze met: winget install -e --id Microsoft.AzureCLI'
}

try { $account = az account show -o json | ConvertFrom-Json }
catch { throw 'Je bent niet aangemeld bij Azure. Voer eerst uit: az login' }

$suffix = $account.id.Replace('-', '').Substring(0, 6)
$group = "$Name-rg"
$plan = "$Name-plan"
$app = "$Name-$suffix"
# De plaats hoort bij de naam: een server kan niet verhuizen, dus een andere plaats is een andere server.
$sqlServer = "$Name-sql-$suffix-$SqlLocation"
$database = $Name

Write-Host "Abonnement: $($account.name)"
Write-Host "Dit maakt een gratis App Service (F1) in $Location en een gratis Azure SQL-database in $SqlLocation."
if ((Read-Host 'Doorgaan? (ja/nee)') -ne 'ja') { return }

Write-Host '1/5 App Service...'
az provider register --namespace Microsoft.Web --wait
az provider register --namespace Microsoft.Sql --wait
# Een bestaande groep houdt haar plaats, ook als je het script met een andere -Location herhaalt.
if ((az group exists --name $group) -ne 'true') {
    az group create --name $group --location $Location -o none
}

if (-not (az appservice plan list --resource-group $group --query "[?name=='$plan'].name" -o tsv)) {
    az appservice plan create --name $plan --resource-group $group --location $Location --is-linux --sku F1 -o none
}
if (-not (az webapp list --resource-group $group --query "[?name=='$app'].name" -o tsv)) {
    # Zo heet .NET 11 in "az webapp list-runtimes --os linux"; .NET 10 heet daar nog DOTNETCORE:10.0.
    az webapp create --name $app --resource-group $group --plan $plan --runtime 'dotnet:11' --https-only true -o none
}
$identity = az webapp identity assign --name $app --resource-group $group --query principalId -o tsv
# WebSockets zijn nodig voor het live resultaat op het beheerscherm.
az webapp config set --name $app --resource-group $group --web-sockets-enabled true `
    --min-tls-version 1.2 --ftps-state Disabled -o none
# Anders zet Azure zelf een cookie (ARRAffinity) die een bezoeker aan een server bindt. Er is maar
# een server, en het privacybeleid noemt alleen de cookies van de app.
az webapp update --name $app --resource-group $group --client-affinity-enabled false -o none

Write-Host '2/5 SQL-server (alleen aanmelden via Microsoft Entra, zonder wachtwoorden)...'
if (-not (az sql server list --resource-group $group --query "[?name=='$sqlServer'].name" -o tsv)) {
    $me = az ad signed-in-user show -o json | ConvertFrom-Json
    az sql server create --name $sqlServer --resource-group $group --location $SqlLocation `
        --enable-ad-only-auth --external-admin-principal-type User `
        --external-admin-name $me.userPrincipalName --external-admin-sid $me.id `
        --minimal-tls-version 1.2 -o none
}
# Laat diensten van Azure, zoals de App Service, bij de server.
az sql server firewall-rule create --resource-group $group --server $sqlServer --name AllowAzureServices `
    --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none

Write-Host '3/5 Database uit het gratis aanbod...'
if (-not (az sql db list --resource-group $group --server $sqlServer --query "[?name=='$database'].name" -o tsv)) {
    az sql db create --name $database --server $sqlServer --resource-group $group `
        --edition GeneralPurpose --family Gen5 --capacity 2 --compute-model Serverless `
        --use-free-limit true --free-limit-exhaustion-behavior AutoPause `
        --backup-storage-redundancy Local -o none
}
$free = az sql db show --name $database --server $sqlServer --resource-group $group --query useFreeLimit -o tsv
if ($free -ne 'true') {
    throw "De database '$database' staat niet op het gratis aanbod. Controleer dit in de Azure-portal voor er kosten komen."
}

Write-Host '4/5 De app toegang geven tot de database...'
# De gebruiker voor de identiteit van de app, met haar client-id als SID. Zo hoeft de database die
# niet op te zoeken in Microsoft Entra, waarvoor wie dit uitvoert daar leesrechten nodig heeft
# (FROM EXTERNAL PROVIDER). Zie CREATE USER in de documentatie van Azure SQL.
$clientId = az ad sp show --id $identity --query appId -o tsv
$sid = '0x' + [Convert]::ToHexString(([guid]$clientId).ToByteArray())
Invoke-DatabaseSql -Group $group -Server $sqlServer -Database $database -Sql @"
IF DATABASE_PRINCIPAL_ID(N'$app') IS NULL CREATE USER [$app] WITH SID = $sid, TYPE = E;
ALTER ROLE db_datareader ADD MEMBER [$app];
ALTER ROLE db_datawriter ADD MEMBER [$app];
ALTER ROLE db_ddladmin ADD MEMBER [$app];
"@
if (az sql server firewall-rule list --resource-group $group --server $sqlServer --query "[?name=='SetupPc'].name" -o tsv) {
    az sql server firewall-rule delete --resource-group $group --server $sqlServer --name SetupPc -o none
}

Write-Host '5/5 Instellingen van de app. Een vraag leeg laten verandert die instelling niet.'
$settings = [ordered]@{
    ASPNETCORE_FORWARDEDHEADERS_ENABLED  = 'true'
    Database__MigrateOnStartup           = 'true'
    ConnectionStrings__DefaultConnection =
        "Server=tcp:$sqlServer.database.windows.net,1433;Initial Catalog=$database;Encrypt=True;" +
        'Authentication=Active Directory Managed Identity;Connect Timeout=60'
}
$answers = [ordered]@{
    Admin__Email           = Read-Host '  E-mailadres van de beheerder (jij)'
    Brevo__SenderEmail     = Read-Host '  Afzenderadres dat je in Brevo hebt bevestigd'
    Brevo__ApiKey          = Read-Secret '  Brevo API-sleutel (wordt niet getoond)'
    Platform__Name         = Read-Host '  Wie het platform beheert, jij of je bedrijf (mag leeg)'
    Platform__ContactEmail = Read-Host '  Contactadres in het privacybeleid (mag leeg)'
}
foreach ($key in $answers.Keys) {
    if ($answers[$key].Trim()) { $settings[$key] = $answers[$key].Trim() }
}

# Via een tijdelijk bestand, zodat de sleutel niet in de opdrachtregel staat.
$file = Join-Path ([IO.Path]::GetTempPath()) "barberloyalty-$([guid]::NewGuid().ToString('N')).json"
try {
    $settings | ConvertTo-Json | Set-Content -Path $file -Encoding utf8NoBOM
    # -o none: az toont anders alle instellingen, ook de sleutel.
    az webapp config appsettings set --name $app --resource-group $group --settings "@$file" -o none
}
finally {
    Remove-Item $file -ErrorAction Ignore
}

$address = az webapp show --name $app --resource-group $group --query defaultHostName -o tsv
$outbound = (az webapp show --name $app --resource-group $group --query possibleOutboundIpAddresses -o tsv) -split ','

Write-Host ''
Write-Host "Klaar. Naam van de app: $app"
Write-Host "Haar adres: https://$address"
Write-Host 'Zet in Brevo bij Security > Authorised IPs deze adressen van je app:'
$outbound | ForEach-Object { Write-Host "  $_" }
Write-Host 'Zet daarna de app erop met: pwsh deploy/publish.ps1'
