using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;

namespace ArtistryNetAPI.Utilities
{
    public static class PostMapper
    {
        public static PostDto ToDto(Post post, Func<string, string> urlContent) => new()
        {
            Id = post.Id,
            UserName = post.User?.UserName,
            ProfilePhoto = urlContent($"~/images/profiles/{Path.GetFileName(post.User?.ProfilePhoto)}"),
            PostDateTime = post.PostDateTime,
            Description = post.Description,
            ImageUrl = string.IsNullOrEmpty(post.ImageUrl) ? null : urlContent($"~/images/posts/{post.ImageUrl}"),
            ImageUrls = ImageUrlsBuilder.Build(
                post.Images?.Select(i => (i.FileName, i.SortOrder)),
                post.ImageUrl,
                "images/posts",
                urlContent),
            UserId = post.UserId
        };
    }
}
