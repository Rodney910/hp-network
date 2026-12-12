using HpNetwork.Api.Dtos;
using HpNetwork.Api.Models;
using HpNetwork.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HpNetwork.Api.Controllers;

[ApiController]
[Route("api/schedules")]
public sealed class ScheduleController : ControllerBase
{
    private readonly ScheduleService _service;
    private readonly EventsService _eventsService;

    public ScheduleController(
        ScheduleService service,
        EventsService eventsService)
    {
        _service = service;
        _eventsService = eventsService;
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

        if (!IsValidRange(rangeFrom, rangeTo, out var error))
            return BadRequest(error);

        var selectedTypes = (types ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var result = await _service.SearchAsync(new ScheduleSearchFilters
        {
            From = rangeFrom,
            To = rangeTo,
            Types = selectedTypes,
            GroupIds = groupIds ?? [],
            MemberIds = memberIds ?? [],
            FanClubOnly = fanClubOnly,
            Query = q
        }, ct);

        return Ok(result);
    }

    [HttpGet("{year:int}/{id}")]
    public async Task<ActionResult<ScheduleDetailDto>> GetById(
        int year,
        string id,
        CancellationToken ct = default)
    {
        var item = await _service.GetByIdAsync(year, id, ct);
        if (item is null)
            return NotFound();

        EventDetailDto? expandedContent = null;
        if (item.DestinationKind == "event" &&
            !string.IsNullOrWhiteSpace(item.DestinationId))
        {
            expandedContent = await _eventsService.GetEventDetailAsync(
                item.DestinationId,
                ct);
        }

        return Ok(new ScheduleDetailDto
        {
            Item = item,
            ExpandedContent = expandedContent
        });
    }

    internal static bool IsValidRange(DateOnly from, DateOnly to, out string? error)
    {
        if (to < from)
        {
            error = "The end date cannot be before the start date.";
            return false;
        }

        if (to.DayNumber - from.DayNumber > 366)
        {
            error = "The requested date range cannot exceed 366 days.";
            return false;
        }

        error = null;
        return true;
    }
}
