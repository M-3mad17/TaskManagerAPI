using TaskManager.Domain.Entities;

namespace TaskManager.Application.Interfaces;

public interface ITaskQueue
{
    void QueueTask(TaskItem task);
    Task<TaskItem> DequeueAsync(CancellationToken cancellationToken);
}