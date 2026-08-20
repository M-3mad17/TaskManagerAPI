using TaskManager.Application.DTOs;

namespace TaskManager.Application.Interfaces;

public interface IAdminService
{
    Task<IEnumerable<UserProfileDto>> GetAllUsersAsync();
    Task<UserProfileDto> CreateUserAsync(CreateUserByAdminDto dto);
    Task<bool> DeleteUserAsync(int userId);
}