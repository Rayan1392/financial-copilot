# Feature 204: the private Sapio MCP host (FinancialCopilot.McpServer). Read-only market tools over Sapio's own data.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/backend/FinancialCopilot.McpServer/FinancialCopilot.McpServer.csproj src/backend/FinancialCopilot.McpServer/
COPY src/backend/FinancialCopilot.Application/FinancialCopilot.Application.csproj src/backend/FinancialCopilot.Application/
COPY src/backend/FinancialCopilot.Billing/FinancialCopilot.Billing.csproj src/backend/FinancialCopilot.Billing/
COPY src/backend/FinancialCopilot.Domain/FinancialCopilot.Domain.csproj src/backend/FinancialCopilot.Domain/
COPY src/backend/FinancialCopilot.HedgeSolver.Contracts/FinancialCopilot.HedgeSolver.Contracts.csproj src/backend/FinancialCopilot.HedgeSolver.Contracts/
COPY src/backend/FinancialCopilot.Infrastructure/FinancialCopilot.Infrastructure.csproj src/backend/FinancialCopilot.Infrastructure/
# BUG-174: NuGet packages live in a BuildKit cache that survives builds, so a package is downloaded once per server
# (restore and publish both mount it; publish runs --no-restore and reads the same folder).
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet restore src/backend/FinancialCopilot.McpServer/FinancialCopilot.McpServer.csproj

COPY src/backend/ src/backend/
# Infrastructure embeds the Samim font (statement pictures); the build fails without it.
COPY docs/samim-font-v2.0.1/ docs/samim-font-v2.0.1/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet publish src/backend/FinancialCopilot.McpServer/FinancialCopilot.McpServer.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false
RUN rm -f /app/publish/appsettings.json /app/publish/appsettings.Development.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
# icu-libs: the Persian (Jalali) calendar and Persian text comparison need full globalization.
RUN apk add --no-cache krb5-libs tzdata icu-libs
COPY --from=build /app/publish ./
USER app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENTRYPOINT ["dotnet", "FinancialCopilot.McpServer.dll"]
