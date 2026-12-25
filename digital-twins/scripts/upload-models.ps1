# Uploads the core models, then one folder per domain. Names no domain: a new
# folder under ../models is picked up without changing this script.
#   .\upload-models.ps1                     all models, for an empty twin instance
#   .\upload-models.ps1 -Domain <folder>    one new domain, for a running instance
param(
    [string]$DtName = "dtframework-dt-instance",
    [string]$Domain
)

$models = Join-Path $PSScriptRoot "../models"

if ($Domain) {
    $folders = @($Domain)
} else {
    $folders = @("core") + @(Get-ChildItem $models -Directory |
        Where-Object Name -ne "core" | Sort-Object Name | ForEach-Object Name)
}

foreach ($folder in $folders) {
    Write-Host "uploading $folder"
    az dt model create --dt-name $DtName --from-directory (Join-Path $models $folder)
    if ($LASTEXITCODE -ne 0) { throw "Model upload failed for '$folder'." }
}
