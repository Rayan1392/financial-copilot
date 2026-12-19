# Feature 188 (OQ-412): the separate hedge solver service. CP-SAT (Google OR-Tools) ships glibc-only native code, so this
# image is Ubuntu (noble) while the API stays on Alpine. Internal network only; the API reaches it at
# http://hedge-solver:8080 and falls back to its own solver when it is down.
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src

COPY src/backend/FinancialCopilot.HedgeSolver/FinancialCopilot.HedgeSolver.csproj src/backend/FinancialCopilot.HedgeSolver/
COPY src/backend/FinancialCopilot.HedgeSolver.Contracts/FinancialCopilot.HedgeSolver.Contracts.csproj src/backend/FinancialCopilot.HedgeSolver.Contracts/
COPY src/backend/FinancialCopilot.Domain/FinancialCopilot.Domain.csproj src/backend/FinancialCopilot.Domain/
# BUG-174: NuGet packages live in a BuildKit cache that survives builds, so a package is downloaded once per server
# (restore and publish both mount it; publish runs --no-restore and reads the same folder).
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet restore src/backend/FinancialCopilot.HedgeSolver/FinancialCopilot.HedgeSolver.csproj --runtime linux-x64

COPY src/backend/FinancialCopilot.HedgeSolver/ src/backend/FinancialCopilot.HedgeSolver/
COPY src/backend/FinancialCopilot.HedgeSolver.Contracts/ src/backend/FinancialCopilot.HedgeSolver.Contracts/
COPY src/backend/FinancialCopilot.Domain/ src/backend/FinancialCopilot.Domain/
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked dotnet publish src/backend/FinancialCopilot.HedgeSolver/FinancialCopilot.HedgeSolver.csproj \
    --configuration Release \
    --no-restore \
    --runtime linux-x64 \
    --self-contained false \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
USER app
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "FinancialCopilot.HedgeSolver.dll"]
