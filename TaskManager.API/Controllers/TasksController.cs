using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskManager.Application.DTOs;
using TaskManager.Application.Interfaces;

namespace TaskManager.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TasksController : ControllerBase
{
    private readonly ITaskService _taskService;

    public TasksController(ITaskService taskService)
    {
        _taskService = taskService;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]
    public async Task<IActionResult> CreateTask([FromBody] CreateTaskDto dto)
    {
        var result = await _taskService.CreateTaskAsync(CurrentUserId, dto);
        return CreatedAtAction(nameof(GetTaskById), new { id = result.Id }, result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetTaskById(int id)
    {
        var task = await _taskService.GetTaskByIdAsync(id, CurrentUserId);
        if (task == null) return NotFound(new { message = "Task not found or access denied." });

        return Ok(task);
    }

    [HttpGet]
    public async Task<IActionResult> GetUserTasks()
    {
        var tasks = await _taskService.GetUserTasksAsync(CurrentUserId);
        return Ok(tasks);
    }

    [HttpPut("{id}/status")]
    public async Task<IActionResult> UpdateTaskStatus(int id, [FromBody] UpdateTaskStatusDto dto)
    {
        var task = await _taskService.UpdateTaskStatusAsync(id, CurrentUserId, dto);
        if (task == null) return NotFound(new { message = "Task not found or access denied." });

        return Ok(task);
    }
}