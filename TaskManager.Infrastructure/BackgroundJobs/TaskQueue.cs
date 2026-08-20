using System.Collections.Concurrent;
using TaskManager.Application.Interfaces;
using TaskManager.Domain.Entities;

namespace TaskManager.Infrastructure.BackgroundJobs;

public class TaskQueue : ITaskQueue
{
    private readonly ConcurrentQueue<TaskItem> _tasks = new();
    private readonly SemaphoreSlim _signal = new(0);

    public void QueueTask(TaskItem task)
    {
        _tasks.Enqueue(task);
        _signal.Release();
    }

    public async Task<TaskItem> DequeueAsync(CancellationToken cancellationToken)
    {
        await _signal.WaitAsync(cancellationToken);
        _tasks.TryDequeue(out var task);
        return task!;
    }
}