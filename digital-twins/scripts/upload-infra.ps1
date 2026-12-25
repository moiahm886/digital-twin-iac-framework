# Creates or updates the platform. Safe to run again on a running system.
# A Bicep deployment replaces all app settings of the Function App, which removes
# the telemetry map and the link to the published code, so both are put back here.
param(
    [string]$ResourceGroup = "rg-dt-framework",
    [string]$DtName        = "dtframework-dt-instance",
    [string]$FunctionApp   = "dtframework-dt-func",
    [string]$Storage
)

function Assert-Ok($step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed." }
}

# Reuse the storage account of an earlier deployment. It holds the Event Hub
# checkpoints, so a new account would make the function read old messages again.
if (-not $Storage) {
    $found = @(az storage account list -g $ResourceGroup `
        --query "[?starts_with(name, 'dtframeworkst')].name" -o tsv)
    Assert-Ok "Looking up the storage account"
    if ($found.Count -gt 1) {
        throw "Several storage accounts found: $found. Pass the one in use with -Storage."
    }
    $Storage = if ($found.Count -eq 1) { $found[0] }
               else { "dtframeworkst" + (Get-Random -Maximum 99999) }  # must be lowercase
}

az deployment group create `
  -g $ResourceGroup `
  -f (Join-Path $PSScriptRoot "../../infrastructure/main.bicep") `
  -p storageAccountName=$Storage `
     adtDataOwnerRoleGuid="bcd981a7-7f74-457b-83e1-cceb9e632ffe" `
     dtName=$DtName `
     ehNamespaceName="dtframework-ehns" `
     functionAppName=$FunctionApp
Assert-Ok "Bicep deployment"

Push-Location $PSScriptRoot
try {
    python build-telemetry-map.py --set-app-setting `
        --function-app $FunctionApp --resource-group $ResourceGroup
    Assert-Ok "Setting the telemetry map"
} finally { Pop-Location }

Push-Location (Join-Path $PSScriptRoot "../../functionapp/EventHubToAdtFunction")
try {
    func azure functionapp publish $FunctionApp
    Assert-Ok "Publishing the function code"
} finally { Pop-Location }
