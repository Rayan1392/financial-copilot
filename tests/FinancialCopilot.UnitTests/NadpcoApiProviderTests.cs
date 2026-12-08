using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Providers;
using FinancialCopilot.Infrastructure.Financial.Providers.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using System.Text.Json;

namespace FinancialCopilot.UnitTests;

public sealed class NadpcoApiProviderTests
{
    [Fact]
    public async Task TokenProvider_ReusesCachedTokenUntilTehranDayEnds()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-06-03T10:00:00Z"));
        var tokenRequestCount = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            tokenRequestCount++;
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            return JsonResponse(new { access_token = "token-1", expires_in = 120 });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = CreateTokenProvider(httpClient, timeProvider: time);

        var first = await provider.GetTokenAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromHours(10));
        var second = await provider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-1", first);
        Assert.Equal(first, second);
        Assert.Equal(1, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_ReusesDistributedTokenAcrossProviderInstances()
    {
        var tokenRequestCount = 0;
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = "shared-token", expires_in = 120 });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        var firstProvider = CreateTokenProvider(
            httpClient,
            cache: new NadpcoApiTokenCache(distributedCache));
        var secondProvider = CreateTokenProvider(
            httpClient,
            cache: new NadpcoApiTokenCache(distributedCache));

        var first = await firstProvider.GetTokenAsync(CancellationToken.None);
        var second = await secondProvider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("shared-token", first);
        Assert.Equal(first, second);
        Assert.Equal(1, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_RefreshesTokenAfterTehranDayEnds()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-06-03T20:29:58Z"));
        var tokenRequestCount = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = $"token-{tokenRequestCount}", expires_in = 86400 });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = CreateTokenProvider(httpClient, timeProvider: time);

        var first = await provider.GetTokenAsync(CancellationToken.None);
        time.Advance(TimeSpan.FromSeconds(2));
        var second = await provider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("token-1", first);
        Assert.Equal("token-2", second);
        Assert.Equal(2, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_AuthenticationFailure_ReturnsRedactedProviderException()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Unauthorized)))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = CreateTokenProvider(httpClient, options: new NadpcoApiProviderOptions
        {
            UserName = "vendor-user",
            Password = "vendor-password"
        });

        var exception = await Assert.ThrowsAsync<FinancialProviderException>(
            () => provider.GetTokenAsync(CancellationToken.None));

        Assert.Equal(FinancialProviderErrorCode.Unauthorized, exception.Code);
        Assert.DoesNotContain("vendor-user", exception.Message);
        Assert.DoesNotContain("vendor-password", exception.Message);
    }

    [Fact]
    public async Task DataProvider_HealthCheck_UsesCachedTokenWithoutCallingVendor()
    {
        await using var dbContext = CreateProviderDbContext();
        var now = new DateTimeOffset(2026, 8, 12, 8, 0, 0, TimeSpan.Zero);
        var cache = CreateTokenCache();
        cache.SetToken("cached-token", now, now.AddHours(1));
        var vendorCalled = false;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            vendorCalled = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            cache,
            Options.Create(new NadpcoApiProviderOptions()),
            new MutableTimeProvider(now),
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        var result = await provider.CheckAsync(CancellationToken.None);

        Assert.Equal(ProviderHealthStatus.Healthy, result.Status);
        Assert.False(vendorCalled);
    }

    [Fact]
    public async Task DataProvider_HealthCheck_WithEmptyCache_IsDegradedWithoutCallingVendor()
    {
        await using var dbContext = CreateProviderDbContext();
        var vendorCalled = false;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            vendorCalled = true;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions()),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        var result = await provider.CheckAsync(CancellationToken.None);

        Assert.Equal(ProviderHealthStatus.Degraded, result.Status);
        Assert.False(vendorCalled);
    }

    [Fact]
    public async Task AuthHandler_AddsBearerHeaderAndRetriesOnceAfter401()
    {
        var tokenProvider = new SequenceTokenProvider("expired-token", "fresh-token");
        var dataRequestCount = 0;
        var capturedTokens = new List<string>();
        var inner = new StubHttpMessageHandler(request =>
        {
            dataRequestCount++;
            capturedTokens.Add(request.Headers.Authorization?.Parameter ?? string.Empty);
            return new HttpResponseMessage(dataRequestCount == 1 ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
        });
        using var client = new HttpClient(new NadpcoApiAuthHandler(tokenProvider) { InnerHandler = inner })
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        using var response = await client.PostAsync(
            "api/v2/CompanyFundamentalIndex/Values",
            new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["expired-token", "fresh-token"], capturedTokens);
        Assert.Equal(1, tokenProvider.Invalidations);
    }

    [Fact]
    public async Task AuthHandler_RetriesOnceAfter403()
    {
        var tokenProvider = new SequenceTokenProvider("expired-token", "fresh-token");
        var dataRequestCount = 0;
        var capturedTokens = new List<string>();
        var inner = new StubHttpMessageHandler(request =>
        {
            dataRequestCount++;
            capturedTokens.Add(request.Headers.Authorization?.Parameter ?? string.Empty);
            return new HttpResponseMessage(dataRequestCount == 1 ? HttpStatusCode.Forbidden : HttpStatusCode.OK);
        });
        using var client = new HttpClient(new NadpcoApiAuthHandler(tokenProvider) { InnerHandler = inner })
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        using var response = await client.PostAsync(
            "api/v2/CompanyFundamentalIndex/Values",
            new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["expired-token", "fresh-token"], capturedTokens);
        Assert.Equal(1, tokenProvider.Invalidations);
    }

    [Fact]
    public async Task AuthHandler_RetriesOnceAfterInvalidTokenBody()
    {
        var tokenProvider = new SequenceTokenProvider("expired-token", "fresh-token");
        var dataRequestCount = 0;
        var capturedTokens = new List<string>();
        var inner = new StubHttpMessageHandler(request =>
        {
            dataRequestCount++;
            capturedTokens.Add(request.Headers.Authorization?.Parameter ?? string.Empty);
            return dataRequestCount == 1
                ? new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("{\"message\":\"توکن صحیح نیست\"}", Encoding.UTF8, "application/json")
                }
                : new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new HttpClient(new NadpcoApiAuthHandler(tokenProvider) { InnerHandler = inner })
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        using var response = await client.PostAsync(
            "api/v2/CompanyFundamentalIndex/Values",
            new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["expired-token", "fresh-token"], capturedTokens);
        Assert.Equal(1, tokenProvider.Invalidations);
    }

    [Fact]
    public async Task AuthHandler_SkipsBearerTokenForCompanyCatalogEndpoint()
    {
        var tokenProvider = new SequenceTokenProvider("should-not-be-used");
        var requestCount = 0;
        var inner = new StubHttpMessageHandler(request =>
        {
            requestCount++;
            Assert.Null(request.Headers.Authorization);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.EndsWith(
                "/api/v3/BaseInfo/Companies",
                request.RequestUri!.AbsolutePath,
                StringComparison.OrdinalIgnoreCase);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var client = new HttpClient(new NadpcoApiAuthHandler(tokenProvider) { InnerHandler = inner })
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        using var response = await client.GetAsync("api/v3/BaseInfo/Companies");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, requestCount);
        Assert.Equal(0, tokenProvider.RequestCount);
        Assert.Equal(0, tokenProvider.Invalidations);
    }

    [Fact]
    public async Task ResilienceHandler_MapsTimeoutAndOpensCircuit()
    {
        var timeoutHandler = new NadpcoApiResilienceHandler(
            Options.Create(new NadpcoApiProviderOptions
            {
                TimeoutSeconds = 0,
                RetryCount = 0,
                CircuitFailureThreshold = 2
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiResilienceHandler>.Instance)
        {
            InnerHandler = new StubHttpMessageHandler(_ =>
                Task.FromException<HttpResponseMessage>(new OperationCanceledException()))
        };
        using var timeoutInvoker = new HttpMessageInvoker(timeoutHandler);

        var timeout = await Assert.ThrowsAsync<FinancialProviderException>(() =>
            timeoutInvoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://data3.nadpco.com/slow"), CancellationToken.None));

        Assert.Equal(FinancialProviderErrorCode.Timeout, timeout.Code);

        var circuitHandler = new NadpcoApiResilienceHandler(
            Options.Create(new NadpcoApiProviderOptions
            {
                RetryCount = 0,
                CircuitFailureThreshold = 1,
                CircuitBreakSeconds = 60
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiResilienceHandler>.Instance)
        {
            InnerHandler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))
        };
        using var circuitInvoker = new HttpMessageInvoker(circuitHandler);
        using var failed = await circuitInvoker.SendAsync(
            new HttpRequestMessage(HttpMethod.Get, "https://data3.nadpco.com/unavailable"),
            CancellationToken.None);
        var openCircuit = await Assert.ThrowsAsync<FinancialProviderException>(() =>
            circuitInvoker.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, "https://data3.nadpco.com/unavailable"),
                CancellationToken.None));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Equal(FinancialProviderErrorCode.RemoteUnavailable, openCircuit.Code);
    }

    [Fact]
    public async Task DataProvider_FetchSymbols_StoresRawPayloadWithDeterministicChecksum()
    {
        await using var dbContext = CreateProviderDbContext();
        var store = new ProviderRawPayloadStore(dbContext);
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""[{"companyId":"1","symbol":"ABC"}]""", Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, store);

        var first = await client.FetchSymbolsAsync(CancellationToken.None);
        var second = await client.FetchSymbolsAsync(CancellationToken.None);

        Assert.Equal(ProviderSources.NoavaranCurrentApiName, first.ProviderName);
        Assert.Equal(ProviderDataset.Symbols, first.Dataset);
        Assert.Equal(first.Checksum, second.Checksum);
        Assert.Single(dbContext.ProviderRawPayloads);
    }

    [Fact]
    public async Task DataProvider_FetchFinancialStatements_PostsBoundedCompanyRequestsAndFetchesAllItems()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((
                request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions
            {
                StatementFromYear = 1401,
                StatementPeriodTypeId = 6,
                StatementIsAudited = false
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        await client.FetchFinancialStatementsAsync("3", CancellationToken.None);

        Assert.Equal(3, requests.Count);
        Assert.All(requests, r => Assert.Contains("\"companyIds\":[3]", r.Body));
        Assert.All(requests, r => Assert.Contains("\"items\":[]", r.Body));
        Assert.All(requests, r => Assert.Contains("fromYear=1401", r.Uri));
        Assert.All(requests, r => Assert.Contains("perTId=6", r.Uri));
        Assert.All(requests, r => Assert.Contains("isAudited=false", r.Uri));
    }

    [Theory]
    [InlineData(ManualNoavaranFinancialStatementType.BalanceSheet, "api/v2/FS/BalanceSheet/Values")]
    [InlineData(ManualNoavaranFinancialStatementType.IncomeStatement, "api/v2/FS/IncomeStatement/Values")]
    [InlineData(ManualNoavaranFinancialStatementType.CashFlow, "api/v2/FS/CashFlow/Values")]
    [InlineData(ManualNoavaranFinancialStatementType.FinancialRatios, "api/v2/CompanyFundamentalIndex/Values")]
    public async Task DataProvider_ManualFinancialStatement_UsesSelectedEndpointAndExactFiscalScope(
        ManualNoavaranFinancialStatementType type,
        string expectedPath)
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions
            {
                StatementIsAudited = false,
                FundamentalIndexIsAudited = true
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        var payload = await client.FetchManualFinancialStatementAsync("3", 1404, 6, type, CancellationToken.None);

        var request = Assert.Single(requests);
        Assert.Contains(expectedPath, request.Uri, StringComparison.Ordinal);
        Assert.Contains("fromYear=1404", request.Uri);
        Assert.Contains("toYear=1404", request.Uri);
        Assert.Contains("perTId=6", request.Uri);
        Assert.Contains("\"companyIds\":[3]", request.Body);
        if (type == ManualNoavaranFinancialStatementType.FinancialRatios)
        {
            Assert.Equal(ProviderDataset.FundamentalIndexes, payload.Dataset);
            Assert.Contains("\"companyIndexIds\":[", request.Body);
            Assert.Contains("isAudited=true", request.Uri);
        }
        else
        {
            Assert.Equal(ProviderDataset.FinancialStatements, payload.Dataset);
            Assert.Contains("\"items\":[]", request.Body);
            Assert.Contains("isAudited=false", request.Uri);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(9)]
    [InlineData(12)]
    public async Task DataProvider_ManualFinancialStatement_MapsSupportedMonthsToPeriodTypeId(int months)
    {
        await using var dbContext = CreateProviderDbContext();
        string? endpoint = null;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            endpoint = request.RequestUri!.OriginalString;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions()),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance);

        await client.FetchManualFinancialStatementAsync(
            "3", 1404, months, ManualNoavaranFinancialStatementType.IncomeStatement, CancellationToken.None);

        Assert.Contains($"perTId={months}", endpoint);
    }

    [Fact]
    public async Task DataProvider_PeriodScopedStatements_UsesExactYearAndAllFourPeriodsWhenUnspecified()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions()),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance);

        await client.FetchFinancialStatementsAsync("3", CancellationToken.None, 1405, null);

        Assert.Equal(12, requests.Count);
        Assert.All(requests, uri =>
        {
            Assert.Contains("fromYear=1405", uri);
            Assert.Contains("toYear=1405", uri);
            Assert.Matches("perTId=(3|6|9|12)", uri);
        });
        Assert.Equal(3, requests.Count(uri => uri.Contains("perTId=3", StringComparison.Ordinal)));
        Assert.Equal(3, requests.Count(uri => uri.Contains("perTId=6", StringComparison.Ordinal)));
        Assert.Equal(3, requests.Count(uri => uri.Contains("perTId=9", StringComparison.Ordinal)));
        Assert.Equal(3, requests.Count(uri => uri.Contains("perTId=12", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ManualBackfillService_RepeatedIdenticalPayloadIsReportedAsAlreadyPersisted()
    {
        await using var dbContext = CreateProviderDbContext();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions()),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance);
        var processor = new CapturingFinancialDataSyncProcessor();
        using var ingestionDb = new FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence.FinancialIngestionDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var service = new FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.ManualNoavaranFinancialStatementBackfillService(
            provider, processor, ingestionDb, TimeProvider.System);
        var request = new ManualNoavaranFinancialStatementBackfillRequest(
            "3", 1404, 12, ManualNoavaranFinancialStatementType.IncomeStatement);

        var first = await service.ExecuteAsync(request, CancellationToken.None);
        var second = await service.ExecuteAsync(request, CancellationToken.None);

        Assert.Equal("Persisted", first.Outcome);
        Assert.Equal("AlreadyExists", second.Outcome);
        Assert.Equal(first.RunId, second.RunId);
        Assert.Equal(2, processor.Requests.Count);
        // Since 449cfe65 (specs/144-quarterly-financial-reports-table/design.md) every manual backfill gets a fresh
        // sync-run key so a repeated request re-runs normalization (the repair path); the key keeps the request scope.
        Assert.NotEqual(processor.Requests[0].IdempotencyKey, processor.Requests[1].IdempotencyKey);
        Assert.All(processor.Requests, captured =>
            Assert.StartsWith("manual-noavaran-statement-3-IncomeStatement-1404-12-", captured.IdempotencyKey, StringComparison.Ordinal));
        Assert.Equal("1404", processor.Requests[0].SourceDateRangeStartJalali);
        Assert.Equal("1404", processor.Requests[0].SourceDateRangeEndJalali);
    }

    [Fact]
    public async Task DataProvider_FetchFinancialRatios_PostsBoundedFundamentalIndexAllowlists()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((
                request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions
            {
                FundamentalIndexFromYear = 1401,
                FundamentalIndexPeriodTypeId = 6,
                FundamentalIndexIsAudited = true
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance);

        var payload = await client.FetchFinancialRatiosAsync("3", CancellationToken.None);

        var request = Assert.Single(requests);
        Assert.Equal(ProviderDataset.FundamentalIndexes, payload.Dataset);
        Assert.Contains("\"companyIds\":[3]", request.Body);
        Assert.Contains("\"companyIndexIds\":[", request.Body);
        Assert.Contains("65", request.Body);
        Assert.DoesNotContain("\"companyIndexIds\":[]", request.Body);
        Assert.Contains("fromYear=1401", request.Uri);
        Assert.Contains("perTId=6", request.Uri);
        Assert.Contains("isAudited=true", request.Uri);
    }

    [Fact]
    public async Task DataProvider_FetchMonthlyReports_PostsBoundedCompanyDateAndOutputTypeRequests()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((
                request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions
            {
                // Permitted range (Shamsi 1404+); flows through unchanged.
                MonthlyActivityFromDate = "1404/01/01",
                MonthlyActivityToDate = "1404/12/29"
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        var payload = await client.FetchMonthlyReportsAsync("3", CancellationToken.None);

        Assert.Equal(ProviderDataset.MonthlyProductionSales, payload.Dataset);
        // A classified ProductSales company calls ProductSales only.
        Assert.Equal(5, requests.Count);
        Assert.Equal(5, requests.Count(r => r.Uri.Contains("ProductSales")));
        Assert.Equal(0, requests.Count(r => r.Uri.Contains("ServiceSales")));
        Assert.All(
            requests.Where(r => r.Uri.Contains("ProductSales")),
            r => Assert.Contains("\"companyIds\":[3]", r.Body));
        // Live-verified contract (spec 057): Shamsi bounds are year+month query-string tokens;
        // the JSON body must not carry dates (v3 ServiceSales returns HTTP 500 otherwise).
        Assert.All(requests, r => Assert.Contains("fromDate=140401", r.Uri));
        Assert.All(requests, r => Assert.Contains("toDate=140412", r.Uri));
        Assert.All(requests, r => Assert.DoesNotContain("\"fromDate\"", r.Body));
        for (var outputTypeId = 0; outputTypeId <= 4; outputTypeId++)
        {
            var id = outputTypeId;
            Assert.Contains(requests,
                r => r.Uri.Contains("ProductSales") && r.Uri.Contains($"outputTypeId={id}"));
        }

        Assert.DoesNotContain(requests, r => r.Uri.Contains("ServiceSales"));
    }

    [Fact]
    public async Task DataProvider_FetchMonthlyReports_ReportingType1000008UsesProductSalesOnly()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), 1_000_008);

        await client.FetchMonthlyReportsAsync("3", CancellationToken.None);

        Assert.Equal(5, requests.Count);
        Assert.All(requests, uri => Assert.Contains("ProductSales", uri, StringComparison.Ordinal));
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_FetchMonthlyReports_UnsupportedReportingTypeFailsBeforeVendorCall()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), 1_000_001);

        var exception = await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchMonthlyReportsAsync("3", CancellationToken.None));

        Assert.Equal(FinancialProviderErrorCode.InvalidResponse, exception.Code);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData(1_000_010)]
    public async Task DataProvider_FetchMonthlyReports_UnknownReportingTypeFailsBeforeVendorCall(int reportingType)
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), reportingType);

        await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchMonthlyReportsAsync("3", CancellationToken.None));

        Assert.Empty(requests);
    }

    [Fact]
    public async Task DataProvider_FetchMonthlyReports_MissingReportingTypeFailsBeforeVendorCall()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), null);

        await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchMonthlyReportsAsync("3", CancellationToken.None));

        Assert.Empty(requests);
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_PostsAllFiveCompanyMonthOutputTypeRequests()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((
                request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        var payload = await client.FetchProductSalesAllOutputTypesAsync(
            "19",
            1405,
            5,
            CancellationToken.None);

        Assert.Equal(5, requests.Count);
        for (var outputType = 0; outputType <= 4; outputType++)
        {
            var request = Assert.Single(requests, item =>
                item.Uri.EndsWith($"outputTypeId={outputType}", StringComparison.Ordinal));
            Assert.Contains("\"companyIds\":[19]", request.Body);
            Assert.DoesNotContain("\"fromDate\"", request.Body);
        }
        Assert.Equal(ProviderDataset.MonthlyProductionSales, payload.Dataset);
        var envelope = JsonSerializer.Deserialize<NadpcoMonthlyActivityEnvelope>(
            payload.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(envelope);
        Assert.Equal("[]", envelope.ProductSalesType0);
        Assert.Equal("[]", envelope.ProductSalesType1);
        Assert.Equal("[]", envelope.ProductSalesType2);
        Assert.Equal("[]", envelope.ProductSalesType3);
        Assert.Equal("[]", envelope.ProductSalesType4);
        Assert.Equal("[]", envelope.ServiceSales);
        Assert.DoesNotContain(requests, item => item.Uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_UsableType0SuppressesServiceSales()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.EndsWith("outputTypeId=0", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { com_ID = 19, year = 1405, month = 5, salesValue = 0 } });
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), 1_000_000);

        await client.FetchProductSalesAllOutputTypesAsync("19", 1405, 5, CancellationToken.None);

        Assert.Equal(5, requests.Count);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_ExplicitType0UsesOneServiceFallback()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.Contains("ServiceSales", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { companyId = 19, year = 1405, month = 5, revenueDuringThePeriod = 30 } });
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), 1_000_005);

        await client.FetchProductSalesAllOutputTypesAsync("19", 1405, 5, CancellationToken.None, 0);

        Assert.Single(requests);
        Assert.DoesNotContain(requests, uri => uri.Contains("ProductSales", StringComparison.Ordinal));
        Assert.Single(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_DirectServiceSales_ServiceFailureRemainsProviderFailure()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.Contains("ServiceSales", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext), 1_000_005);

        var exception = await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchProductSalesAllOutputTypesAsync("19", 1405, 5, CancellationToken.None, 0));

        Assert.Equal(FinancialProviderErrorCode.RemoteUnavailable, exception.Code);
        Assert.Single(requests);
        Assert.DoesNotContain(requests, uri => uri.Contains("ProductSales", StringComparison.Ordinal));
        Assert.Single(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_EmptyType0CallsServiceSalesOnceEvenWhenOtherTypesHaveRows()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.EndsWith("outputTypeId=1", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { com_ID = 19, year = 1405, month = 5, salesValue = 20 } });
            }

            if (uri.Contains("ServiceSales", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { companyId = 19, year = 1405, month = 5, revenueDuringThePeriod = 30 } });
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        var payload = await client.FetchProductSalesAllOutputTypesAsync("19", 1405, 5, CancellationToken.None);

        Assert.Equal(5, requests.Count);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
        var envelope = JsonSerializer.Deserialize<NadpcoMonthlyActivityEnvelope>(
            payload.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(envelope);
        Assert.Equal("[]", envelope!.ServiceSales);
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_Type0FailureDoesNotCallServiceSalesFallback()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.EndsWith("outputTypeId=0", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchProductSalesAllOutputTypesAsync("19", 1405, 5, CancellationToken.None));

        Assert.Single(requests);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_Below1404BoundaryFailsBeforeAnyServiceSalesRequest()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            requests.Add(request.RequestUri!.OriginalString);
            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.FetchProductSalesAllOutputTypesAsync("19", 1403, 12, CancellationToken.None));

        Assert.Empty(requests);
    }

    [Fact]
    public async Task DataProvider_DirectProductSales_IsolatesOutputTypeFailure()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.EndsWith("outputTypeId=2", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        var payload = await client.FetchProductSalesAllOutputTypesAsync(
            "19",
            1405,
            5,
            CancellationToken.None);

        Assert.Equal(5, requests.Count);
        var envelope = JsonSerializer.Deserialize<NadpcoMonthlyActivityEnvelope>(
            payload.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(envelope);
        Assert.Equal("[]", envelope.ProductSalesType0);
        Assert.Equal("[]", envelope.ProductSalesType1);
        Assert.Null(envelope.ProductSalesType2);
        Assert.Equal("[]", envelope.ProductSalesType3);
        Assert.Equal("[]", envelope.ProductSalesType4);
        Assert.Equal("[]", envelope.ServiceSales);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_FetchMonthlyReports_OmitsNullMonthlyActivityFields()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<(string Uri, string Body)>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(async request =>
        {
            requests.Add((
                request.RequestUri!.OriginalString,
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync()));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("[]", Encoding.UTF8, "application/json")
            };
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = new NadpcoApiDataProviderClient(
            httpClient,
            new ProviderRawPayloadStore(dbContext),
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions
            {
                // Earlier than the permitted Shamsi 1404 boundary — must be clamped up to 1404/01/01.
                MonthlyActivityFromDate = "1401/01/01",
                MonthlyActivityToDate = null
            }),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            CreateProductBoundary());

        await client.FetchMonthlyReportsAsync("3", CancellationToken.None);

        // ProductSales is selected from persisted ReportingType; no response probing occurs.
        Assert.Equal(5, requests.Count);
        Assert.All(
            requests.Where(r => r.Uri.Contains("ProductSales")),
            r => Assert.Contains("\"companyIds\":[3]", r.Body));
        // 1403-and-earlier is not permitted; the from-date is clamped to the 1404 access boundary
        // and travels as a year+month query token (live-verified contract, spec 057).
        Assert.All(requests, r => Assert.Contains("fromDate=140401", r.Uri));
        Assert.All(requests, r => Assert.DoesNotContain("fromDate=140101", r.Uri));
        Assert.All(requests, r => Assert.DoesNotContain("toDate", r.Uri));
        Assert.All(requests, r => Assert.DoesNotContain("\"fromDate\"", r.Body));
        Assert.All(requests, r => Assert.DoesNotContain("\"outputType\"", r.Body));
        // ProductSales requests carry outputTypeId 0–4; ServiceSales request must not.
        Assert.DoesNotContain(requests, r => r.Uri.Contains("ServiceSales"));
    }

    [Fact]
    public async Task DataProvider_UsableProductType0_SuppressesServiceSalesFallback()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.Contains("ProductSales") && uri.EndsWith("outputTypeId=0", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { com_ID = 3, year = 1405, month = 2, salesValue = 10 } });
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        await client.FetchMonthlyReportsAsync("3", CancellationToken.None);

        Assert.Equal(5, requests.Count);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DataProvider_EmptyProductType0_CallsServiceSalesOnceEvenWhenOtherTypesHaveRows()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.Contains("ProductSales") && uri.EndsWith("outputTypeId=1", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { com_ID = 3, year = 1405, month = 2, salesValue = 20 } });
            }

            if (uri.Contains("ServiceSales", StringComparison.Ordinal))
            {
                return JsonResponse(new[] { new { companyId = 3, year = 1405, month = 2, revenueDuringThePeriod = 30 } });
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        var payload = await client.FetchMonthlyReportsAsync("3", CancellationToken.None);

        Assert.Equal(5, requests.Count);
        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
        var envelope = JsonSerializer.Deserialize<NadpcoMonthlyActivityEnvelope>(
            payload.Payload,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(envelope);
        Assert.Equal("[]", envelope!.ServiceSales);
    }

    [Fact]
    public async Task DataProvider_ProductType0Failure_DoesNotCallServiceSalesFallback()
    {
        await using var dbContext = CreateProviderDbContext();
        var requests = new List<string>();
        using var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
        {
            var uri = request.RequestUri!.OriginalString;
            requests.Add(uri);
            if (uri.Contains("ProductSales") && uri.EndsWith("outputTypeId=0", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            }

            return JsonResponse(Array.Empty<object>());
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var client = CreateDataProvider(httpClient, new ProviderRawPayloadStore(dbContext));

        await Assert.ThrowsAsync<FinancialProviderException>(() =>
            client.FetchMonthlyReportsAsync("3", CancellationToken.None));

        Assert.DoesNotContain(requests, uri => uri.Contains("ServiceSales", StringComparison.Ordinal));
    }

    [Fact]
    public void Router_ResolvesNadpcoApiAlongsideCodalDbByProviderName()
    {
        var codal = new StubSymbolProvider();
        var nadpco = new StubSymbolProvider();
        var codalRatios = new StubRatioProvider();
        var nadpcoRatios = new StubRatioProvider();
        var nadpcoMonthly = new StubMonthlyProvider();
        var router = new FinancialDataProviderRouter(
            new Dictionary<string, ISymbolDataProvider>
            {
                ["CodalDb"] = codal,
                ["NadpcoApi"] = nadpco
            },
            new Dictionary<string, IFinancialStatementProvider>(),
            new Dictionary<string, IMonthlyProductionSalesProvider>
            {
                ["NadpcoApi"] = nadpcoMonthly
            },
            new Dictionary<string, IFinancialRatioProvider>
            {
                ["CodalDb"] = codalRatios,
                ["NadpcoApi"] = nadpcoRatios
            });

        Assert.Same(codal, router.ResolveSymbolProvider("codaldb"));
        Assert.Same(nadpco, router.ResolveSymbolProvider("NADPCOAPI"));
        Assert.Same(codalRatios, router.ResolveRatioProvider("codaldb"));
        Assert.Same(nadpcoRatios, router.ResolveRatioProvider("NADPCOAPI"));
        Assert.Same(nadpcoMonthly, router.ResolveMonthlyProvider("NADPCOAPI"));
    }

    [Fact]
    public async Task TokenProvider_StaticToken_IsUsedWithoutTokenRequestAndSharedThroughCache()
    {
        var tokenRequestCount = 0;
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = "requested-token" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var options = new NadpcoApiProviderOptions { UserName = "u", Password = "p", StaticToken = " static-token " };

        var token = await CreateTokenProvider(httpClient, options, cache: new NadpcoApiTokenCache(distributedCache))
            .GetTokenAsync(CancellationToken.None);
        var afterRestart = await CreateTokenProvider(httpClient, new NadpcoApiProviderOptions { UserName = "u", Password = "p" }, cache: new NadpcoApiTokenCache(distributedCache))
            .GetTokenAsync(CancellationToken.None);

        Assert.Equal("static-token", token);
        Assert.Equal("static-token", afterRestart);
        Assert.Equal(0, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_RejectedStaticToken_FallsBackToOneTokenRequest()
    {
        var tokenRequestCount = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = "requested-token" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = CreateTokenProvider(httpClient, new NadpcoApiProviderOptions { UserName = "u", Password = "p", StaticToken = "static-token" });

        var first = await provider.GetTokenAsync(CancellationToken.None);
        var replacement = await provider.GetTokenAfterRejectionAsync(first, CancellationToken.None);
        var next = await provider.GetTokenAsync(CancellationToken.None);

        Assert.Equal("static-token", first);
        Assert.Equal("requested-token", replacement);
        Assert.Equal("requested-token", next);
        Assert.Equal(1, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_Rejection_ReusesTokenAnotherProcessAlreadyStored()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-06-03T10:00:00Z"));
        var tokenRequestCount = 0;
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = $"token-{tokenRequestCount}" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var api = CreateTokenProvider(httpClient, timeProvider: time, cache: new NadpcoApiTokenCache(distributedCache));
        var worker = CreateTokenProvider(httpClient, timeProvider: time, cache: new NadpcoApiTokenCache(distributedCache));

        var original = await api.GetTokenAsync(CancellationToken.None);
        Assert.Equal(original, await worker.GetTokenAsync(CancellationToken.None));
        time.Advance(TimeSpan.FromHours(1));
        var workerReplacement = await worker.GetTokenAfterRejectionAsync(original, CancellationToken.None);
        var apiReplacement = await api.GetTokenAfterRejectionAsync(original, CancellationToken.None);

        Assert.Equal("token-2", workerReplacement);
        Assert.Equal(workerReplacement, apiReplacement);
        Assert.Equal(2, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_TokenRefusedRightAfterRequest_DoesNotRequestAnother()
    {
        var tokenRequestCount = 0;
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { access_token = $"token-{tokenRequestCount}" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var provider = CreateTokenProvider(httpClient);

        var token = await provider.GetTokenAsync(CancellationToken.None);
        var exception = await Assert.ThrowsAsync<FinancialProviderException>(
            () => provider.GetTokenAfterRejectionAsync(token, CancellationToken.None));

        Assert.Equal(FinancialProviderErrorCode.Unauthorized, exception.Code);
        Assert.Equal(1, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_DailyBudget_SurvivesRestartAndStopsTokenRequests()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-06-03T06:00:00Z"));
        var tokenRequestCount = 0;
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { message = "limit" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };
        var options = new NadpcoApiProviderOptions { UserName = "u", Password = "p", MaxTokenRequestsPerDay = 2 };

        for (var restart = 0; restart < 2; restart++)
        {
            var provider = CreateTokenProvider(httpClient, options, time, new NadpcoApiTokenCache(distributedCache));
            await Assert.ThrowsAsync<FinancialProviderException>(() => provider.GetTokenAsync(CancellationToken.None));
        }

        var afterBudget = CreateTokenProvider(httpClient, options, time, new NadpcoApiTokenCache(distributedCache));
        var exception = await Assert.ThrowsAsync<FinancialProviderException>(() => afterBudget.GetTokenAsync(CancellationToken.None));
        Assert.Contains("budget", exception.Message);
        Assert.Equal(2, tokenRequestCount);

        time.Advance(TimeSpan.FromDays(1));
        await Assert.ThrowsAsync<FinancialProviderException>(() => afterBudget.GetTokenAsync(CancellationToken.None));
        Assert.Equal(3, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_AllowanceExceeded_StopsTokenRequestsForTheDay()
    {
        var tokenRequestCount = 0;
        var distributedCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
        {
            tokenRequestCount++;
            return JsonResponse(new { data = (string?)null, message = "Daily Token Allowance Exceeded" });
        }))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        await Assert.ThrowsAsync<FinancialProviderException>(
            () => CreateTokenProvider(httpClient, cache: new NadpcoApiTokenCache(distributedCache)).GetTokenAsync(CancellationToken.None));
        var exception = await Assert.ThrowsAsync<FinancialProviderException>(
            () => CreateTokenProvider(httpClient, cache: new NadpcoApiTokenCache(distributedCache)).GetTokenAsync(CancellationToken.None));

        Assert.Contains("budget", exception.Message);
        Assert.Equal(1, tokenRequestCount);
    }

    [Fact]
    public async Task TokenProvider_ResponseWithoutToken_ReportsVendorMessage()
    {
        using var httpClient = new HttpClient(new StubHttpMessageHandler(_ =>
            JsonResponse(new { message = "سقف دریافت توکن روزانه پر شده است" })))
        {
            BaseAddress = new Uri("https://data3.nadpco.com/")
        };

        var exception = await Assert.ThrowsAsync<FinancialProviderException>(
            () => CreateTokenProvider(httpClient).GetTokenAsync(CancellationToken.None));

        Assert.Equal(FinancialProviderErrorCode.InvalidResponse, exception.Code);
        Assert.Contains("سقف دریافت توکن روزانه پر شده است", exception.Message);
    }

    private static NadpcoApiTokenProvider CreateTokenProvider(
        HttpClient httpClient,
        NadpcoApiProviderOptions? options = null,
        TimeProvider? timeProvider = null,
        NadpcoApiTokenCache? cache = null) =>
        new(
            httpClient,
            cache ?? new NadpcoApiTokenCache(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()))),
            Options.Create(options ?? new NadpcoApiProviderOptions
            {
                UserName = "test-user",
                Password = "test-pass"
            }),
            timeProvider ?? TimeProvider.System,
            NullLogger<NadpcoApiTokenProvider>.Instance);

    private static NadpcoApiDataProviderClient CreateDataProvider(
        HttpClient httpClient,
        IProviderRawPayloadStore store,
        int? reportingType = 1_000_000)
    {
        var boundary = new NoavaranCurrentApiBoundaryOverride();
        boundary.SetReportingType(reportingType);
        return new(
            httpClient,
            store,
            CreateTokenCache(),
            Options.Create(new NadpcoApiProviderOptions()),
            TimeProvider.System,
            NullLogger<NadpcoApiDataProviderClient>.Instance,
            boundary);
    }

    private static NoavaranCurrentApiBoundaryOverride CreateProductBoundary()
    {
        var boundary = new NoavaranCurrentApiBoundaryOverride();
        boundary.SetReportingType(1_000_000);
        return boundary;
    }

    private static NadpcoApiTokenCache CreateTokenCache() =>
        new(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));

    private static FinancialProviderDbContext CreateProviderDbContext()
    {
        var options = new DbContextOptionsBuilder<FinancialProviderDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new FinancialProviderDbContext(options);
    }

    private static HttpResponseMessage JsonResponse<T>(T payload) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responseFactory)
        : HttpMessageHandler
    {
        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
            : this(request => Task.FromResult(responseFactory(request)))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            responseFactory(request);
    }

    private sealed class SequenceTokenProvider(params string[] tokens) : INadpcoApiTokenProvider
    {
        private readonly Queue<string> _tokens = new(tokens);

        public int RequestCount { get; private set; }

        public int Invalidations { get; private set; }

        public Task<string> GetTokenAsync(CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(_tokens.Count > 1 ? _tokens.Dequeue() : _tokens.Peek());
        }

        public Task<string> GetTokenAfterRejectionAsync(string rejectedToken, CancellationToken cancellationToken)
        {
            Invalidations++;
            return GetTokenAsync(cancellationToken);
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan value) => _utcNow = _utcNow.Add(value);
    }

    private sealed class StubSymbolProvider : ISymbolDataProvider
    {
        public Task<ProviderRawPayload> FetchSymbolsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubRatioProvider : IFinancialRatioProvider
    {
        public Task<ProviderRawPayload> FetchFinancialRatiosAsync(
            string externalCompanyId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StubMonthlyProvider : IMonthlyProductionSalesProvider
    {
        public Task<ProviderRawPayload> FetchMonthlyReportsAsync(
            string externalCompanyId,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class CapturingFinancialDataSyncProcessor : IFinancialDataSyncProcessor
    {
        private Guid? _runId;
        public List<DataSyncRequest> Requests { get; } = [];

        public Task<DataSyncProcessingResult> ProcessPayloadAsync(
            DataSyncRequest request,
            ProviderRawPayload payload,
            CancellationToken cancellationToken)
        {
            Requests.Add(request);
            _runId ??= request.RequestId;
            var run = new DataSyncRun(
                _runId.Value,
                request.IdempotencyKey,
                request.Dataset,
                request.ExternalReference,
                DataSyncRunStatus.Completed,
                request.RequestedAt,
                request.RequestedAt,
                request.RequestedAt,
                ProcessedRecords: 1,
                ErrorCount: 0,
                ErrorMessage: null,
                SourcePayloadChecksum: payload.Checksum,
                ProviderName: request.ProviderName);
            return Task.FromResult(new DataSyncProcessingResult(run, AlreadyProcessed: Requests.Count > 1));
        }

        public Task<DataSyncProcessingResult> ProcessAsync(DataSyncRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DataSyncProcessingResult> ProcessProviderAsync(
            DataSyncRequest request,
            Func<Task<ProviderRawPayload>> payloadFactory,
            CancellationToken cancellationToken,
            bool rethrowProviderExceptions = false) =>
            throw new NotSupportedException();
    }
}
