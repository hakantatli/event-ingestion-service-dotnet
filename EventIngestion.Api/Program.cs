using System.Text.Json;
using EventIngestion.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
    });

builder.Services.AddMemoryCache();

// Register services
builder.Services.AddSingleton<ClickHouseService>();
builder.Services.AddSingleton<EventBatcher>();
builder.Services.AddHostedService<EventBatcher>(sp => sp.GetRequiredService<EventBatcher>());

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthorization();

app.MapControllers();

// Ensure ClickHouse schema on startup
using (var scope = app.Services.CreateScope())
{
    var clickHouseService = scope.ServiceProvider.GetRequiredService<ClickHouseService>();
    try 
    {
        await clickHouseService.EnsureSchemaAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Warning: Could not initialize ClickHouse schema on startup: {ex.Message}");
        // We'll retry on the first request
    }
}

app.Run();
