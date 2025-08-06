using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

public class StartupService : IHostedService
{
    private readonly IServiceProvider _provider;

    public StartupService(IServiceProvider provider)
    {
        _provider = provider;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _provider.CreateScope();
        var botService = scope.ServiceProvider.GetRequiredService<BotService>();
        await botService.StartAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}