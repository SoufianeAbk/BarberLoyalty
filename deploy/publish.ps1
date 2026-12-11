#Requires -Version 7.4
<#
.SYNOPSIS
    Test de app, bouwt ze en zet ze op Azure. Voer eerst deploy/azure-setup.ps1 uit.
.DESCRIPTION
    Zet op Azure wat er nu in deze map staat. Zie docs/deployment.md.
#>
param([string]$Name = 'barberloyalty')

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$root = Split-Path $PSScriptRoot -Parent
$group = "$Name-rg"

# Een terminal van vóór de installatie van Azure CLI kent az nog niet: neem dan de vaste map.
$azureCli = Join-Path $env:ProgramFiles 'Microsoft SDKs\Azure\CLI2\wbin'
if (-not (Get-Command az -ErrorAction Ignore) -and (Test-Path $azureCli)) { $env:Path += ";$azureCli" }

$app = az webapp list --resource-group $group --query '[0].name' -o tsv
if (-not $app) { throw "Geen app gevonden in $group. Voer eerst ./deploy/azure-setup.ps1 uit." }

dotnet test "$root/BarberLoyalty.slnx" --configuration Release

$work = Join-Path ([IO.Path]::GetTempPath()) 'barberloyalty-publish'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
dotnet publish "$root/BarberLoyalty.Web" --configuration Release --output "$work/site"
$zip = "$work/site.zip"
[System.IO.Compression.ZipFile]::CreateFromDirectory("$work/site", $zip)

# Niet wachten tot de app herstart is: die bevestiging van Azure komt soms niet, en dan
# blijft dit script hangen terwijl de nieuwe versie al online staat.
az webapp deploy --resource-group $group --name $app --src-path $zip --type zip --track-status false -o none

$address = az webapp show --resource-group $group --name $app --query defaultHostName -o tsv
Write-Host "Klaar: https://$address"
Write-Host 'De app herstart nu nog. Open ze na een paar minuten om te zien of alles werkt.'
