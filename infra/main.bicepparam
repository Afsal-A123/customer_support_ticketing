using './main.bicep'

param environmentName = 'staging'
param nameSuffix = 'dev01'
param postgresAdminLogin = 'helpdeskadmin'
param postgresAdminPassword = 'REPLACE_VIA_AZURE_CLI_OR_KEYVAULT'
param imageTag = 'latest'
param deployAzureAi = false
