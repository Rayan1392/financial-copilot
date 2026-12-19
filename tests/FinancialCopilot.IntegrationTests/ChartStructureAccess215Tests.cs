using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using System.Text.Json;
using FinancialCopilot.API.Controllers;
using FinancialCopilot.API.Security;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

public sealed class ChartStructureAccess215Tests
{
    private sealed class AdminPolicy(bool admin) : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName)
        {
            Assert.Equal(AuthorizationPolicies.DataAdmin, policyName);
            return Task.FromResult(admin ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource,
            IEnumerable<IAuthorizationRequirement> requirements) => throw new NotSupportedException();
    }

    public static IEnumerable<object[]> Matrix()
    {
        foreach (var chart in Enum.GetValues<ChartAudience>())
        foreach (var structure in Enum.GetValues<ChartAudience>())
        foreach (var admin in new[] { false, true })
            yield return [chart, structure, admin];
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Audience_intersection_precedes_input_validation_and_billing(
        ChartAudience chart, ChartAudience structure, bool admin)
    {
        var controller = new ChartsController(new ChartSettings(chart), new AdminPolicy(admin),
            NullLogger<ChartsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        bool Allowed(ChartAudience mode) => mode == ChartAudience.All || (admin && mode == ChartAudience.Admins);
        var access = new StructureAccess(structure);
        var scan = new DivergenceRequest("فولاد", "1234567890abcdef", "Daily", "Adjusted");
        Assert.IsType<NotFoundResult>(await controller.Patterns(scan,access,null!,null!,default));
        Assert.IsType<NotFoundResult>(await controller.Divergences(scan, access, null!, null!, default));
        Assert.IsType<NotFoundResult>(await controller.Triangles(scan,access,null!,null!,default));
        Assert.IsType<NotFoundResult>(await controller.Flags(scan,access,null!,null!,default));
        Assert.IsType<NotFoundResult>(await controller.Rectangles(scan,access,null!,null!,default));
        Assert.IsType<NotFoundResult>(await controller.Shoulders(scan,access,null!,null!,default));
        Assert.IsType<NotFoundResult>(await controller.Wedges(scan,access,null!,null!,default));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            ["TechnicalChart:Patterns:RisingWedge"]="true",
            ["TechnicalChart:Patterns:HeadShoulders"]="true",
            ["TechnicalChart:Patterns:Rectangle"]="true",
            ["TechnicalChart:Patterns:Flag"]="true",
            ["TechnicalChart:Patterns:AscendingTriangle"]="true",
            ["TechnicalChart:Patterns:DoubleTop"]="true",
            ["TechnicalChart:Divergences:Enabled"]="true", ["TechnicalChart:Divergences:RSI"]="true"
        }).Build();
        var gated = new ChartsController(new ChartSettings(chart),new AdminPolicy(admin),
            NullLogger<ChartsController>.Instance,config) { ControllerContext=controller.ControllerContext };
        var triangle = Assert.IsType<OkObjectResult>(await gated.TriangleStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(triangle.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Triangles(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Triangles(scan with { Basis="Raw" },access,null!,null!,default));
        var flag = Assert.IsType<OkObjectResult>(await gated.FlagStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(flag.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Flags(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Flags(scan with { Basis="Raw" },access,null!,null!,default));
        var rectangle = Assert.IsType<OkObjectResult>(await gated.RectangleStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(rectangle.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Rectangles(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Rectangles(scan with { Basis="Raw" },access,null!,null!,default));
        var shoulder = Assert.IsType<OkObjectResult>(await gated.ShoulderStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(shoulder.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Shoulders(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Shoulders(scan with { Basis="Raw" },access,null!,null!,default));
        var wedge = Assert.IsType<OkObjectResult>(await gated.WedgeStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(wedge.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Wedges(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Wedges(scan with { Basis="Raw" },access,null!,null!,default));
        var pattern = Assert.IsType<OkObjectResult>(await gated.PatternStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(pattern.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Patterns(scan,access,null!,null!,default));
        else Assert.IsType<BadRequestResult>(await gated.Patterns(scan with { Basis="Raw" },access,null!,null!,default));
        var capability = Assert.IsType<OkObjectResult>(await gated.DivergenceStatus(access));
        Assert.Equal(Allowed(chart) && Allowed(structure),
            JsonSerializer.SerializeToElement(capability.Value).GetProperty("enabled").GetBoolean());
        if (!Allowed(chart) || !Allowed(structure))
            Assert.IsType<NotFoundResult>(await gated.Divergences(scan,access,null!,null!,default));
        else
            Assert.IsType<BadRequestResult>(await gated.Divergences(scan with { Basis="Raw" },access,null!,null!,default));
        var result = Assert.IsType<OkObjectResult>(await controller.StructureStatus(access));
        var enabled = Allowed(chart) && Allowed(structure);
        Assert.Equal(enabled, JsonSerializer.SerializeToElement(result.Value).GetProperty("enabled").GetBoolean());
        var basic = Assert.IsType<OkObjectResult>((await controller.GetStatus(default)).Result);
        Assert.Equal(Allowed(chart), Assert.IsType<ChartStatusResponse>(basic.Value).Enabled);

        // A denied, otherwise valid request must never reach the actor or paid query.
        var request = new ChartStructureRequest("فولاد", enabled ? "invalid" : "0123456789abcdef");
        var response = await controller.OpenStructure(request, access, null!, null!, default);
        if (enabled) Assert.IsType<BadRequestResult>(response);
        else Assert.IsType<NotFoundResult>(response);
    }

    [Fact]
    public void Operation_keys_separate_days_users_tenants_symbols_and_released_attempts()
    {
        var actor = new CurrentActor(ActorType.User, Guid.NewGuid(), Guid.NewGuid(),
            AuthenticationMode.WebAppUser, Guid.NewGuid());
        var day = new DateOnly(2026, 12, 18);
        var key = ChartStructureBilling.OperationId(actor, 10, day, 0);
        Assert.Equal(key, ChartStructureBilling.OperationId(actor with { ActorId = Guid.NewGuid() }, 10, day, 0));
        Assert.NotEqual(key, ChartStructureBilling.OperationId(actor, 10, day.AddDays(1), 0));
        Assert.NotEqual(key, ChartStructureBilling.OperationId(actor, 10, day, 1));
        Assert.NotEqual(key, ChartStructureBilling.OperationId(actor, 11, day, 0));
        Assert.NotEqual(key, ChartStructureBilling.OperationId(actor with { UserId = Guid.NewGuid() }, 10, day, 0));
        Assert.NotEqual(key, ChartStructureBilling.OperationId(actor with { TenantId = Guid.NewGuid() }, 10, day, 0));
    }
}
