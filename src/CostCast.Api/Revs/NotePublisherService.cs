using CostCast.Infrastructure.AzureDevOps;

namespace CostCast.Api.Revs;

/// <summary>Runs the note outbox every 15 seconds.</summary>
public sealed class NotePublisherService(IServiceScopeFactory scopes, ILogger<NotePublisherService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<NotePublisher>().PublishPendingAsync(ct: stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Note publisher run failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
