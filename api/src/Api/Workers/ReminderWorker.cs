using Accounting.Notifications;
using Microsoft.Extensions.Options;

namespace Api.Workers;

/// <summary>
/// Worker de recordatorios: cada intervalo reclama vencidos y los avisa por el canal in-app.
/// El reclamo usa FOR UPDATE SKIP LOCKED, así varias réplicas no duplican avisos.
/// Se apaga con Notifications__WorkerEnabled=false.
/// </summary>
public sealed class ReminderWorker(
    IServiceScopeFactory scopes,
    IOptions<NotificationOptions> options,
    ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.WorkerEnabled)
        {
            logger.LogInformation("Worker de recordatorios apagado por configuración.");
            return;
        }
        var interval = TimeSpan.FromSeconds(Math.Max(5, options.Value.WorkerIntervalSeconds));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var dispatch = scope.ServiceProvider.GetRequiredService<ReminderDispatchService>();
                await dispatch.DispatchDueAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Fallo despachando recordatorios vencidos; se reintenta en el próximo ciclo.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
