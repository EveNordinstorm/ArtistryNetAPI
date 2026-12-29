using ArtistryNetAPI.Data;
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

        public async Task<Post> GetPostByIdAsync(int id)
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

        public async Task CreatePostAsync(Post post, IFormFile image, string userId)
        {
            if (image != null)
            {
                post.ImageUrl = await _fileStorage.SaveAsync(image, "images/posts");
            }

            post.UserId = userId;
            _context.Posts.Add(post);
            await _context.SaveChangesAsync();
        }

        public async Task UpdatePostAsync(Post post)
        {
            try
            {
                _context.Posts.Update(post);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating post: {ex.Message}");
                throw;
            }
        }

        public async Task<bool?> DeletePostAsync(int postId, string userId)
        {
            var post = await _context.Posts
                .Include(p => p.Likes)
                .Include(p => p.Comments)
                .Include(p => p.Saves)
                .Include(p => p.Shares)
                .SingleOrDefaultAsync(p => p.Id == postId);

            if (post == null)
            {
                return null; // Post not found
            }

            if (post.UserId != userId)
            {
                return false; // Not authorized
            }

            _context.Posts.Remove(post);
            await _context.SaveChangesAsync();

            return true; // Successfully deleted
        }

    }
}
