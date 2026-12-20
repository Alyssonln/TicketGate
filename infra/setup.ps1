<#
Prepares, once, what the deploy needs: a resource group, an identity this repository's main branch signs in as
(OIDC, so no Azure password is stored), another for the usage guard, and the secrets. Nothing created here is billed. Safe to run again: secrets
that already exist are kept, except the connection strings, which are asked for again.

Before it: `az login`, `gh auth login`, and two databases in the Neon project, "ticketgate" and "fakepix".
#>
param(
    [string] $ResourceGroup = 'ticketgate',
    [string] $Location = 'brazilsouth'
)

$ErrorActionPreference = 'Stop'
$OutputEncoding = New-Object System.Text.ASCIIEncoding
Set-Location (Split-Path $PSScriptRoot)

function Invoke-Checked([scriptblock] $Command) {
    $output = & $Command
    if ($LASTEXITCODE -ne 0) { throw "Failed: $Command" }
    $output
}

function New-Secret {
    $bytes = New-Object byte[] 32
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    [Convert]::ToBase64String($bytes)
}

$repository = Invoke-Checked { gh repo view --json nameWithOwner --jq .nameWithOwner }
$account = Invoke-Checked { az account show --output json } | Out-String | ConvertFrom-Json
Write-Host "Repository:   $repository"
Write-Host "Subscription: $($account.name) ($($account.user.name))"
if ((Read-Host 'Continue? (y/n)') -ne 'y') { return }

# The connection string, from Neon's "Connect" button. Typed hidden, and only ever sent to GitHub's secrets.
$secure = Read-Host 'Neon connection string (postgresql://...)' -AsSecureString
$uri = [Uri] (New-Object System.Net.NetworkCredential('', $secure)).Password.Trim()
$user, $password = $uri.UserInfo.Split(':', 2) | ForEach-Object { [Uri]::UnescapeDataString($_) }
if ($uri.Scheme -notin 'postgresql', 'postgres' -or -not $password) { throw 'That is not a postgresql://user:password@host/... address.' }
# The direct address: migrations need a session of their own, which Neon's pooler does not give.
$server = $uri.Host -replace '-pooler\.', '.'
function Get-ConnectionString([string] $Database) {
    "Host=$server;Database=$Database;Username=$user;Password='$($password.Replace("'", "''"))';SSL Mode=VerifyFull;Maximum Pool Size=20;Timeout=60;GSS Encryption Mode=Disable"
}

Write-Host 'Azure: providers, resource group and identity...'
foreach ($provider in 'Microsoft.App', 'Microsoft.OperationalInsights', 'Microsoft.Insights', 'Microsoft.ManagedIdentity') {
    Invoke-Checked { az provider register --namespace $provider --wait } | Out-Null
}
$groupId = Invoke-Checked { az group create --name $ResourceGroup --location $Location --query id --output tsv }

$appName = 'ticketgate-github-deploy'
$clientId = Invoke-Checked { az ad app list --display-name $appName --query '[0].appId' --output tsv }
if (-not $clientId) {
    $clientId = Invoke-Checked { az ad app create --display-name $appName --query appId --output tsv }
}
$principalId = Invoke-Checked { az ad sp list --filter "appId eq '$clientId'" --query '[0].id' --output tsv }
if (-not $principalId) {
    $principalId = Invoke-Checked { az ad sp create --id $clientId --query id --output tsv }
}

# Only this resource group, and only from main.
Invoke-Checked {
    az role assignment create --assignee-object-id $principalId --assignee-principal-type ServicePrincipal --role Contributor --scope $groupId
} | Out-Null

# What the usage guard runs as (guard.sh): reads how much the apps used, and stops or starts them. Only in this group.
$guardId = Invoke-Checked { az identity create --name ticketgate-usage-guard --resource-group $ResourceGroup --location $Location --query principalId --output tsv }
foreach ($role in 'Monitoring Reader', 'Container Apps Contributor') {
    Invoke-Checked {
        az role assignment create --assignee-object-id $guardId --assignee-principal-type ServicePrincipal --role $role --scope $groupId
    } | Out-Null
}

# How GitHub names this repository in its tokens (newer repositories carry their numeric ids).
$subject = Invoke-Checked { gh api "repos/$repository/actions/oidc/customization/sub" } | Out-String | ConvertFrom-Json
$prefix = if ($subject.sub_claim_prefix) { $subject.sub_claim_prefix } else { "repo:$repository" }
$existing = Invoke-Checked { az ad app federated-credential list --id $clientId --query "[?name=='main'].name" --output tsv }
if (-not $existing) {
    $file = New-TemporaryFile
    try {
        $credential = @{
            name      = 'main'
            issuer    = 'https://token.actions.githubusercontent.com'
            subject   = "${prefix}:ref:refs/heads/main"
            audiences = @('api://AzureADTokenExchange')
        } | ConvertTo-Json
        [System.IO.File]::WriteAllText($file.FullName, $credential)
        Invoke-Checked { az ad app federated-credential create --id $clientId --parameters "@$($file.FullName)" } | Out-Null
    }
    finally { Remove-Item $file.FullName }
}

Write-Host 'GitHub: variables and secrets...'
$kept = @(Invoke-Checked { gh secret list --repo $repository --json name --jq '.[].name' })
foreach ($name in 'GATEWAY_API_KEY', 'WEBHOOK_SECRET', 'TICKET_TOKEN_KEY', 'ADMIN_PASSWORD') {
    if ($kept -notcontains $name) {
        Invoke-Checked { New-Secret | gh secret set $name --repo $repository } | Out-Null
    }
}
Invoke-Checked { Get-ConnectionString 'ticketgate' | gh secret set DATABASE_CONNECTION --repo $repository } | Out-Null
Invoke-Checked { Get-ConnectionString 'fakepix' | gh secret set GATEWAY_DATABASE_CONNECTION --repo $repository } | Out-Null

Invoke-Checked { gh variable set AZURE_TENANT_ID --body $account.tenantId --repo $repository }
Invoke-Checked { gh variable set AZURE_SUBSCRIPTION_ID --body $account.id --repo $repository }
Invoke-Checked { gh variable set AZURE_RESOURCE_GROUP --body $ResourceGroup --repo $repository }
# Last: its presence is what turns the deploy on.
Invoke-Checked { gh variable set AZURE_CLIENT_ID --body $clientId --repo $repository }

Write-Host 'Done. The next push to main publishes the demo.' -ForegroundColor Green
