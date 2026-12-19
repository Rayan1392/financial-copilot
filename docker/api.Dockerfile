# Feature 191: the web's statement picture code, run by the API's headless Chromium for Telegram answers.
FROM node:22-bookworm-slim AS telegram-images
WORKDIR /repo/src/frontend
COPY src/frontend/package.json src/frontend/package-lock.json ./
# BUG-174: the npm cache survives builds, so npm ci downloads a package once per server.
RUN --mount=type=cache,id=npm,target=/root/.npm,sharing=locked npm ci
COPY src/frontend/ ./
RUN npm run build:telegram-image

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/backend/FinancialCopilot.API/FinancialCopilot.API.csproj src/backend/FinancialCopilot.API/
COPY src/backend/FinancialCopilot.Application/FinancialCopilot.Application.csproj src/backend/FinancialCopilot.Application/
COPY src/backend/FinancialCopilot.Billing/FinancialCopilot.Billing.csproj src/backend/FinancialCopilot.Billing/
COPY src/backend/FinancialCopilot.Domain/FinancialCopilot.Domain.csproj src/backend/FinancialCopilot.Domain/
COPY src/backend/FinancialCopilot.HedgeSolver.Contracts/FinancialCopilot.HedgeSolver.Contracts.csproj src/backend/FinancialCopilot.HedgeSolver.Contracts/
COPY src/backend/FinancialCopilot.Infrastructure/FinancialCopilot.Infrastructure.csproj src/backend/FinancialCopilot.Infrastructure/
# BUG-174: NuGet packages live in a BuildKit cache that survives builds, so a package is downloaded once per server
# (restore and publish both mount it; publish runs --no-restore and reads the same folder).
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet restore src/backend/FinancialCopilot.API/FinancialCopilot.API.csproj

COPY src/backend/ src/backend/
COPY docs/samim-font-v2.0.1/ docs/samim-font-v2.0.1/
COPY specs/141-schema-aware-semantic-query-engine/SemanticCatalog/ specs/141-schema-aware-semantic-query-engine/SemanticCatalog/
COPY specs/141-schema-aware-semantic-query-engine/artifacts/navigation-hierarchy.yaml specs/141-schema-aware-semantic-query-engine/artifacts/navigation-hierarchy.yaml
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet publish src/backend/FinancialCopilot.API/FinancialCopilot.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false
RUN rm -f /app/publish/appsettings.json /app/publish/appsettings.Development.json

FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
RUN apk add --no-cache krb5-libs chromium-headless-shell tzdata icu-libs
RUN mkdir -p /var/lib/sapioai/dpkeys && chown app /var/lib/sapioai/dpkeys
COPY --from=build /app/publish ./
COPY --from=telegram-images /repo/src/frontend/dist-telegram-image/ ./telegram-images/
COPY docker/appsettings.Production.json ./appsettings.Production.json
USER app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
ENTRYPOINT ["dotnet", "FinancialCopilot.API.dll"]
