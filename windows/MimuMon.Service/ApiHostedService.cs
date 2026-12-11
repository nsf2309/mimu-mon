using MimuMon.Core.Config;
using MimuMon.Core.Http;

namespace MimuMon.Service;

public sealed class ApiHostedService : BackgroundService
{
    private readonly ILogger<ApiHostedService> _logger;
    private ApiServer? _server;

    public ApiHostedService(ILogger<ApiHostedService> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var config = AppConfig.LoadOrCreate();
        config.Normalize();

        _server = new ApiServer(config);
        try
        {
            _server.Start();
            _logger.LogInformation(
                "mimu-mon listening on {Bind}:{Port}",
                config.Bind,
                config.Port);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to start HTTP listener. Try running as Administrator or reserve the URL ACL.");
            throw;
        }

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // shutdown
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_server is not null)
            await _server.DisposeAsync().ConfigureAwait(false);
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }
}
