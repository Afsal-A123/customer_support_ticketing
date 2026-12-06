# HelpDesk360 Azure Infrastructure (Bicep)

This directory defines Infrastructure as Code (IaC) templates for deploying **HelpDesk360** to Microsoft Azure without committing credentials or auto-provisioning paid resources.

## Resources Defined in `main.bicep`

- **Compute**: Azure Container Registry + Azure Container Apps Environment (`api` & `frontend` apps, System-Assigned Managed Identity)
- **Database**: Azure Database for PostgreSQL Flexible Server (`helpdesk360` database)
- **Messaging & Secrets**: Azure Service Bus (`helpdesk-events` topic), Azure Key Vault (RBAC enabled + `Key Vault Secrets User` role assigned to API identity)
- **Observability & Storage**: Log Analytics Workspace, Application Insights, Azure Storage Account
- **Optional AI (`deployAzureAi = true`)**: Azure AI Search & Azure OpenAI accounts (opt-in only)

## Preview Changes Safely (`what-if`)

```bash
az group create --name rg-helpdesk360-staging --location eastus

az deployment group what-if \
  --resource-group rg-helpdesk360-staging \
  --template-file infra/main.bicep \
  --parameters infra/main.bicepparam \
  --parameters postgresAdminPassword='<strong-password>'
```

## Required Key Vault Secrets (via Managed Identity)

Once Key Vault is created, store runtime secrets using `--` section separators:

- `ConnectionStrings--DefaultConnection`
- `Jwt--SigningKey`
- `Email--SmtpPassword` (when `Email:Provider=Smtp`)
- `AzureOpenAI--ApiKey` (when `AzureOpenAI:Enabled=true`)
- `AzureSearch--ApiKey` (when `AzureSearch:Enabled=true`)

## GitHub Actions OIDC Deployment Setup

Configure a federated credential on a Microsoft Entra App Registration for `.github/workflows/deploy-azure.yml` and populate GitHub Environment variables:

- `AZURE_CLIENT_ID`
- `AZURE_TENANT_ID`
- `AZURE_SUBSCRIPTION_ID`
