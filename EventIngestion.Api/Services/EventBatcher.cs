using System.Threading.Channels;
using EventIngestion.Api.Models;

namespace EventIngestion.Api.Services;

public class EventBatcher : BackgroundService
{
    private readonly Channel<Event> _channel;
    private readonly ClickHouseService _clickHouseService;
    private readonly ILogger<EventBatcher> _logger;
    private readonly int _batchSize = 1000;
    private readonly TimeSpan _flushInterval = TimeSpan.FromMilliseconds(50);

    public EventBatcher(ClickHouseService clickHouseService, ILogger<EventBatcher> logger)
    {
        _clickHouseService = clickHouseService;
        _logger = logger;
        _channel = Channel.CreateUnbounded<Event>(new UnboundedChannelOptions
        {
            SingleReader = true
        });
    }

    public async ValueTask QueueEvent(Event ev)
    {
        await _channel.Writer.WriteAsync(ev);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("EventBatcher service started");

        var batch = new List<Event>(_batchSize);
        var nextFlush = DateTime.UtcNow + _flushInterval;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                // Try to read an item from the channel with a timeout
                var waitTime = nextFlush - DateTime.UtcNow;
                if (waitTime < TimeSpan.Zero) waitTime = TimeSpan.Zero;

                try
                {
                    if (await _channel.Reader.WaitToReadAsync(new CancellationTokenSource(waitTime).Token))
                    {
                        if (_channel.Reader.TryRead(out var ev))
                        {
                            batch.Add(ev);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Timeout reached, time to flush
                }

                if (batch.Count >= _batchSize || (batch.Count > 0 && DateTime.UtcNow >= nextFlush))
                {
                    await FlushBatch(batch);
                    nextFlush = DateTime.UtcNow + _flushInterval;
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in EventBatcher loop");
        }
        finally
        {
            if (batch.Count > 0)
            {
                await FlushBatch(batch);
            }
        }
    }

    private async Task FlushBatch(List<Event> batch)
    {
        try
        {
            _logger.LogDebug("Flushing {Count} events to ClickHouse", batch.Count);
            await _clickHouseService.BulkInsertAsync(batch);
            batch.Clear();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to flush batch to ClickHouse");
            // In production, you might want to retry or send to a DLQ
            batch.Clear(); 
        }
    }
}
