using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[Route("api/[controller]")]
[ApiController]
public class FeedController : ControllerBase
{
    private readonly ApplicationDbContext _context;

    public FeedController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> GetFeed(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12)
    {
        var userId = JwtHelper.GetUserIdFromToken(HttpContext);
        if (userId == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 1;
        else if (pageSize > 50) pageSize = 50;

        var followedIds = await _context.Followers
            .Where(f => f.FollowerID == userId)
            .Select(f => f.FollowedID)
            .ToListAsync();

        var authorIds = new HashSet<string>(followedIds) { userId };

        var posts = await _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => authorIds.Contains(p.UserId))
            .ToListAsync();

        var shares = await _context.Shares
            .Include(s => s.User)
            .Include(s => s.Post).ThenInclude(p => p.Images)
            .Where(s => authorIds.Contains(s.UserId))
            .ToListAsync();

        var postEntries = posts.Select(p => (
            Type: "post",
            SortDate: p.PostDateTime,
            SortId: p.Id,
            Post: (Post?)p,
            Share: (Share?)null));

        var shareEntries = shares.Select(s => (
            Type: "share",
            SortDate: s.ShareDateTime,
            SortId: s.Id,
            Post: (Post?)null,
            Share: (Share?)s));

        var combined = postEntries.Concat(shareEntries)
            .OrderByDescending(x => x.SortDate)
            .ThenByDescending(x => x.SortId)
            .ToList();

        Response.Headers["X-Total-Count"] = combined.Count.ToString();

        var items = combined
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new FeedItemDto
            {
                Type = x.Type,
                Post = x.Post != null ? PostMapper.ToDto(x.Post, Url.Content) : null,
                Share = x.Share != null ? ShareMapper.ToDto(x.Share, Url.Content) : null
            })
            .ToList();

        return Ok(items);
    }
}
