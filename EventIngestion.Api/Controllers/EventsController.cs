using Microsoft.AspNetCore.Mvc;
using EventIngestion.Api.Models;
using EventIngestion.Api.Services;

namespace EventIngestion.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class EventsController : ControllerBase
{
    private readonly EventBatcher _batcher;
    private readonly ClickHouseService _clickHouseService;
    private readonly ILogger<EventsController> _logger;

    public EventsController(EventBatcher batcher, ClickHouseService clickHouseService, ILogger<EventsController> logger)
    {
        _batcher = batcher;
        _clickHouseService = clickHouseService;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Ingest([FromBody] Event ev)
    {
        try
        {
            if (string.IsNullOrEmpty(ev.EventName) || string.IsNullOrEmpty(ev.UserId) || ev.Timestamp == 0)
            {
                return BadRequest(new { error = "event_name, user_id and timestamp are required" });
            }

            ev.Normalize();
            await _batcher.QueueEvent(ev);

            return Accepted(new { status = "accepted" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ingesting single event");
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("bulk")]
    public async Task<IActionResult> IngestBulk([FromBody] List<Event> events)
    {
        try
        {
            if (events == null || events.Count == 0)
            {
                return BadRequest(new { error = "Payload must be a non-empty array" });
            }

            foreach (var ev in events)
            {
                if (string.IsNullOrEmpty(ev.EventName) || string.IsNullOrEmpty(ev.UserId) || ev.Timestamp == 0)
                {
                    return BadRequest(new { error = "Each event must have event_name, user_id and timestamp" });
                }
                ev.Normalize();
            }

            await _clickHouseService.BulkInsertAsync(events);

            return Created("", new { status = "created", count = events.Count });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error ingesting bulk events");
            return BadRequest(new { error = ex.Message });
        }
    }
}
