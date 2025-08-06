using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

public class PostgresListenerService : BackgroundService
{
    private readonly ILogger<PostgresListenerService> _logger;
    private readonly string _connectionString;
    private readonly BotService _botService;

    public PostgresListenerService(ILogger<PostgresListenerService> logger, BotService botService)
    {
        _logger = logger;
        _botService = botService;
        _connectionString = "Host=localhost;Database=coffeebot;Username=postgres;Password=1234";
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(stoppingToken);

        conn.Notification += async (o, e) =>
        {
            _logger.LogInformation($"Получено уведомление: {e.Channel} - {e.Payload}");
        };

        await using (var cmd = new NpgsqlCommand("LISTEN user_changed;", conn))
        {
            await cmd.ExecuteNonQueryAsync(stoppingToken);
        }

        _logger.LogInformation("PostgresListenerService запущен. Слушаем канал user_changed...");

        while (!stoppingToken.IsCancellationRequested)
        {
            await conn.WaitAsync(stoppingToken);
        }
    }
}