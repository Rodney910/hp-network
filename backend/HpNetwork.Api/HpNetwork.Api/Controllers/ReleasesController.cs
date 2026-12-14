using HpNetwork.Api.Dtos;
using HpNetwork.Api.Enums;
using HpNetwork.Api.Models;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/releases")]
[Route("api/release")]
public class ReleaseController : ControllerBase
{
    private readonly ReleaseService _service;

    public ReleaseController(ReleaseService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<ReleaseSearchResponse>> Get(
        [FromQuery] bool newOnly = false,
        [FromQuery] string? genre = null,
        [FromQuery] int? year = null,
        [FromQuery] int[]? groupIds = null,
        [FromQuery] int[]? releaseNameIds = null,
        [FromQuery] string? artist = null,
        [FromQuery] string? q = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100,
        [FromQuery] int sort = 1,
        CancellationToken ct = default)
    {
        if (ArchivePagination.Validate(page, pageSize) is { } error)
            return BadRequest(error);

        var filters = new ReleaseSearchFilters
        {
            NewOnly = newOnly,
            Genre = genre,
            Year = year,
            GroupIds = groupIds ?? [],
            ReleaseNameIds = releaseNameIds ?? [],
            Artist = artist,
            Query = q,
            Page = page,
            PageSize = pageSize,
            Sort = sort == 2 ? ReleaseSort.Asc : ReleaseSort.Desc
        };

        var result = await _service.GetReleaseAsync(filters, ct);

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ReleaseDetailDto>> GetById(
    string id,
    CancellationToken ct)
    {
        var result = await _service.GetReleaseDetailAsync(id, ct);

        if (result == null)
            return NotFound();

        return Ok(result);
    }
}
