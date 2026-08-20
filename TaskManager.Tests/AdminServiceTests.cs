using System.Linq.Expressions;
using Moq;
using TaskManager.Application.DTOs;
using TaskManager.Application.Exceptions;
using TaskManager.Application.Services;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Domain.Interfaces;

namespace TaskManager.Tests;

public class AdminServiceTests
{
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRepository<User>> _userRepository = new();

    public AdminServiceTests()
    {
        _unitOfWork.Setup(u => u.Repository<User>()).Returns(_userRepository.Object);
    }

    private AdminService CreateService() => new(_unitOfWork.Object);

    [Fact]
    public async Task GetAllUsersAsync_ReturnsMappedProfiles()
    {
        _userRepository.Setup(r => r.GetAllAsync()).ReturnsAsync(new List<User>
        {
            new() { Id = 1, Name = "System Admin", Email = "admin@example.com", Role = UserRole.Admin, CreatedAt = DateTime.UtcNow },
            new() { Id = 2, Name = "Mohamed", Email = "mohamed@example.com", Role = UserRole.User, CreatedAt = DateTime.UtcNow }
        });

        var result = (await CreateService().GetAllUsersAsync()).ToList();

        Assert.Equal(2, result.Count);
        Assert.Equal(nameof(UserRole.Admin), result[0].Role);
        Assert.Equal(nameof(UserRole.User), result[1].Role);
        Assert.Equal("mohamed@example.com", result[1].Email);
    }

    [Fact]
    public async Task CreateUserAsync_ValidData_ReturnsProfileAndHashesPassword()
    {
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User>());

        var result = await CreateService().CreateUserAsync(new CreateUserByAdminDto
        {
            Name = "Ahmed",
            Email = "ahmed@example.com",
            Password = "Ahmed@123",
            Role = UserRole.User
        });

        Assert.Equal("Ahmed", result.Name);
        _userRepository.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Email == "ahmed@example.com" &&
            u.Role == UserRole.User &&
            u.PasswordHash != "Ahmed@123" &&
            u.PasswordHash.StartsWith("$2"))), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
    }

    [Fact]
    public async Task CreateUserAsync_DuplicateEmail_ThrowsBusinessRuleException()
    {
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User> { new() { Email = "ahmed@example.com", PasswordHash = "hash" } });

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().CreateUserAsync(
            new CreateUserByAdminDto { Name = "Ahmed", Email = "ahmed@example.com", Password = "Ahmed@123", Role = UserRole.User }));

        Assert.Equal("User with this email already exists.", ex.Message);
        _userRepository.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task DeleteUserAsync_AdminUser_ThrowsBusinessRuleException()
    {
        _userRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new User
        {
            Id = 1,
            Email = "admin@example.com",
            Role = UserRole.Admin
        });

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService().DeleteUserAsync(1));

        Assert.Equal("Cannot delete an admin user.", ex.Message);
        _userRepository.Verify(r => r.Remove(It.IsAny<User>()), Times.Never);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteUserAsync_UserNotFound_ReturnsFalse()
    {
        _userRepository.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((User?)null);

        var result = await CreateService().DeleteUserAsync(99);

        Assert.False(result);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Never);
    }

    [Fact]
    public async Task DeleteUserAsync_RegularUser_MarksAsDeletedAndReturnsTrue()
    {
        _userRepository.Setup(r => r.GetByIdAsync(3)).ReturnsAsync(new User
        {
            Id = 3,
            Email = "mohamed@example.com",
            Role = UserRole.User
        });

        var result = await CreateService().DeleteUserAsync(3);

        Assert.True(result);
        _userRepository.Verify(r => r.Update(It.Is<User>(u => u.IsDeleted)), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
    }
}