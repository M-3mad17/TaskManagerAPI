using TaskManager.Application.DTOs;
using TaskManager.Application.Exceptions;
using TaskManager.Application.Interfaces;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Domain.Interfaces;
using TaskStatus = TaskManager.Domain.Enums.TaskStatus;

namespace TaskManager.Application.Services;

public class TaskService : ITaskService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cacheService;
    private readonly ITaskQueue _taskQueue;

    public TaskService(IUnitOfWork unitOfWork, ICacheService cacheService, ITaskQueue taskQueue)
    {
        _unitOfWork = unitOfWork;
        _cacheService = cacheService;
        _taskQueue = taskQueue;
    }

    public async Task<TaskResponseDto> CreateTaskAsync(int userId, CreateTaskDto dto)
    {
        var today = DateTime.UtcNow.Date;

        var duplicate = (await _unitOfWork.Repository<TaskItem>().FindAsync(t =>
            t.UserId == userId &&
            t.Title.ToLower() == dto.Title.ToLower() &&
            t.CreatedAt.Date == today)).FirstOrDefault();

        if (duplicate != null)
            throw new BusinessRuleException("A task with the same title has already been created today.");

        var task = new TaskItem
        {
            Title = dto.Title,
            Description = dto.Description,
            Priority = dto.Priority,
            Status = TaskStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UserId = userId
        };

        await _unitOfWork.Repository<TaskItem>().AddAsync(task);
        await _unitOfWork.CompleteAsync();

        _taskQueue.QueueTask(task);

        return MapToDto(task);
    }

    public async Task<TaskResponseDto?> GetTaskByIdAsync(int taskId, int userId)
    {
        string cacheKey = $"task_{taskId}_user_{userId}";

        var cachedTask = await _cacheService.GetAsync<TaskResponseDto>(cacheKey);
        if (cachedTask != null) return cachedTask;

        var task = await _unitOfWork.Repository<TaskItem>().GetByIdAsync(taskId);
        if (task == null || task.UserId != userId) return null;

        var response = MapToDto(task);

        await _cacheService.SetAsync(cacheKey, response, TimeSpan.FromMinutes(10));

        return response;
    }

    public async Task<IEnumerable<TaskResponseDto>> GetUserTasksAsync(int userId)
    {
        var tasks = await _unitOfWork.Repository<TaskItem>().FindAsync(t => t.UserId == userId);

        var sortedTasks = tasks
            .OrderByDescending(t => t.Priority)
            .ThenByDescending(t => t.CreatedAt);

        return sortedTasks.Select(MapToDto);
    }

    public async Task<TaskResponseDto?> UpdateTaskStatusAsync(int taskId, int userId, UpdateTaskStatusDto dto)
    {
        var task = await _unitOfWork.Repository<TaskItem>().GetByIdAsync(taskId);
        if (task == null || task.UserId != userId) return null;

        task.Status = dto.Status;
        _unitOfWork.Repository<TaskItem>().Update(task);
        await _unitOfWork.CompleteAsync();

        string cacheKey = $"task_{taskId}_user_{userId}";
        await _cacheService.RemoveAsync(cacheKey);

        return MapToDto(task);
    }

    private static TaskResponseDto MapToDto(TaskItem task) => new()
    {
        Id = task.Id,
        Title = task.Title,
        Description = task.Description,
        Status = task.Status.ToString(),
        Priority = task.Priority.ToString(),
        CreatedAt = task.CreatedAt,
        UserId = task.UserId
    };
}