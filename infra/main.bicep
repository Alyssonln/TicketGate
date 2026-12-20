// The public demo at zero cost (ADR 0004). Two passes (.github/workflows/ci.yml): the first, with publishApps=false,
// creates the environment and the migrations Job; once that Job has run, the second publishes everything else.
// Nothing here has a fixed price. What is billed by use is bounded: one replica at most, scale to zero, a daily log cap.

param location string = resourceGroup().location

@description('The container images, without the tag: <images>:api-<version>, gateway-, migrations- and sweeps-.')
param images string

@description('Tag suffix of the images to run (the commit).')
param version string

@description('False on the pass that comes before the migrations.')
param publishApps bool

@secure()
@description('Npgsql connection string of the platform\'s database (Neon).')
param databaseConnection string

@secure()
@description('Npgsql connection string of the gateway\'s database (Neon).')
param gatewayDatabaseConnection string

@secure()
param gatewayApiKey string

@secure()
param webhookSecret string

@secure()
@description('The Tickets\' QR tokens are derived from it: never change it once in use.')
param ticketTokenKey string

@secure()
param adminPassword string

var name = 'ticketgate'
var adminEmail = 'admin@ticketgate.local'
// Enough for .NET (guard.sh counts on this size), and 180,000 free vCPU-seconds a month are 200 hours of one of these.
var small = { cpu: json('0.25'), memory: '0.5Gi' }

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${name}-logs'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    // 5 GB a month are free; past the cap, collection stops until the next day instead of costing.
    workspaceCapping: { dailyQuotaGb: json('0.15') }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${name}-insights'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
  }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${name}-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
    workloadProfiles: [{ name: 'Consumption', workloadProfileType: 'Consumption' }]
  }
}

var apiUrl = 'https://${name}.${environment.properties.defaultDomain}'
var gatewayUrl = 'https://${name}-pix.${environment.properties.defaultDomain}'

var databaseSecret = { name: 'database', value: databaseConnection }
var insightsSecret = { name: 'insights', value: insights.properties.ConnectionString }
var gatewayKeySecret = { name: 'gateway-api-key', value: gatewayApiKey }
var webhookSecretSecret = { name: 'webhook-secret', value: webhookSecret }
var ticketKeySecret = { name: 'ticket-token-key', value: ticketTokenKey }
var adminPasswordSecret = { name: 'admin-password', value: adminPassword }

var platformEnv = [
  { name: 'ConnectionStrings__ticketgate', secretRef: 'database' }
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'insights' }
  { name: 'Tickets__TokenKey', secretRef: 'ticket-token-key' }
]
// Each container also names itself (OTEL_SERVICE_NAME), which is how Application Insights tells them apart.
// A sleeping gateway takes a while to answer the first call.
var gatewayClientEnv = [
  { name: 'PixGateway__BaseUrl', value: gatewayUrl }
  { name: 'PixGateway__ApiKey', secretRef: 'gateway-api-key' }
  { name: 'Http__Resilience__AttemptTimeout__Timeout', value: '00:00:45' }
  { name: 'Http__Resilience__TotalRequestTimeout__Timeout', value: '00:01:35' }
  { name: 'Http__Resilience__CircuitBreaker__SamplingDuration', value: '00:01:30' }
]
var seedEnv = [
  { name: 'Seed__Demo', value: 'true' }
  { name: 'Seed__Admin__Email', value: adminEmail }
  { name: 'Seed__Admin__Password', secretRef: 'admin-password' }
]
var seedSecrets = [databaseSecret, insightsSecret, ticketKeySecret, adminPasswordSecret]

// Started by the deploy, before the new revision.
resource migrations 'Microsoft.App/jobs@2024-03-01' = {
  name: '${name}-migrations'
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 600
      replicaRetryLimit: 0
      secrets: seedSecrets
    }
    template: {
      containers: [
        { name: 'migrations', image: '${images}:migrations-${version}', resources: small, env: concat(platformEnv, seedEnv, [{ name: 'OTEL_SERVICE_NAME', value: 'migrations' }]) }
      ]
    }
  }
}

// Every 15 minutes, not 5: Neon sleeps after 5 idle minutes, and its free 100 compute-hours a month only last if it does.
resource sweeps 'Microsoft.App/jobs@2024-03-01' = if (publishApps) {
  name: '${name}-sweeps'
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      scheduleTriggerConfig: { cronExpression: '*/15 * * * *', parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 300
      replicaRetryLimit: 0
      secrets: [databaseSecret, insightsSecret, ticketKeySecret, gatewayKeySecret]
    }
    template: {
      containers: [
        {
          name: 'sweeps'
          image: '${images}:sweeps-${version}'
          resources: small
          // The e-mails it queues link to the SPA.
          env: concat(platformEnv, gatewayClientEnv, [
            { name: 'Emails__AppUrl', value: apiUrl }
            { name: 'OTEL_SERVICE_NAME', value: 'sweeps' }
          ])
        }
      ]
    }
  }
}

// The demo starts over every day at 04:00 in Brasília (07:00 UTC).
resource demoReset 'Microsoft.App/jobs@2024-03-01' = if (publishApps) {
  name: '${name}-demo-reset'
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      scheduleTriggerConfig: { cronExpression: '0 7 * * *', parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 600
      replicaRetryLimit: 1
      secrets: seedSecrets
    }
    template: {
      containers: [
        {
          name: 'demo-reset'
          image: '${images}:migrations-${version}'
          resources: small
          env: concat(platformEnv, seedEnv, [
            { name: 'Seed__Reset', value: 'true' }
            { name: 'OTEL_SERVICE_NAME', value: 'demo-reset' }
          ])
        }
      ]
    }
  }
}

// What the usage guard signs in as. infra/setup.ps1 creates it: the deploy itself may not hand out permissions.
resource guardIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: '${name}-usage-guard'
}

// Stops the apps before the month's free quota runs out (guard.sh). Every 4 hours: both apps awake all that time use
// 7,200 vCPU-seconds, well within what its limit leaves over.
resource usageGuard 'Microsoft.App/jobs@2024-03-01' = if (publishApps) {
  name: '${name}-usage-guard'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${guardIdentity.id}': {} }
  }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      scheduleTriggerConfig: { cronExpression: '20 */4 * * *', parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 600
      replicaRetryLimit: 1
    }
    template: {
      containers: [
        {
          name: 'usage-guard'
          image: 'mcr.microsoft.com/azure-cli:2.94.0'
          command: ['/bin/bash', '-c', loadTextContent('guard.sh')]
          resources: small
          env: [
            { name: 'AZURE_CLIENT_ID', value: guardIdentity.properties.clientId }
            { name: 'RESOURCE_GROUP_ID', value: resourceGroup().id }
            { name: 'APPS', value: '${name} ${name}-pix' }
          ]
        }
      ]
    }
  }
}

resource api 'Microsoft.App/containerApps@2024-03-01' = if (publishApps) {
  name: name
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, transport: 'auto', allowInsecure: false }
      secrets: [databaseSecret, insightsSecret, ticketKeySecret, gatewayKeySecret, webhookSecretSecret]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: '${images}:api-${version}'
          resources: small
          env: concat(platformEnv, gatewayClientEnv, [
            { name: 'OTEL_SERVICE_NAME', value: 'api' }
            { name: 'PixGateway__WebhookSecret', secretRef: 'webhook-secret' }
            { name: 'Sessions__KeysInDatabase', value: 'true' }
            { name: 'Demo__Enabled', value: 'true' }
            { name: 'Demo__AdminEmail', value: adminEmail }
            { name: 'Demo__FakeBankUrl', value: gatewayUrl }
            { name: 'Emails__AppUrl', value: apiUrl }
          ])
        }
      ]
      // One at most: it bounds the cost, and the real-time hub (SignalR) has no backplane.
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

resource gateway 'Microsoft.App/containerApps@2024-03-01' = if (publishApps) {
  name: '${name}-pix'
  location: location
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: { external: true, targetPort: 8080, transport: 'auto', allowInsecure: false }
      secrets: [
        { name: 'database', value: gatewayDatabaseConnection }
        insightsSecret
        gatewayKeySecret
        webhookSecretSecret
      ]
    }
    template: {
      containers: [
        {
          name: 'gateway'
          image: '${images}:gateway-${version}'
          resources: small
          env: [
            { name: 'OTEL_SERVICE_NAME', value: 'gateway' }
            { name: 'ConnectionStrings__fakepix', secretRef: 'database' }
            { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'insights' }
            { name: 'FakePix__ApiKey', secretRef: 'gateway-api-key' }
            { name: 'FakePix__DemoMode', value: 'true' }
            { name: 'FakePix__Webhook__Secret', secretRef: 'webhook-secret' }
            { name: 'FakePix__Webhook__Url', value: '${apiUrl}/api/webhooks/pix' }
            // Its webhook worker queries the database every second: traced, that would crowd out everything else.
            { name: 'Aspire__Npgsql__EntityFrameworkCore__PostgreSQL__DisableTracing', value: 'true' }
          ]
        }
      ]
      scale: { minReplicas: 0, maxReplicas: 1 }
    }
  }
}

output url string = apiUrl
output migrationsJob string = migrations.name
