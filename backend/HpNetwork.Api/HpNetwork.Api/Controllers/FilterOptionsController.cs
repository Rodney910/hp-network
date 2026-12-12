using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/filter-options")]
public sealed class FilterOptionsController : ControllerBase
{
    private readonly FilterOptionsService _service;

    public FilterOptionsController(FilterOptionsService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<FilterOptionsDto>> Get(
        CancellationToken ct = default)
    {
        return Ok(await _service.GetAsync(ct));
    }
}
