using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Data;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Utilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

[Route("api/[controller]")]
[ApiController]
public class AccountController : ControllerBase
{
    private readonly IUserService _userService;
    private readonly ITokenService _tokenService;
    private readonly ApplicationDbContext _context;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        IUserService userService,
        ITokenService tokenService,
        ApplicationDbContext context,
        ILogger<AccountController> logger)
    {
        _userService = userService;
        _tokenService = tokenService;
        _context = context;
        _logger = logger;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromForm] RegisterModel model)
    {
        _logger.LogInformation("Register endpoint hit with username: {UserName}", model.UserName);

        var result = await _userService.RegisterUserAsync(model);

        if (result is ObjectResult { StatusCode: StatusCodes.Status200OK } okResult)
        {
            var user = await _userService.FindByUserNameAsync(model.UserName);
            if (user != null)
            {
                var token = _tokenService.GenerateToken(user);
                _logger.LogInformation("User {UserName} registered successfully", user.UserName);
                return Ok(new { Message = okResult.Value, Token = token });
            }

            _logger.LogWarning("Register succeeded but user lookup failed for {UserName}", model.UserName);
            return BadRequest(new { Message = "User registration failed." });
        }

        if (result is ObjectResult failure && failure.Value is string reason)
        {
            _logger.LogWarning("User registration failed for {UserName}: {Reason}", model.UserName, reason);
            return BadRequest(new { Message = reason });
        }

        _logger.LogWarning("User registration failed for username: {UserName}", model.UserName);
        return BadRequest(new { Message = "User registration failed." });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginModel model)
    {
        _logger.LogInformation("Login attempt for username: {UserName}", model.UserName);

        var user = await _userService.FindByUserNameAsync(model.UserName);
        if (user == null || !(await _userService.CheckPasswordAsync(user, model.Password)))
        {
            _logger.LogWarning("Invalid login attempt for username: {UserName}", model.UserName);
            return Unauthorized(new { Message = "Invalid credentials" });
        }

        var profilePhotoUrl = Url.Content($"~/images/profiles/{Path.GetFileName(user.ProfilePhoto)}");
        var bannerPhotoUrl = string.IsNullOrEmpty(user.BannerPhoto)
            ? null
            : Url.Content($"~/images/banners/{Path.GetFileName(user.BannerPhoto)}");

        var token = _tokenService.GenerateToken(user);
        _logger.LogInformation("User {UserName} logged in successfully", user.UserName);

        return Ok(new
        {
            Token = token,
            UserName = user.UserName,
            Email = user.Email,
            ProfilePhoto = profilePhotoUrl,
            BannerPhoto = bannerPhotoUrl,
            Bio = user.Bio
        });
    }

    [HttpGet("search")]
    public async Task<IActionResult> SearchUsers(
        [FromQuery] string? query = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (page < 1)
        {
            return BadRequest(new { message = "page must be 1 or greater." });
        }

        if (pageSize < 1 || pageSize > 50)
        {
            return BadRequest(new { message = "pageSize must be between 1 and 50." });
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return Ok(Array.Empty<UserSearchResultDto>());
        }

        var trimmed = query.Trim();
        var lowered = trimmed.ToLower();

        var currentUserId = JwtHelper.GetUserIdFromToken(HttpContext);

        IQueryable<ApplicationUser> q = _context.Users;

        if (currentUserId != null)
        {
            q = q.Where(u => u.Id != currentUserId);
        }

        q = q.Where(u => u.UserName != null && u.UserName.ToLower().Contains(lowered));

        var users = await q
            .OrderBy(u => u.UserName != null && u.UserName.ToLower().StartsWith(lowered) ? 0 : 1)
            .ThenBy(u => u.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        var result = users.Select(u => new UserSearchResultDto
        {
            Id = u.Id,
            UserName = u.UserName ?? string.Empty,
            ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(u.ProfilePhoto)}")
        }).ToList();

        return Ok(result);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetUserById(string id)
    {
        var user = await _userService.FindByIdAsync(id);
        if (user == null)
        {
            _logger.LogWarning("User not found for ID: {Id}", id);
            return NotFound(new { Message = "User not found." });
        }

        var profilePhotoUrl = Url.Content($"~/images/profiles/{Path.GetFileName(user.ProfilePhoto)}");
        var bannerPhotoUrl = string.IsNullOrEmpty(user.BannerPhoto)
            ? null
            : Url.Content($"~/images/banners/{Path.GetFileName(user.BannerPhoto)}");

        return Ok(new UserAccountDto
        {
            Id = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            ProfilePhoto = profilePhotoUrl,
            BannerPhoto = bannerPhotoUrl,
            Bio = user.Bio
        });
    }

    [HttpGet("getUserDetailsByUserName/{username}")]
    public async Task<IActionResult> GetUserDetailsByUserName(string username)
    {
        var user = await _userService.FindByUserNameAsync(username);
        if (user == null)
        {
            _logger.LogWarning("User not found for username: {UserName}", username);
            return NotFound(new { Message = "User not found." });
        }

        var profilePhotoUrl = Url.Content($"~/images/profiles/{Path.GetFileName(user.ProfilePhoto)}");
        var bannerPhotoUrl = string.IsNullOrEmpty(user.BannerPhoto)
            ? null
            : Url.Content($"~/images/banners/{Path.GetFileName(user.BannerPhoto)}");

        return Ok(new UserAccountDto
        {
            Id = user.Id,
            UserName = user.UserName,
            Email = user.Email,
            ProfilePhoto = profilePhotoUrl,
            BannerPhoto = bannerPhotoUrl,
            Bio = user.Bio
        });
    }

    [HttpPost("updateProfile")]
    public async Task<IActionResult> UpdateProfile([FromQuery] string userId, [FromForm] UpdateProfileDto model)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return BadRequest(new { Message = "User ID is required." });
        }

        _logger.LogInformation("Updating profile for user with ID: {UserId}", userId);

        var result = await _userService.UpdateUserProfileAsync(userId, model);
        if (result)
        {
            return Ok(new { Message = "Profile updated successfully" });
        }

        return BadRequest(new { Message = "Failed to update profile" });
    }
}
