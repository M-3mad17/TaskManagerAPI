using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using TaskManager.Application.DTOs;
using TaskManager.Application.Exceptions;
using TaskManager.Application.Interfaces;
using TaskManager.Domain.Entities;
using TaskManager.Domain.Enums;
using TaskManager.Domain.Interfaces;

namespace TaskManager.Application.Services;

public class AuthService : IAuthService
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    private readonly IUnitOfWork _unitOfWork;
    private readonly IConfiguration _configuration;

    public AuthService(IUnitOfWork unitOfWork, IConfiguration configuration)
    {
        _unitOfWork = unitOfWork;
        _configuration = configuration;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterDto dto)
    {
        var existingUser = (await _unitOfWork.Repository<User>()
            .FindAsync(u => u.Email == dto.Email)).FirstOrDefault();

        if (existingUser != null)
            throw new BusinessRuleException("Email is already registered.");

        var user = new User
        {
            Name = dto.Name,
            Email = dto.Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
            Role = UserRole.User,
            CreatedAt = DateTime.UtcNow
        };

        await _unitOfWork.Repository<User>().AddAsync(user);
        var (refreshEntity, rawRefreshToken) = CreateRefreshTokenEntity(user);
        await _unitOfWork.Repository<RefreshToken>().AddAsync(refreshEntity);
        await _unitOfWork.CompleteAsync();

        var token = GenerateJwtToken(user);
        return new AuthResponseDto
        {
            Token = token,
            RefreshToken = rawRefreshToken,
            Email = user.Email,
            Role = user.Role.ToString()
        };
    }

    public async Task<AuthResponseDto> LoginAsync(LoginDto dto)
    {
        var user = (await _unitOfWork.Repository<User>()
            .FindAsync(u => u.Email == dto.Email)).FirstOrDefault();

        if (user == null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
            throw new BusinessRuleException("Invalid email or password.");

        var (refreshTokenEntity, rawRefreshToken) = CreateRefreshTokenEntity(user);
        await _unitOfWork.Repository<RefreshToken>().AddAsync(refreshTokenEntity);
        await _unitOfWork.CompleteAsync();

        var token = GenerateJwtToken(user);
        return new AuthResponseDto
        {
            Token = token,
            RefreshToken = rawRefreshToken,
            Email = user.Email,
            Role = user.Role.ToString()
        };
    }

    public async Task<AuthResponseDto> RefreshTokenAsync(string refreshToken)
    {
        var tokenHash = HashToken(refreshToken);
        var storedToken = (await _unitOfWork.Repository<RefreshToken>()
            .FindAsync(t => t.TokenHash == tokenHash &&
                            !t.IsUsed &&
                            !t.IsRevoked &&
                            t.ExpiresAtUtc > DateTime.UtcNow)).FirstOrDefault();

        if (storedToken == null)
            throw new BusinessRuleException("Invalid or expired refresh token.");

        var user = await _unitOfWork.Repository<User>().GetByIdAsync(storedToken.UserId);
        if (user == null)
            throw new BusinessRuleException("Invalid or expired refresh token.");

        storedToken.IsUsed = true;
        _unitOfWork.Repository<RefreshToken>().Update(storedToken);

        var (newRefreshToken, newRawRefreshToken) = CreateRefreshTokenEntity(user);
        await _unitOfWork.Repository<RefreshToken>().AddAsync(newRefreshToken);
        await _unitOfWork.CompleteAsync();

        var token = GenerateJwtToken(user);
        return new AuthResponseDto
        {
            Token = token,
            RefreshToken = newRawRefreshToken,
            Email = user.Email,
            Role = user.Role.ToString()
        };
    }

    public async Task RevokeRefreshTokenAsync(string refreshToken)
    {
        var tokenHash = HashToken(refreshToken);
        var storedToken = (await _unitOfWork.Repository<RefreshToken>()
            .FindAsync(t => t.TokenHash == tokenHash && !t.IsRevoked)).FirstOrDefault();

        if (storedToken != null)
        {
            storedToken.IsRevoked = true;
            storedToken.IsUsed = true;
            _unitOfWork.Repository<RefreshToken>().Update(storedToken);
            await _unitOfWork.CompleteAsync();
        }
    }

    public async Task<UserProfileDto?> GetProfileAsync(int userId)
    {
        var user = await _unitOfWork.Repository<User>().GetByIdAsync(userId);
        if (user == null) return null;

        return new UserProfileDto
        {
            Id = user.Id,
            Name = user.Name,
            Email = user.Email,
            Role = user.Role.ToString(),
            CreatedAt = user.CreatedAt
        };
    }

    private static (RefreshToken Entity, string RawToken) CreateRefreshTokenEntity(User user)
    {
        var rawToken = GenerateSecureToken();
        var entity = new RefreshToken
        {
            User = user,
            TokenHash = HashToken(rawToken),
            ExpiresAtUtc = DateTime.UtcNow.Add(RefreshTokenLifetime),
            CreatedAtUtc = DateTime.UtcNow
        };
        return (entity, rawToken);
    }

    private static string GenerateSecureToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private string GenerateJwtToken(User user)
    {
        var jwtSettings = _configuration.GetSection("JwtSettings");
        var key = Encoding.UTF8.GetBytes(jwtSettings["Secret"]!);

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        };

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(double.Parse(jwtSettings["DurationInMinutes"]!)),
            Issuer = jwtSettings["Issuer"],
            Audience = jwtSettings["Audience"],
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
        };

        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }
}