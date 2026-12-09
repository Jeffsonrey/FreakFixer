<#
.SYNOPSIS
  Deploys FreakFixer to Azure: Azure SQL (free offer) + Azure Container Apps.

.DESCRIPTION
  Safe to run again: the first run creates everything, later runs build new images
  and roll them out. Settings come from the same .env file docker compose uses
  (JWT_KEY, ADMIN_EMAIL, ADMIN_PASSWORD, Google/Facebook keys). On the first run the
  script adds the Azure-only values it needs to that file:
    AZURE_SUFFIX        makes the globally unique names (SQL server, registry)
    AZURE_SQL_PASSWORD  password of the Azure SQL admin login

  Needs: Azure CLI (signed in with `az login`) and Docker Desktop running.

.EXAMPLE
  ./deploy/azure/deploy.ps1
  ./deploy/azure/deploy.ps1 -Location westus2
#>
[CmdletBinding()]
param(
    [string]$ResourceGroup = "freakfixer-rg",
    [string]$Location = "francecentral",
    [string]$EnvFile = (Join-Path $PSScriptRoot "..\..\.env")
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path

function Invoke-Az {
    # Runs az and stops the script if it fails. Returns trimmed text output.
    $output = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args -join ' ') failed (exit $LASTEXITCODE)." }
    if ($null -eq $output) { return "" }
    return ($output -join "`n").Trim()
}

function Test-Az {
    # Runs az quietly and returns $true if it succeeded (used for "does it exist?").
    & az @args *> $null
    return $LASTEXITCODE -eq 0
}

function Invoke-Docker {
    & docker @args
    if ($LASTEXITCODE -ne 0) { throw "docker $($args -join ' ') failed (exit $LASTEXITCODE)." }
}

function New-RandomText([int]$length, [string]$alphabet) {
    -join (1..$length | ForEach-Object { $alphabet[[System.Security.Cryptography.RandomNumberGenerator]::GetInt32($alphabet.Length)] })
}

function Read-EnvFile([string]$path) {
    $values = @{}
    foreach ($line in Get-Content $path) {
        if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)$') { $values[$Matches[1]] = $Matches[2].Trim().Trim('"') }
    }
    return $values
}

function Step([string]$text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

# --- Settings ---------------------------------------------------------------------
if (-not (Test-Path $EnvFile)) { throw "No .env file at $EnvFile. Copy .env.example to .env and fill it in first." }
$envFilePath = (Resolve-Path $EnvFile).Path
$settings = Read-EnvFile $envFilePath

$added = @()
if (-not $settings["AZURE_SUFFIX"]) {
    $settings["AZURE_SUFFIX"] = New-RandomText 6 "abcdefghijkmnpqrstuvwxyz23456789"
    $added += "AZURE_SUFFIX=$($settings["AZURE_SUFFIX"])"
}
if (-not $settings["AZURE_SQL_PASSWORD"]) {
    # Letters and digits only, so it is safe inside a connection string and on the command line.
    $settings["AZURE_SQL_PASSWORD"] = "Az1" + (New-RandomText 29 "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789")
    $added += "AZURE_SQL_PASSWORD=$($settings["AZURE_SQL_PASSWORD"])"
}
if ($added.Count -gt 0) {
    Add-Content -Path $envFilePath -Value (@("", "# Azure deployment (added by deploy/azure/deploy.ps1). Keep these: they name and unlock the Azure resources.") + $added)
    Write-Host "Added $($added.Count) Azure value(s) to $envFilePath"
}

foreach ($required in "JWT_KEY", "ADMIN_EMAIL", "ADMIN_PASSWORD") {
    if (-not $settings[$required]) { throw "Set $required in $envFilePath first." }
}
# az runs through cmd.exe on Windows, which mangles these characters in arguments.
foreach ($key in "JWT_KEY", "ADMIN_EMAIL", "ADMIN_PASSWORD", "DEMO_USER_PASSWORD", "GOOGLE_CLIENT_ID", "GOOGLE_CLIENT_SECRET", "FACEBOOK_APP_ID", "FACEBOOK_APP_SECRET") {
    if ($settings[$key] -match '[&|^%!<>"\s]') { throw "$key in $envFilePath contains a character (& | ^ % ! < > `" or a space) that can't be passed to az safely. Change the value and try again." }
}

$suffix = $settings["AZURE_SUFFIX"]
$sqlServer = "freakfixer-sql-$suffix"
$sqlAdmin = "freakfixeradmin"
$database = "FreakFixerClinic"
$registry = "freakfixer$suffix"
$environment = "freakfixer-env"
$apiApp = "freakfixer-api"
$webApp = "freakfixer-web"
$logWorkspace = "freakfixer-logs"
$insights = "freakfixer-insights"
$tag = (Get-Date -Format "yyyyMMdd-HHmmss")

# --- Prerequisites ----------------------------------------------------------------
Step "Checking Azure sign-in and Docker"
$account = Invoke-Az account show --query "{name:name, id:id}" -o json | ConvertFrom-Json
Write-Host "Subscription: $($account.name)"
& docker info *> $null
if ($LASTEXITCODE -ne 0) { throw "Docker isn't running. Start Docker Desktop and run this again." }

Step "Preparing the Azure CLI and resource providers"
Invoke-Az extension add --name containerapp --upgrade --only-show-errors | Out-Null
Invoke-Az extension add --name application-insights --upgrade --only-show-errors | Out-Null
foreach ($provider in "Microsoft.App", "Microsoft.OperationalInsights", "Microsoft.Insights", "Microsoft.ContainerRegistry", "Microsoft.Sql") {
    Invoke-Az provider register --namespace $provider --wait | Out-Null
}

Step "Resource group $ResourceGroup in $Location"
Invoke-Az group create --name $ResourceGroup --location $Location -o none | Out-Null

# --- Database ---------------------------------------------------------------------
Step "Azure SQL server $sqlServer"
if (-not (Test-Az sql server show --name $sqlServer --resource-group $ResourceGroup)) {
    Invoke-Az sql server create --name $sqlServer --resource-group $ResourceGroup --location $Location `
        --admin-user $sqlAdmin --admin-password $settings["AZURE_SQL_PASSWORD"] -o none | Out-Null
} else {
    # Keeps the server password in step with .env if it was changed there.
    Invoke-Az sql server update --name $sqlServer --resource-group $ResourceGroup --admin-password $settings["AZURE_SQL_PASSWORD"] -o none | Out-Null
}
# 0.0.0.0 - 0.0.0.0 means "allow Azure services" (the container apps), not the whole internet.
if (-not (Test-Az sql server firewall-rule show --name AllowAzureServices --server $sqlServer --resource-group $ResourceGroup)) {
    Invoke-Az sql server firewall-rule create --name AllowAzureServices --server $sqlServer --resource-group $ResourceGroup `
        --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none | Out-Null
}

Step "Database $database (free offer: pauses when idle, never bills)"
if (-not (Test-Az sql db show --name $database --server $sqlServer --resource-group $ResourceGroup)) {
    Invoke-Az sql db create --name $database --server $sqlServer --resource-group $ResourceGroup `
        --edition GeneralPurpose --family Gen5 --capacity 2 --compute-model Serverless `
        --use-free-limit --free-limit-exhaustion-behavior AutoPause -o none | Out-Null
}
$connection = "Server=tcp:$sqlServer.database.windows.net,1433;Database=$database;UID=$sqlAdmin;PWD=$($settings["AZURE_SQL_PASSWORD"]);Encrypt=True;TrustServerCertificate=False;MultipleActiveResultSets=True;Timeout=60"

# --- Monitoring -------------------------------------------------------------------
# Application Insights collects requests, SQL calls, exceptions and the booking log messages
# from both apps. The first 5 GB of data a month are free, far more than a class project sends.
Step "Application Insights $insights"
if (-not (Test-Az monitor log-analytics workspace show --workspace-name $logWorkspace --resource-group $ResourceGroup)) {
    Invoke-Az monitor log-analytics workspace create --workspace-name $logWorkspace --resource-group $ResourceGroup --location $Location -o none | Out-Null
}
$workspaceId = Invoke-Az monitor log-analytics workspace show --workspace-name $logWorkspace --resource-group $ResourceGroup --query id -o tsv
if (-not (Test-Az monitor app-insights component show --app $insights --resource-group $ResourceGroup)) {
    Invoke-Az monitor app-insights component create --app $insights --resource-group $ResourceGroup --location $Location `
        --kind web --application-type web --workspace $workspaceId -o none | Out-Null
}
$insightsConnection = Invoke-Az monitor app-insights component show --app $insights --resource-group $ResourceGroup --query connectionString -o tsv

# --- Images -----------------------------------------------------------------------
Step "Container registry $registry"
if (-not (Test-Az acr show --name $registry --resource-group $ResourceGroup)) {
    Invoke-Az acr create --name $registry --resource-group $ResourceGroup --location $Location --sku Basic --admin-enabled true -o none | Out-Null
}
$registryServer = Invoke-Az acr show --name $registry --query loginServer -o tsv
$registryPassword = Invoke-Az acr credential show --name $registry --query "passwords[0].value" -o tsv

Step "Building and pushing images (tag $tag)"
Invoke-Az acr login --name $registry | Out-Null
$apiImage = "$registryServer/freakfixer-api:$tag"
$webImage = "$registryServer/freakfixer-web:$tag"
Invoke-Docker build --platform linux/amd64 -t $apiImage -f (Join-Path $repoRoot "FreakFixer.Api/Dockerfile") $repoRoot
Invoke-Docker build --platform linux/amd64 -t $webImage -f (Join-Path $repoRoot "FreakFixer.Web/Dockerfile") $repoRoot
Invoke-Docker push $apiImage
Invoke-Docker push $webImage

# --- Container Apps ---------------------------------------------------------------
Step "Container Apps environment $environment"
if (-not (Test-Az containerapp env show --name $environment --resource-group $ResourceGroup)) {
    Invoke-Az containerapp env create --name $environment --resource-group $ResourceGroup --location $Location -o none | Out-Null
}

function Deploy-App([string]$name, [string]$image, [string]$ingress, [string[]]$secrets, [string[]]$envVars, [string[]]$oldEnvVars = @(), [string[]]$oldSecrets = @()) {
    if (-not (Test-Az containerapp show --name $name --resource-group $ResourceGroup)) {
        Invoke-Az containerapp create --name $name --resource-group $ResourceGroup --environment $environment `
            --image $image --ingress $ingress --target-port 8080 `
            --registry-server $registryServer --registry-username $registry --registry-password $registryPassword `
            --cpu 0.25 --memory 0.5Gi --min-replicas 0 --max-replicas 1 `
            --secrets @secrets --env-vars @envVars -o none | Out-Null
    } else {
        Invoke-Az containerapp secret set --name $name --resource-group $ResourceGroup --secrets @secrets -o none | Out-Null
        Invoke-Az containerapp update --name $name --resource-group $ResourceGroup --image $image --set-env-vars @envVars -o none | Out-Null
        # Settings an earlier version used but this one doesn't: remove them (ignored if already gone).
        $present = (Invoke-Az containerapp show --name $name --resource-group $ResourceGroup --query "properties.template.containers[0].env[].name" -o tsv) -split "`n"
        $stale = @($oldEnvVars | Where-Object { $present -contains $_ })
        if ($stale.Count -gt 0) { Invoke-Az containerapp update --name $name --resource-group $ResourceGroup --remove-env-vars @stale -o none | Out-Null }
        $presentSecrets = (Invoke-Az containerapp secret list --name $name --resource-group $ResourceGroup --query "[].name" -o tsv) -split "`n"
        $staleSecrets = @($oldSecrets | Where-Object { $presentSecrets -contains $_ })
        if ($staleSecrets.Count -gt 0) { Invoke-Az containerapp secret remove --name $name --resource-group $ResourceGroup --secret-names @staleSecrets -o none | Out-Null }
        Invoke-Az containerapp ingress update --name $name --resource-group $ResourceGroup --type $ingress -o none | Out-Null
    }
}

# The API has a public address because new environments are "express" ones, where an
# internal app can't be reached from the website (the .internal address has no matching
# certificate and plain HTTP isn't allowed). Every API call except the public service
# catalog needs a sign-in token that only the website can mint (signed with JWT_KEY).
Step "API app $apiApp"
# The API is the only app with the database connection. It also owns the accounts, so the first
# admin and the demo accounts (DEMO_USER_PASSWORD) are created by the API.
$apiSecrets = @(
    "db-connection=$connection",
    "jwt-key=$($settings["JWT_KEY"])",
    "appinsights=$insightsConnection",
    "admin-password=$($settings["ADMIN_PASSWORD"])",
    "demo-password=$(if ($settings["DEMO_USER_PASSWORD"]) { $settings["DEMO_USER_PASSWORD"] } else { "none" })"
)
$apiEnv = @(
    "ConnectionStrings__ClinicDatabase=secretref:db-connection",
    "Jwt__SigningKey=secretref:jwt-key",
    "APPLICATIONINSIGHTS_CONNECTION_STRING=secretref:appinsights",
    "OTEL_SERVICE_NAME=freakfixer-api",
    "BootstrapAdmin__Email=$($settings["ADMIN_EMAIL"])",
    "BootstrapAdmin__Password=secretref:admin-password"
)
if ($settings["DEMO_USER_PASSWORD"]) { $apiEnv += "DemoUsers__Password=secretref:demo-password" }
Deploy-App $apiApp $apiImage "external" $apiSecrets $apiEnv
$apiHost = Invoke-Az containerapp show --name $apiApp --resource-group $ResourceGroup --query properties.configuration.ingress.fqdn -o tsv

Step "Website app $webApp"
# The website has no database connection: it reaches everything through the API.
$webSecrets = @(
    "jwt-key=$($settings["JWT_KEY"])",
    "appinsights=$insightsConnection",
    "google-secret=$(if ($settings["GOOGLE_CLIENT_SECRET"]) { $settings["GOOGLE_CLIENT_SECRET"] } else { "none" })",
    "facebook-secret=$(if ($settings["FACEBOOK_APP_SECRET"]) { $settings["FACEBOOK_APP_SECRET"] } else { "none" })"
)
$webEnv = @(
    "Jwt__SigningKey=secretref:jwt-key",
    "Api__BaseUrl=https://$apiHost/",
    "ASPNETCORE_FORWARDEDHEADERS_ENABLED=true",
    "APPLICATIONINSIGHTS_CONNECTION_STRING=secretref:appinsights",
    "OTEL_SERVICE_NAME=freakfixer-web"
)
# Social sign-in is only switched on when both halves of a key pair are in .env.
if ($settings["GOOGLE_CLIENT_ID"] -and $settings["GOOGLE_CLIENT_SECRET"]) {
    $webEnv += "Authentication__Google__ClientId=$($settings["GOOGLE_CLIENT_ID"])", "Authentication__Google__ClientSecret=secretref:google-secret"
}
if ($settings["FACEBOOK_APP_ID"] -and $settings["FACEBOOK_APP_SECRET"]) {
    $webEnv += "Authentication__Facebook__AppId=$($settings["FACEBOOK_APP_ID"])", "Authentication__Facebook__AppSecret=secretref:facebook-secret"
}
Deploy-App $webApp $webImage "external" $webSecrets $webEnv `
    -oldEnvVars @("ConnectionStrings__ClinicDatabase", "BootstrapAdmin__Email", "BootstrapAdmin__Password", "DemoUsers__Password") `
    -oldSecrets @("db-connection", "admin-password", "demo-password")
$webHost = Invoke-Az containerapp show --name $webApp --resource-group $ResourceGroup --query properties.configuration.ingress.fqdn -o tsv

Step "Done"
Write-Host "Website: https://$webHost" -ForegroundColor Green
Write-Host "Admin sign-in: $($settings["ADMIN_EMAIL"]) (password: ADMIN_PASSWORD in .env)"
Write-Host "Monitoring: Azure portal > $ResourceGroup > $insights (Live metrics, Failures, Transaction search)"
Write-Host "The first visit after a quiet spell can take up to a minute while the app and database wake up."
Write-Host "For Google/Facebook sign-in, add these redirect URLs in their developer consoles:"
Write-Host "  https://$webHost/signin-google"
Write-Host "  https://$webHost/signin-facebook"
