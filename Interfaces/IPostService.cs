using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;
using Microsoft.AspNetCore.Http;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ArtistryNetAPI.Interfaces
{
    public interface IPostService
    {
        Task<IEnumerable<Post>> GetAllPostsAsync();
        Task<Post?> GetPostByIdAsync(int id);
        Task<IEnumerable<Post>> GetPostsByUserNameAsync(string username);
        Task CreatePostAsync(Post post, IReadOnlyList<IFormFile>? images, string userId);
        Task UpdatePostAsync(Post post);
        Task<bool?> DeletePostAsync(int postId, string userId);
        Task<PostCountsDto?> GetPostCountsAsync(int postId);
    }
}
