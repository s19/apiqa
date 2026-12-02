using APIQA.Application.Interfaces;
using APIQA.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace APIQA.Infrastructure.Background;

public class AssessmentRunWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly AssessmentRunQueue _queue;
    private readonly ILogger<AssessmentRunWorker> _log;

    public AssessmentRunWorker(IServiceScopeFactory scopes, AssessmentRunQueue queue, ILogger<AssessmentRunWorker> log)
    {
        _scopes = scopes;
        _queue = queue;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var boot = _scopes.CreateScope();
            var runs = boot.ServiceProvider.GetRequiredService<IAssessmentRunRepository>();
            foreach (var run in await runs.ListActiveAsync(stoppingToken))
                _queue.Enqueue(run.Id);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "не удалось подхватить незавершённые прогоны");
        }

        await foreach (var id in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<AssessmentRunService>();
                await svc.ProcessAsync(id, stoppingToken);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "прогон {Id} упал", id);
            }
        }
    }
}
