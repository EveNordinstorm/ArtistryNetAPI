using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Utilities;
using Microsoft.EntityFrameworkCore;
using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;

[Route("api/[controller]")]
[ApiController]
public class PostsController : ControllerBase
{
    private readonly IPostService _postService;
    private readonly ApplicationDbContext _context;

    public PostsController(IPostService postService, ApplicationDbContext context)
    {
        _postService = postService;
        _context = context;
    }

    [HttpPost]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> CreatePost(
        [FromForm] PostModel model,
        [FromForm(Name = "ImageUrl")] List<IFormFile>? ImageUrl)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userIdFromToken);
        if (user == null)
        {
            return Unauthorized(new { message = "Invalid user" });
        }

        var validationError = ImageUploadValidation.Validate(ImageUrl, requireAtLeastOne: false);
        if (validationError != null)
        {
            return BadRequest(new { message = validationError });
        }

        var post = new Post
        {
            PostDateTime = DateTime.UtcNow,
            Description = model.Description,
            UserId = userIdFromToken,
            UserName = user.UserName,
            ProfilePhoto = user.ProfilePhoto
        };

        await _postService.CreatePostAsync(post, ImageUrl, userIdFromToken);

        string? firstImageUrl = post.ImageUrl == null ? null : Url.Content($"~/images/posts/{post.ImageUrl}");
        var imageUrls = ImageUrlsBuilder.Build(
            post.Images.Select(i => (i.FileName, i.SortOrder)),
            post.ImageUrl,
            "images/posts",
            Url.Content);

        return Ok(new
        {
            Id = post.Id,
            Message = "Post created successfully",
            ImageUrl = firstImageUrl,
            ImageUrls = imageUrls
        });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeletePost(int id)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var result = await _postService.DeletePostAsync(id, userIdFromToken);

        if (result == null)
        {
            return NotFound(new { message = "Post not found." });
        }

        if (!result.Value)
        {
            return Forbid("You are not authorized to delete this post.");
        }

        return Ok(new { message = "Post deleted successfully." });
    }

    [HttpGet]
    public async Task<IActionResult> GetPosts(
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        if (page.HasValue && page.Value < 1)
        {
            return BadRequest(new { message = "page must be 1 or greater." });
        }

        if (pageSize.HasValue && (pageSize.Value < 1 || pageSize.Value > 50))
        {
            return BadRequest(new { message = "pageSize must be between 1 and 50." });
        }

        IQueryable<Post> query = _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            if (trimmed.Length > 0)
            {
                var lowered = trimmed.ToLower();
                query = query.Where(p =>
                    p.Description.ToLower().Contains(lowered) ||
                    (p.User.UserName != null && p.User.UserName.ToLower().Contains(lowered)));
            }
        }

        query = query
            .OrderByDescending(p => p.PostDateTime)
            .ThenByDescending(p => p.Id);

        if (page.HasValue || pageSize.HasValue)
        {
            var effectivePage = page ?? 1;
            var effectivePageSize = pageSize ?? 12;
            query = query.Skip((effectivePage - 1) * effectivePageSize).Take(effectivePageSize);
        }

        var posts = await query.ToListAsync();

        return Ok(posts.Select(MapToDto));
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

        var authorIds = new HashSet<string>(followedIds) { userIdFromToken };

        var posts = await _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => authorIds.Contains(p.UserId))
            .OrderByDescending(p => p.PostDateTime)
            .ThenByDescending(p => p.Id)
            .ToListAsync();

        return Ok(posts.Select(MapToDto));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetPostById(int id)
    {
        var post = await _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (post == null) return NotFound();

        return Ok(MapToDto(post));
    }

    [HttpGet("{id}/counts")]
    public async Task<IActionResult> GetPostCounts(int id)
    {
        var counts = await _postService.GetPostCountsAsync(id);
        if (counts == null)
        {
            return NotFound(new { message = "Post not found." });
        }

        return Ok(counts);
    }

    [HttpGet("user")]
    public async Task<IActionResult> GetUserPosts()
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var posts = await _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => p.UserId == userIdFromToken)
            .ToListAsync();

        return Ok(posts.Select(MapToDto));
    }

    [HttpGet("getPostsByUserName/{username}")]
    public async Task<IActionResult> GetPostsByUserNameAsync(string username)
    {
        var user = await _context.Users.SingleOrDefaultAsync(u => u.UserName == username);
        if (user == null)
        {
            return NotFound(new { message = "User not found." });
        }

        var posts = await _context.Posts
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => p.UserId == user.Id)
            .ToListAsync();

        return Ok(posts.Select(MapToDto));
    }

    private PostDto MapToDto(Post post) => new()
    {
        Id = post.Id,
        UserName = post.User?.UserName,
        ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(post.User?.ProfilePhoto)}"),
        PostDateTime = post.PostDateTime,
        Description = post.Description,
        ImageUrl = string.IsNullOrEmpty(post.ImageUrl) ? null : Url.Content($"~/images/posts/{post.ImageUrl}"),
        ImageUrls = ImageUrlsBuilder.Build(
            post.Images?.Select(i => (i.FileName, i.SortOrder)),
            post.ImageUrl,
            "images/posts",
            Url.Content),
        UserId = post.UserId
    };
}
