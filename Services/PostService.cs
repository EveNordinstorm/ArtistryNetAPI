using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ArtistryNetAPI.Services
{
    public class PostService : IPostService
    {
        private readonly ApplicationDbContext _context;
        private readonly IFileStorage _fileStorage;

        public PostService(ApplicationDbContext context, IFileStorage fileStorage)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _fileStorage = fileStorage ?? throw new ArgumentNullException(nameof(fileStorage));
        }

        public async Task<IEnumerable<Post>> GetAllPostsAsync()
        {
            return await _context.Posts
                .Include(p => p.User)
                .ToListAsync();
        }

        public async Task<Post?> GetPostByIdAsync(int id)
        {
            return await _context.Posts
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<IEnumerable<Post>> GetPostsByUserNameAsync(string username)
        {
            return await _context.Posts
                .Include(p => p.User)
                .Where(p => p.User.UserName == username)
                .ToListAsync();
        }

        public async Task CreatePostAsync(Post post, IReadOnlyList<IFormFile>? images, string userId)
        {
            post.UserId = userId;

            if (images != null && images.Count > 0)
            {
                for (var i = 0; i < images.Count; i++)
                {
                    var fileName = await _fileStorage.SaveAsync(images[i], "images/posts");
                    post.Images.Add(new PostImage { FileName = fileName, SortOrder = i });
                    if (i == 0)
                    {
                        post.ImageUrl = fileName;
                    }
                }
            }

            _context.Posts.Add(post);
            await _context.SaveChangesAsync();
        }

        public async Task UpdatePostAsync(Post post)
        {
            _context.Posts.Update(post);
            await _context.SaveChangesAsync();
        }

        public async Task<PostCountsDto?> GetPostCountsAsync(int postId)
        {
            var exists = await _context.Posts.AnyAsync(p => p.Id == postId);
            if (!exists)
            {
                return null;
            }

            var likes = await _context.Likes
                .Where(l => l.PostId == postId)
                .Select(l => l.UserId)
                .Distinct()
                .CountAsync();

            var shares = await _context.Shares
                .Where(s => s.PostId == postId)
                .Select(s => s.UserId)
                .Distinct()
                .CountAsync();

            var saves = await _context.Saves
                .Where(s => s.PostId == postId)
                .Select(s => s.UserId)
                .Distinct()
                .CountAsync();

            return new PostCountsDto { Likes = likes, Shares = shares, Saves = saves };
        }

        public async Task<bool?> DeletePostAsync(int postId, string userId)
        {
            var post = await _context.Posts.SingleOrDefaultAsync(p => p.Id == postId);

            if (post == null)
            {
                return null;
            }

            if (post.UserId != userId)
            {
                return false;
            }

            _context.Posts.Remove(post);
            await _context.SaveChangesAsync();
            return true;
        }

    }
}
