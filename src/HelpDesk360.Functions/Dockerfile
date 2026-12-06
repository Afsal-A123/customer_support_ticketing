FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props global.json ./
COPY src/HelpDesk360.Contracts/HelpDesk360.Contracts.csproj src/HelpDesk360.Contracts/
COPY src/HelpDesk360.Domain/HelpDesk360.Domain.csproj src/HelpDesk360.Domain/
COPY src/HelpDesk360.Application/HelpDesk360.Application.csproj src/HelpDesk360.Application/
COPY src/HelpDesk360.Infrastructure/HelpDesk360.Infrastructure.csproj src/HelpDesk360.Infrastructure/
COPY src/HelpDesk360.Functions/HelpDesk360.Functions.csproj src/HelpDesk360.Functions/

RUN dotnet restore src/HelpDesk360.Functions/HelpDesk360.Functions.csproj

COPY src/ src/
RUN dotnet publish src/HelpDesk360.Functions/HelpDesk360.Functions.csproj -c Release -o /home/site/wwwroot --no-restore

FROM --platform=linux/amd64 mcr.microsoft.com/azure-functions/dotnet-isolated:4-dotnet-isolated10.0 AS runtime
ENV AzureWebJobsScriptRoot=/home/site/wwwroot \
    AzureFunctionsJobHost__Logging__Console__IsEnabled=true

COPY --from=build /home/site/wwwroot /home/site/wwwroot
