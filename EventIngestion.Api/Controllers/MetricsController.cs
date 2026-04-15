using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using EventIngestion.Api.Services;

namespace EventIngestion.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class MetricsController : ControllerBase
{
    private readonly ClickHouseService _clickHouseService;
    private readonly IMemoryCache _cache;
    private readonly ILogger<MetricsController> _logger;
    private const int CacheTtlSeconds = 10;

    public MetricsController(ClickHouseService clickHouseService, IMemoryCache cache, ILogger<MetricsController> logger)
    {
        _clickHouseService = clickHouseService;
        _cache = cache;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetMetrics(
        [FromQuery(Name = "event_name")] string eventName,
        [FromQuery] long? from,
        [FromQuery] long? to,
        [FromQuery(Name = "group_by")] string? groupBy)
    {
        try
        {
            if (string.IsNullOrEmpty(eventName))
            {
                return BadRequest(new { error = "event_name is required" });
            }

            // Validate groupBy columns to prevent SQL injection
            if (!string.IsNullOrEmpty(groupBy))
            {
                var allowedGroups = new HashSet<string> { "channel", "campaign_id", "toStartOfHour(timestamp)", "toStartOfDay(timestamp)" };
                if (!allowedGroups.Contains(groupBy))
                {
                    return BadRequest(new { error = "invalid group by column" });
                }
            }

            var cacheKey = $"metrics_{eventName}_{from}_{to}_{groupBy}";
            if (_cache.TryGetValue(cacheKey, out var cachedData))
            {
                return Ok(cachedData);
            }

            var metrics = await _clickHouseService.GetMetricsAsync(eventName, from, to, groupBy);

            _cache.Set(cacheKey, metrics, TimeSpan.FromSeconds(CacheTtlSeconds));

            return Ok(metrics);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting metrics");
            return StatusCode(500, new { error = ex.Message });
        }
    }
}
