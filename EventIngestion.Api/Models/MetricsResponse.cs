namespace EventIngestion.Api.Models;

public record MetricsResponse
{
    public long TotalEventCount { get; set; }
    public long UniqueEventCount { get; set; }
    public List<GroupedData> GroupedData { get; set; } = new();
}

public record GroupedData
{
    public string? Group { get; set; }
    public long TotalEventCount { get; set; }
    public long UniqueEventCount { get; set; }
}
