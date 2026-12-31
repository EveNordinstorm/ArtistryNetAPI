using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;

namespace ArtistryNetAPI.Utilities
{
    public static class ShareMapper
    {
        public static SharesDto ToDto(Share share, Func<string, string> urlContent) => new()
        {
            Id = share.Id,
            PostId = share.PostId,
            ShareDateTime = share.ShareDateTime,
            Sharer = new SharerDto
            {
                UserName = share.User?.UserName,
                ProfilePhoto = urlContent($"~/images/profiles/{Path.GetFileName(share.User?.ProfilePhoto)}"),
                UserId = share.UserId
            },
            OriginalPost = new OriginalPostDto
            {
                Id = share.Post.Id,
                Description = share.Post.Description,
                ImageUrl = string.IsNullOrEmpty(share.Post.ImageUrl)
                    ? null
                    : urlContent($"~/images/posts/{Path.GetFileName(share.Post.ImageUrl)}"),
                ImageUrls = ImageUrlsBuilder.Build(
                    share.Post.Images?.Select(i => (i.FileName, i.SortOrder)),
                    share.Post.ImageUrl,
                    "images/posts",
                    urlContent),
                PostDateTime = share.Post.PostDateTime,
                UserName = share.Post.UserName,
                ProfilePhoto = urlContent($"~/images/profiles/{Path.GetFileName(share.Post.ProfilePhoto)}"),
                UserId = share.Post.UserId
            }
        };
    }
}
