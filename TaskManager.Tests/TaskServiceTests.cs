using System.Linq.Expressions;
using Moq;
using TaskManager.Application.DTOs;
using TaskManager.Application.Exceptions;
using TaskManager.Application.Interfaces;
using TaskManager.Application.Services;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Domain.Interfaces;
using TaskStatus = TaskManager.Domain.Enums.TaskStatus;

namespace TaskManager.Tests;

public class TaskServiceTests
{
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRepository<TaskItem>> _taskRepository = new();
    private readonly Mock<ICacheService> _cacheService = new();
    private readonly Mock<ITaskQueue> _taskQueue = new();

    public TaskServiceTests()
    {
        _unitOfWork.Setup(u => u.Repository<TaskItem>()).Returns(_taskRepository.Object);
    }

    private TaskService CreateService() => new(_unitOfWork.Object, _cacheService.Object, _taskQueue.Object);

    private void SetupFindAsync(List<TaskItem> matches) =>
        _taskRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<TaskItem, bool>>>()))
            .ReturnsAsync(matches);

    [Fact]
    public async Task CreateTaskAsync_ValidTask_CreatesPendingTaskAndQueuesIt()
    {
        SetupFindAsync(new List<TaskItem>());

        var result = await CreateService().CreateTaskAsync(2, new CreateTaskDto
        {
            Title = "Prepare demo",
            Priority = TaskPriority.High
        });

        Assert.Equal(nameof(TaskPriority.High), result.Priority);
        Assert.Equal(nameof(TaskStatus.Pending), result.Status);
        Assert.Equal(2, result.UserId);
        _taskRepository.Verify(r => r.AddAsync(It.Is<TaskItem>(t =>
            t.Title == "Prepare demo" &&
            t.Priority == TaskPriority.High &&
            t.Status == TaskStatus.Pending &&
            t.UserId == 2)), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
        _taskQueue.Verify(q => q.QueueTask(It.Is<TaskItem>(t => t.Title == "Prepare demo")), Times.Once);
    }

    [Fact]
    public async Task CreateTaskAsync_SameTitleSameDay_ThrowsBusinessRuleException()
    {
        SetupFindAsync(new List<TaskItem>
        {
            new() { Id = 1, UserId = 2, Title = "Prepare Demo", CreatedAt = DateTime.UtcNow }
        });

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateTaskAsync(2,
            new CreateTaskDto { Title = "prepare demo", Priority = TaskPriority.Medium }));

        Assert.Equal("A task with the same title has already been created today.", ex.Message);
        _taskRepository.Verify(r => r.AddAsync(It.IsAny<TaskItem>()), Times.Never);
    }

    [Fact]
    public async Task CreateTaskAsync_SameTitleDifferentDay_AllowsCreation()
    {
        SetupFindAsync(new List<TaskItem>());

        await CreateService().CreateTaskAsync(2, new CreateTaskDto
        {
            Title = "Prepare demo",
            Priority = TaskPriority.Medium
        });

        _taskRepository.Verify(r => r.AddAsync(It.IsAny<TaskItem>()), Times.Once);
    }

    [Fact]
    public async Task GetTaskByIdAsync_CacheHit_ReturnsCachedWithoutAccessingDatabase()
    {
        var cached = new TaskResponseDto
        {
            Id = 1,
            Title = "Cached Task",
            Priority = nameof(TaskPriority.High),
            Status = nameof(TaskStatus.Pending),
            UserId = 2
        };
        _cacheService.Setup(c => c.GetAsync<TaskResponseDto>("task_1_user_2")).ReturnsAsync(cached);

        var result = await CreateService().GetTaskByIdAsync(1, 2);

        Assert.Equal("Cached Task", result!.Title);
        _taskRepository.Verify(r => r.GetByIdAsync(1), Times.Never);
    }

    [Fact]
    public async Task GetTaskByIdAsync_CacheMiss_LoadsFromDatabaseAndCachesResult()
    {
        _cacheService.Setup(c => c.GetAsync<TaskResponseDto>("task_1_user_2")).ReturnsAsync((TaskResponseDto?)null);
        _taskRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new TaskItem
        {
            Id = 1,
            Title = "From Database",
            Priority = TaskPriority.High,
            Status = TaskStatus.Pending,
            UserId = 2,
            CreatedAt = DateTime.UtcNow
        });

        var result = await CreateService().GetTaskByIdAsync(1, 2);

        Assert.Equal("From Database", result!.Title);
        _cacheService.Verify(c => c.SetAsync("task_1_user_2", It.IsAny<TaskResponseDto>(), It.IsAny<TimeSpan?>()), Times.Once);
    }

    [Fact]
    public async Task GetTaskByIdAsync_TaskOfAnotherUser_ReturnsNullAndDoesNotCache()
    {
        _cacheService.Setup(c => c.GetAsync<TaskResponseDto>("task_1_user_2")).ReturnsAsync((TaskResponseDto?)null);
        _taskRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new TaskItem
        {
            Id = 1,
            Title = "Secret Task",
            UserId = 99,
            CreatedAt = DateTime.UtcNow
        });

        var result = await CreateService().GetTaskByIdAsync(1, 2);

        Assert.Null(result);
        _cacheService.Verify(c => c.SetAsync(It.IsAny<string>(), It.IsAny<TaskResponseDto>(), It.IsAny<TimeSpan?>()), Times.Never);
    }

    [Fact]
    public async Task GetUserTasksAsync_SortsByPriorityDescendingThenCreatedAtDescending()
    {
        var now = DateTime.UtcNow;
        var tasks = new List<TaskItem>
        {
            new() { Id = 1, Title = "Low task", Priority = TaskPriority.Low, CreatedAt = now.AddMinutes(-1), UserId = 2 },
            new() { Id = 2, Title = "High older", Priority = TaskPriority.High, CreatedAt = now.AddMinutes(-5), UserId = 2 },
            new() { Id = 3, Title = "Medium task", Priority = TaskPriority.Medium, CreatedAt = now.AddMinutes(-2), UserId = 2 },
            new() { Id = 4, Title = "High newer", Priority = TaskPriority.High, CreatedAt = now, UserId = 2 }
        };
        SetupFindAsync(tasks);

        var result = (await CreateService().GetUserTasksAsync(2)).ToList();

        Assert.Equal(new[] { "High newer", "High older", "Medium task", "Low task" }, result.Select(t => t.Title));
    }

    [Fact]
    public async Task UpdateTaskStatusAsync_OwnedTask_UpdatesStatusAndInvalidatesCache()
    {
        _taskRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new TaskItem
        {
            Id = 1,
            Title = "Task One",
            Priority = TaskPriority.High,
            Status = TaskStatus.Pending,
            UserId = 2,
            CreatedAt = DateTime.UtcNow
        });

        var result = await CreateService().UpdateTaskStatusAsync(1, 2,
            new UpdateTaskStatusDto { Status = TaskStatus.InProgress });

        Assert.Equal(nameof(TaskStatus.InProgress), result!.Status);
        _taskRepository.Verify(r => r.Update(It.Is<TaskItem>(t => t.Status == TaskStatus.InProgress)), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
        _cacheService.Verify(c => c.RemoveAsync("task_1_user_2"), Times.Once);
    }

    [Fact]
    public async Task UpdateTaskStatusAsync_TaskOfAnotherUser_ReturnsNullAndDoesNothing()
    {
        _taskRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new TaskItem
        {
            Id = 1,
            Title = "Secret Task",
            UserId = 99,
            CreatedAt = DateTime.UtcNow
        });

        var result = await CreateService().UpdateTaskStatusAsync(1, 2,
            new UpdateTaskStatusDto { Status = TaskStatus.Done });

        Assert.Null(result);
        _taskRepository.Verify(r => r.Update(It.IsAny<TaskItem>()), Times.Never);
        _cacheService.Verify(c => c.RemoveAsync(It.IsAny<string>()), Times.Never);
    }
}