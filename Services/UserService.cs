using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Interfaces;
using Microsoft.AspNetCore.Identity;
using ArtistryNetAPI.Data;
using Microsoft.EntityFrameworkCore;
using ArtistryNetAPI.Dto;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Mvc;

namespace ArtistryNetAPI.Services
{
    public class UserService : IUserService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IFileStorage _fileStorage;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<UserService> _logger;

        public UserService(
            UserManager<ApplicationUser> userManager,
            IFileStorage fileStorage,
            ApplicationDbContext context,
            ILogger<UserService> logger)
        {
            _userManager = userManager;
            _fileStorage = fileStorage;
            _context = context;
            _logger = logger;
        }

        public async Task<IActionResult> RegisterUserAsync(RegisterModel model)
        {
            if (await _userManager.FindByNameAsync(model.UserName) != null)
            {
                return new ObjectResult("UserName already exists.") { StatusCode = StatusCodes.Status400BadRequest };
            }

            string profilePhotoPath = string.Empty;

            if (model.ProfilePhoto != null)
            {
                _logger.LogInformation("Uploading profile photo for user: {UserName}", model.UserName);
                profilePhotoPath = await _fileStorage.SaveAsync(model.ProfilePhoto, "images/profiles");
            }

            var user = new ApplicationUser
            {
                UserName = model.UserName,
                Email = model.Email,
                ProfilePhoto = profilePhotoPath,
                Bio = model.Bio
            };

            var result = await _userManager.CreateAsync(user, model.Password);

            if (result.Succeeded)
            {
                _logger.LogInformation("New user registered: {UserName}", model.UserName);
                return new ObjectResult("User registered successfully.") { StatusCode = StatusCodes.Status200OK };
            }

            return new ObjectResult($"User registration failed: {string.Join(", ", result.Errors.Select(e => e.Description))}") { StatusCode = StatusCodes.Status400BadRequest };
        }

        public async Task<bool> UpdateUserProfileAsync(string userId, UpdateProfileDto model)
        {
            _logger.LogInformation("Updating profile for user with ID: {UserId}", userId);

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                _logger.LogWarning("User not found for profile update: {UserId}", userId);
                return false;
            }

            if (model.ProfilePhoto != null)
            {
                _logger.LogInformation("Uploading new profile photo for user: {UserId}", userId);
                user.ProfilePhoto = await _fileStorage.SaveAsync(model.ProfilePhoto, "images/profiles");
            }

            if (model.BannerPhoto != null)
            {
                _logger.LogInformation("Uploading new banner photo for user: {UserId}", userId);
                user.BannerPhoto = await _fileStorage.SaveAsync(model.BannerPhoto, "images/banners");
            }
            else
            {
                user.BannerPhoto = null;
            }

            if (!string.IsNullOrWhiteSpace(model.Bio))
            {
                user.Bio = model.Bio;
            }

            var updateResult = await _userManager.UpdateAsync(user);

            if (updateResult.Succeeded)
            {
                _logger.LogInformation("Profile update successful for user: {UserId}", userId);
            }
            else
            {
                _logger.LogWarning("Profile update failed for user: {UserId}. Errors: {Errors}",
                    userId, string.Join(", ", updateResult.Errors.Select(e => e.Description)));
            }

            return updateResult.Succeeded;
        }

        public async Task<ApplicationUser?> FindByUserNameAsync(string username)
        {
            return await _userManager.FindByNameAsync(username);
        }

        public async Task<ApplicationUser?> FindByIdAsync(string id)
        {
            return await _userManager.FindByIdAsync(id);
        }

        public async Task<bool> CheckPasswordAsync(ApplicationUser user, string password)
        {
            return await _userManager.CheckPasswordAsync(user, password);
        }

        public async Task<(int followingCount, int followersCount)> GetFollowerCountsAsync(string username)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserName == username);
            if (user == null)
            {
                throw new ArgumentException("User not found");
            }

            var followingCount = await _context.Followers.CountAsync(f => f.FollowerID == user.Id);
            var followersCount = await _context.Followers.CountAsync(f => f.FollowedID == user.Id);

            return (followingCount, followersCount);
        }
    }
}
