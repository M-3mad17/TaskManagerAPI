using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskManager.Application.Interfaces;

namespace TaskManager.Infrastructure.BackgroundJobs;

public class TaskProcessingWorker : BackgroundService
{
    private readonly ITaskQueue _taskQueue;
    private readonly ILogger<TaskProcessingWorker> _logger;

    public TaskProcessingWorker(ITaskQueue taskQueue, ILogger<TaskProcessingWorker> logger)
    {
        _taskQueue = taskQueue;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Background Task Processing Worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            var task = await _taskQueue.DequeueAsync(stoppingToken);
            if (task != null)
            {
                _logger.LogInformation($"[Background Worker] Processing Task ID: {task.Id}, Title: '{task.Title}'");

                await Task.Delay(2000, stoppingToken);

                _logger.LogInformation($"[Background Worker] Finished processing Task ID: {task.Id}");
            }
        }
    }
}