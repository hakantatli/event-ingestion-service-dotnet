using ClickHouse.Client.ADO;
using ClickHouse.Client.ADO.Parameters;
using ClickHouse.Client.Copy;
using EventIngestion.Api.Models;
using System.Data;

namespace EventIngestion.Api.Services;

public class ClickHouseService
{
    private readonly string _connectionString;
    private readonly ILogger<ClickHouseService> _logger;
    private bool _initialized = false;

    public ClickHouseService(IConfiguration configuration, ILogger<ClickHouseService> logger)
    {
        _logger = logger;
        var host = configuration["CLICKHOUSE_HOST"] ?? "http://localhost:8123";
        var user = configuration["CLICKHOUSE_USER"] ?? "event_user";
        var pass = configuration["CLICKHOUSE_PASSWORD"] ?? "event_password";
        var db = configuration["CLICKHOUSE_DATABASE"] ?? "events_db";

        // ClickHouse.Client connection string
        _connectionString = $"Host={host.Replace("http://", "").Split(':')[0]};Protocol=http;Port=8123;User={user};Password={pass};Database={db}";
    }

    public async Task EnsureSchemaAsync()
    {
        if (_initialized) return;

        using var connection = new ClickHouseConnection(_connectionString);
        await connection.OpenAsync();

        var query = @"
            CREATE TABLE IF NOT EXISTS events (
                event_id String,
                event_name String,
                user_id String,
                timestamp DateTime,
                channel String,
                campaign_id String,
                tags Array(String),
                metadata Map(String, String),
                inserted_at DateTime DEFAULT now()
            ) ENGINE = ReplacingMergeTree(inserted_at)
            ORDER BY (event_name, timestamp, user_id, event_id);";

        using var command = connection.CreateCommand();
        command.CommandText = query;
        await command.ExecuteNonQueryAsync();

        _initialized = true;
        _logger.LogInformation("ClickHouse schema initialized");
    }

    public async Task BulkInsertAsync(IEnumerable<Event> events)
    {
        await EnsureSchemaAsync();

        using var connection = new ClickHouseConnection(_connectionString);
        await connection.OpenAsync();

        using var bulkCopy = new ClickHouseBulkCopy(connection)
        {
            DestinationTableName = "events",
            BatchSize = 1000
        };

        var dataTable = new DataTable();
        dataTable.Columns.Add("event_id", typeof(string));
        dataTable.Columns.Add("event_name", typeof(string));
        dataTable.Columns.Add("user_id", typeof(string));
        dataTable.Columns.Add("timestamp", typeof(DateTime));
        dataTable.Columns.Add("channel", typeof(string));
        dataTable.Columns.Add("campaign_id", typeof(string));
        dataTable.Columns.Add("tags", typeof(string[]));
        dataTable.Columns.Add("metadata", typeof(IReadOnlyDictionary<string, string>));
        dataTable.Columns.Add("inserted_at", typeof(DateTime));

        foreach (var ev in events)
        {
            dataTable.Rows.Add(
                ev.EventId,
                ev.EventName,
                ev.UserId,
                ev.EventDateTime,
                ev.Channel ?? string.Empty,
                ev.CampaignId ?? string.Empty,
                ev.Tags?.ToArray() ?? Array.Empty<string>(),
                ev.NormalizedMetadata ?? new Dictionary<string, string>(),
                ev.InsertedAt
            );
        }

        await bulkCopy.InitAsync();
        await bulkCopy.WriteToServerAsync(dataTable.CreateDataReader());
    }

    public async Task<MetricsResponse> GetMetricsAsync(string eventName, long? from, long? to, string? groupBy)
    {
        await EnsureSchemaAsync();

        using var connection = new ClickHouseConnection(_connectionString);
        await connection.OpenAsync();

        var sql = "SELECT count() as TotalEventCount, uniqExact(user_id) as UniqueEventCount";
        if (!string.IsNullOrEmpty(groupBy))
        {
            sql += $", {groupBy} as GroupedBy";
        }
        sql += " FROM events FINAL WHERE event_name = @eventName";

        if (from.HasValue) sql += " AND timestamp >= toDateTime(@from)";
        if (to.HasValue) sql += " AND timestamp <= toDateTime(@to)";

        if (!string.IsNullOrEmpty(groupBy))
        {
            sql += $" GROUP BY {groupBy}";
        }

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.Add(new ClickHouseDbParameter { ParameterName = "eventName", Value = eventName });
        if (from.HasValue) command.Parameters.Add(new ClickHouseDbParameter { ParameterName = "from", Value = from.Value });
        if (to.HasValue) command.Parameters.Add(new ClickHouseDbParameter { ParameterName = "to", Value = to.Value });

        var response = new MetricsResponse();
        using var reader = await command.ExecuteReaderAsync();
        
        while (await reader.ReadAsync())
        {
            var total = Convert.ToInt64(reader["TotalEventCount"]);
            var unique = Convert.ToInt64(reader["UniqueEventCount"]);

            if (!string.IsNullOrEmpty(groupBy))
            {
                response.GroupedData.Add(new GroupedData
                {
                    Group = reader["GroupedBy"].ToString(),
                    TotalEventCount = total,
                    UniqueEventCount = unique
                });
                response.TotalEventCount += total;
                response.UniqueEventCount += unique;
            }
            else
            {
                response.TotalEventCount = total;
                response.UniqueEventCount = unique;
            }
        }

        return response;
    }
}
