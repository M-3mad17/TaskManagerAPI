using System.Linq.Expressions;
using Microsoft.Extensions.Configuration;
using Moq;
using TaskManager.Application.DTOs;
using TaskManager.Application.Exceptions;
using TaskManager.Application.Services;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Domain.Interfaces;

namespace TaskManager.Tests;

public class AuthServiceTests
{
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IRepository<User>> _userRepository = new();
    private readonly Mock<IRepository<RefreshToken>> _refreshTokenRepository = new();
    private readonly IConfiguration _configuration = CreateJwtConfiguration();

    public AuthServiceTests()
    {
        _unitOfWork.Setup(u => u.Repository<User>()).Returns(_userRepository.Object);
        _unitOfWork.Setup(u => u.Repository<RefreshToken>()).Returns(_refreshTokenRepository.Object);
    }

    [Fact]
    public async Task RegisterAsync_NewEmail_ReturnsTokenAndSavesUser()
    {
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User>());

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var result = await service.RegisterAsync(new RegisterDto
        {
            Name = "Mohamed",
            Email = "mohamed@example.com",
            Password = "Mohamed@123"
        });

        Assert.NotNull(result.Token);
        Assert.NotEmpty(result.Token);
        Assert.NotEmpty(result.RefreshToken);
        Assert.Equal("mohamed@example.com", result.Email);
        Assert.Equal(nameof(UserRole.User), result.Role);
        _userRepository.Verify(r => r.AddAsync(It.Is<User>(u =>
            u.Name == "Mohamed" &&
            u.Email == "mohamed@example.com" &&
            u.PasswordHash != "Mohamed@123" &&
            u.PasswordHash.StartsWith("$2"))), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_DuplicateEmail_ThrowsBusinessRuleException()
    {
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User> { new() { Email = "mohamed@example.com", PasswordHash = "hash" } });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.RegisterAsync(
            new RegisterDto { Name = "Mohamed", Email = "mohamed@example.com", Password = "Mohamed@123" }));

        Assert.Equal("Email is already registered.", ex.Message);
        _userRepository.Verify(r => r.AddAsync(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_CorrectCredentials_ReturnsToken()
    {
        var user = new User
        {
            Id = 1,
            Name = "Mohamed",
            Email = "mohamed@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Mohamed@123"),
            Role = UserRole.User,
            CreatedAt = DateTime.UtcNow
        };
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User> { user });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var result = await service.LoginAsync(new LoginDto { Email = "mohamed@example.com", Password = "Mohamed@123" });

        Assert.NotNull(result.Token);
        Assert.NotEmpty(result.Token);
        Assert.NotEmpty(result.RefreshToken);
        Assert.Equal(nameof(UserRole.User), result.Role);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ThrowsBusinessRuleException()
    {
        var user = new User
        {
            Id = 1,
            Name = "Mohamed",
            Email = "mohamed@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Correct@123"),
            Role = UserRole.User,
            CreatedAt = DateTime.UtcNow
        };
        _userRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<User, bool>>>()))
            .ReturnsAsync(new List<User> { user });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.LoginAsync(
            new LoginDto { Email = "mohamed@example.com", Password = "WrongPass@123" }));

        Assert.Equal("Invalid email or password.", ex.Message);
    }

    [Fact]
    public async Task GetProfileAsync_ExistingUser_ReturnsProfile()
    {
        _userRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(new User
        {
            Id = 1,
            Name = "Mohamed",
            Email = "mohamed@example.com",
            Role = UserRole.User,
            CreatedAt = DateTime.UtcNow
        });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var result = await service.GetProfileAsync(1);

        Assert.NotNull(result);
        Assert.Equal("Mohamed", result!.Name);
        Assert.Equal("mohamed@example.com", result.Email);
        Assert.Equal(nameof(UserRole.User), result.Role);
    }

    [Fact]
    public async Task GetProfileAsync_MissingUser_ReturnsNull()
    {
        _userRepository.Setup(r => r.GetByIdAsync(99)).ReturnsAsync((User?)null);

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var result = await service.GetProfileAsync(99);

        Assert.Null(result);
    }

    [Fact]
    public async Task RefreshTokenAsync_ValidToken_RotatesAndReturnsNewTokenPair()
    {
        var user = new User
        {
            Id = 1,
            Email = "mohamed@example.com",
            Role = UserRole.User,
            PasswordHash = "hash"
        };
        var stored = new RefreshToken
        {
            Id = 10,
            UserId = 1,
            TokenHash = "existing-hash",
            ExpiresAtUtc = DateTime.UtcNow.AddDays(6),
            IsUsed = false,
            IsRevoked = false
        };
        _refreshTokenRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<RefreshToken, bool>>>()))
            .ReturnsAsync(new List<RefreshToken> { stored });
        _userRepository.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(user);

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var result = await service.RefreshTokenAsync("raw-refresh-token");

        Assert.NotEmpty(result.Token);
        Assert.NotEmpty(result.RefreshToken);
        Assert.Equal("mohamed@example.com", result.Email);
        _refreshTokenRepository.Verify(r => r.Update(It.Is<RefreshToken>(t => t.IsUsed)), Times.Once);
        _refreshTokenRepository.Verify(r => r.AddAsync(It.Is<RefreshToken>(t =>
            t.ExpiresAtUtc > DateTime.UtcNow)), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
    }

    [Fact]
    public async Task RefreshTokenAsync_ExpiredToken_ThrowsBusinessRuleException()
    {
        _refreshTokenRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<RefreshToken, bool>>>()))
            .ReturnsAsync(new List<RefreshToken>
            {
                new() { Id = 10, UserId = 1, TokenHash = "hash", ExpiresAtUtc = DateTime.UtcNow.AddDays(-1), IsUsed = false, IsRevoked = false }
            });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.RefreshTokenAsync("raw-refresh-token"));

        Assert.Equal("Invalid or expired refresh token.", ex.Message);
        _refreshTokenRepository.Verify(r => r.Update(It.IsAny<RefreshToken>()), Times.Never);
    }

    [Fact]
    public async Task RefreshTokenAsync_AlreadyUsedToken_ThrowsBusinessRuleException()
    {
        _refreshTokenRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<RefreshToken, bool>>>()))
            .ReturnsAsync(new List<RefreshToken>
            {
                new() { Id = 10, UserId = 1, TokenHash = "hash", ExpiresAtUtc = DateTime.UtcNow.AddDays(1), IsUsed = true, IsRevoked = false }
            });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        var ex = await Assert.ThrowsAsync<BusinessRuleException>(() => service.RefreshTokenAsync("raw-refresh-token"));

        Assert.Equal("Invalid or expired refresh token.", ex.Message);
        _refreshTokenRepository.Verify(r => r.Update(It.IsAny<RefreshToken>()), Times.Never);
    }

    [Fact]
    public async Task RevokeRefreshTokenAsync_ValidToken_MarksAsRevoked()
    {
        _refreshTokenRepository.Setup(r => r.FindAsync(It.IsAny<Expression<Func<RefreshToken, bool>>>()))
            .ReturnsAsync(new List<RefreshToken>
            {
                new() { Id = 10, UserId = 1, TokenHash = "hash", ExpiresAtUtc = DateTime.UtcNow.AddDays(1), IsUsed = false, IsRevoked = false }
            });

        var service = new AuthService(_unitOfWork.Object, _configuration);

        await service.RevokeRefreshTokenAsync("raw-refresh-token");

        _refreshTokenRepository.Verify(r => r.Update(It.Is<RefreshToken>(t => t.IsUsed && t.IsRevoked)), Times.Once);
        _unitOfWork.Verify(u => u.CompleteAsync(), Times.Once);
    }

    private static IConfiguration CreateJwtConfiguration()
    {
        var values = new Dictionary<string, string?>
        {
            ["JwtSettings:Secret"] = "ThisIsATestSecretKeyThatIsDefinitelyLongEnough123!",
            ["JwtSettings:Issuer"] = "TestIssuer",
            ["JwtSettings:Audience"] = "TestAudience",
            ["JwtSettings:DurationInMinutes"] = "60"
        };
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}