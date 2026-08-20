using TaskManager.Application.DTOs;

namespace TaskManager.Application.Interfaces;

public interface ITaskService
{
    Task<TaskResponseDto> CreateTaskAsync(int userId, CreateTaskDto dto);
    Task<TaskResponseDto?> GetTaskByIdAsync(int taskId, int userId);
    Task<IEnumerable<TaskResponseDto>> GetUserTasksAsync(int userId);
    Task<TaskResponseDto?> UpdateTaskStatusAsync(int taskId, int userId, UpdateTaskStatusDto dto);
}