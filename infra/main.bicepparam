using 'main.bicep'

// The deploy passes everything in environment variables, so no secret is ever on a command line.
param images = readEnvironmentVariable('IMAGES')
param version = readEnvironmentVariable('IMAGE_VERSION')
param publishApps = bool(readEnvironmentVariable('PUBLISH_APPS'))
param databaseConnection = readEnvironmentVariable('DATABASE_CONNECTION')
param gatewayDatabaseConnection = readEnvironmentVariable('GATEWAY_DATABASE_CONNECTION')
param gatewayApiKey = readEnvironmentVariable('GATEWAY_API_KEY')
param webhookSecret = readEnvironmentVariable('WEBHOOK_SECRET')
param ticketTokenKey = readEnvironmentVariable('TICKET_TOKEN_KEY')
param adminPassword = readEnvironmentVariable('ADMIN_PASSWORD')
