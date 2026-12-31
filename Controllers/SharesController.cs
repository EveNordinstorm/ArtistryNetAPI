using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Utilities;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Services;
using ArtistryNetAPI.Dto;
using Microsoft.Extensions.Hosting;
using Microsoft.EntityFrameworkCore;
using ArtistryNetAPI.Data;

[Route("api/[controller]")]
[ApiController]
public class SharesController : ControllerBase
{
    private readonly IShareService _shareService;
    private readonly ApplicationDbContext _context;

    public SharesController(IShareService shareService, ApplicationDbContext context)
    {
        _shareService = shareService;
        _context = context;
    }

    [HttpPost]
    public async Task<IActionResult> AddShare([FromBody] ShareModel model)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var user = await _context.Users.FindAsync(userIdFromToken);
        if (user == null)
        {
            return NotFound(new { message = "User not found." });
        }

        var share = new Share
        {
            PostId = model.PostId,
            UserId = userIdFromToken,
            ShareDateTime = DateTime.UtcNow
        };

        await _shareService.AddShareAsync(share);

        return Ok(new { id = share.Id, message = "Share added successfully" });
    }

    [HttpGet("post/{postId}")]
    public async Task<IActionResult> GetSharesForPost(int postId)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var shares = await _shareService.GetSharesForPostAsync(postId);
        var isSharedByUser = shares.Any(share => share.UserId == userIdFromToken);

        return Ok(new { isSharedByUser });
    }

    [HttpGet("share-status/{postId}")]
    public async Task<IActionResult> CheckShareStatusAsync(int postId)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var isShared = await _shareService.HasUserSharedPostAsync(userIdFromToken, postId);
        return Ok(new { isSharedByUser = isShared });
    }

    [HttpDelete("{postId}")]
    public async Task<IActionResult> RemoveShare(int postId)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (string.IsNullOrEmpty(userIdFromToken))
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        await _shareService.RemoveShareAsync(postId, userIdFromToken);

        return Ok(new { message = "Share removed successfully" });
    }

    [HttpGet]
    public async Task<IActionResult> GetAllShares()
    {
        var shares = await _context.Shares
            .Include(s => s.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .ToListAsync();

        return Ok(shares.Select(MapToDto));
    }

    [HttpGet("feed")]
    public async Task<IActionResult> GetFeed()
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var followedIds = await _context.Followers
            .Where(f => f.FollowerID == userIdFromToken)
            .Select(f => f.FollowedID)
            .ToListAsync();

        var sharerIds = new HashSet<string>(followedIds) { userIdFromToken };

        var shares = await _context.Shares
            .Include(s => s.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .Where(s => sharerIds.Contains(s.UserId))
            .OrderByDescending(s => s.ShareDateTime)
            .ThenByDescending(s => s.Id)
            .ToListAsync();

        return Ok(shares.Select(MapToDto));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetShareByIdAsync(int id)
    {
        var share = await _context.Shares
            .Include(s => s.Post).ThenInclude(p => p.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (share == null) return NotFound();

        return Ok(MapToDto(share));
    }

    [HttpGet("user")]
    public async Task<IActionResult> GetSharesByUser()
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (string.IsNullOrEmpty(userIdFromToken))
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var shares = await _context.Shares
            .Include(s => s.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .Where(s => s.UserId == userIdFromToken)
            .ToListAsync();

        return Ok(shares.Select(MapToDto));
    }

    [HttpGet("getSharesByUserName/{username}")]
    public async Task<IActionResult> GetSharesByUserNameAsync(string username)
    {
        var user = await _context.Users.SingleOrDefaultAsync(u => u.UserName == username);
        if (user == null)
        {
            return NotFound(new { message = "User not found." });
        }

        var shares = await _context.Shares
            .Include(s => s.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .Where(s => s.UserId == user.Id)
            .ToListAsync();

        return Ok(shares.Select(MapToDto));
    }

    private SharesDto MapToDto(Share share) => new()
    {
        Id = share.Id,
        PostId = share.PostId,
        ShareDateTime = share.ShareDateTime,
        Sharer = new SharerDto
        {
            UserName = share.User?.UserName,
            ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(share.User?.ProfilePhoto)}"),
            UserId = share.UserId
        },
        OriginalPost = new OriginalPostDto
        {
            Id = share.Post.Id,
            Description = share.Post.Description,
            ImageUrl = string.IsNullOrEmpty(share.Post.ImageUrl)
                ? null
                : Url.Content($"~/images/posts/{Path.GetFileName(share.Post.ImageUrl)}"),
            ImageUrls = ImageUrlsBuilder.Build(
                share.Post.Images?.Select(i => (i.FileName, i.SortOrder)),
                share.Post.ImageUrl,
                "images/posts",
                Url.Content),
            PostDateTime = share.Post.PostDateTime,
            UserName = share.Post.UserName,
            ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(share.Post.ProfilePhoto)}"),
            UserId = share.Post.UserId
        }
    };
}
