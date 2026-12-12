using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/news")]
public class NewsController : ControllerBase
{
    private readonly NewsService _service;

    public NewsController(NewsService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<PagedResult<NewsItemDto>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] int? year = null,
        [FromQuery] string? type = "ALL",
        [FromQuery] int? groupId = null,
        [FromQuery] string? q = null,
        CancellationToken ct = default)
    {
        if (page < 1)
            return BadRequest("Page must be >= 1");

        if (pageSize is < 1 or > 100)
            return BadRequest("PageSize must be between 1 and 100");

        var result = await _service.GetNewsAsync(
            page,
            pageSize,
            year,
            type,
            groupId,
            q,
            ct);

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<NewsDetailDto>> GetById(
    string id,
    CancellationToken ct)
    {
        var result = await _service.GetNewsDetailAsync(id, ct);

        if (result == null)
            return NotFound();

        return Ok(result);
    }
}
