using HpNetwork.Api.Dtos;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/events")]
public class EventsController : ControllerBase
{
    private readonly EventsService _service;

    public EventsController(EventsService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<ScheduleSearchResponse>> Get(
        [FromQuery] DateOnly? from = null,
        [FromQuery] DateOnly? to = null,
        [FromQuery] string? types = null,
        [FromQuery] int[]? groupIds = null,
        [FromQuery] int[]? memberIds = null,
        [FromQuery] bool fanClubOnly = false,
        [FromQuery] string? q = null,
        CancellationToken ct = default)
    {
        var currentMonth = ScheduleService.GetCurrentMonthInJapan();
        var rangeFrom = from ?? currentMonth.From;
        var rangeTo = to ?? currentMonth.To;

        if (!ScheduleController.IsValidRange(rangeFrom, rangeTo, out var error))
            return BadRequest(error);

        var selectedTypes = (types ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = await _service.GetEventsAsync(
            rangeFrom,
            rangeTo,
            selectedTypes,
            groupIds ?? [],
            memberIds ?? [],
            fanClubOnly,
            q,
            ct);

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<EventDetailDto>> GetById(
        string id,
        CancellationToken ct = default)
    {
        var result = await _service.GetEventDetailAsync(id, ct);
        if (result == null)
            return NotFound();

        return Ok(result);
    }
}
