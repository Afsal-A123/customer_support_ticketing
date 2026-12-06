FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props global.json ./
COPY src/HelpDesk360.Contracts/HelpDesk360.Contracts.csproj src/HelpDesk360.Contracts/
COPY src/HelpDesk360.Domain/HelpDesk360.Domain.csproj src/HelpDesk360.Domain/
COPY src/HelpDesk360.Application/HelpDesk360.Application.csproj src/HelpDesk360.Application/
COPY src/HelpDesk360.Infrastructure/HelpDesk360.Infrastructure.csproj src/HelpDesk360.Infrastructure/
COPY src/HelpDesk360.API/HelpDesk360.API.csproj src/HelpDesk360.API/

RUN dotnet restore src/HelpDesk360.API/HelpDesk360.API.csproj

COPY src/ src/
RUN dotnet publish src/HelpDesk360.API/HelpDesk360.API.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "HelpDesk360.API.dll"]
