using System.ComponentModel.DataAnnotations;
using TaskManager.Domain.Enums;

namespace TaskManager.Application.DTOs;

public class UpdateTaskStatusDto
{
    [Range(1, 3)]
    public TaskManager.Domain.Enums.TaskStatus Status { get; set; }
}