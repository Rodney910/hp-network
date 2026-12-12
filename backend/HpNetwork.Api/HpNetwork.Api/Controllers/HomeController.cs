using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/home")]
public class HomeController : ControllerBase
{
    private readonly HomeService _homeService;

    public HomeController(HomeService homeService)
    {
        _homeService = homeService;
    }

    [HttpGet]
    public async Task<ActionResult<HomeDto>> Get(CancellationToken ct)
    {
        var home = await _homeService.GetHomeAsync(ct);
        return Ok(home);
    }
}