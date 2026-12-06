using FinancialCopilot.API.Contracts;
using FinancialCopilot.Application.AI.ProductGuide;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 186: the public Sapio guide («راهنمای ساپیو»). Anonymous, like the options guide page it sits beside; it
/// carries no user data, so a shared cache may keep it for five minutes.
/// </summary>
[ApiController]
[Route("api/ai/v1/guide")]
[AllowAnonymous]
public sealed class ProductGuideController(IProductGuideDocument guide) : ControllerBase
{
    [HttpGet]
    [ResponseCache(Duration = 300, Location = ResponseCacheLocation.Any)]
    public ActionResult<ProductGuideHttpResponse> Get() => Ok(ProductGuideHttpResponse.From(guide.Read()));
}
