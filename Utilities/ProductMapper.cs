using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;

namespace ArtistryNetAPI.Utilities
{
    public static class ProductMapper
    {
        public static ProductDto ToDto(Product product, Func<string, string> urlContent) => new()
        {
            Id = product.Id,
            UserName = product.User?.UserName,
            ProfilePhoto = urlContent($"~/images/profiles/{Path.GetFileName(product.User?.ProfilePhoto)}"),
            Title = product.Title,
            Price = product.Price,
            Category = product.Category,
            Quantity = product.Quantity,
            WhenSoldOut = product.WhenSoldOut,
            IsListed = product.IsListed,
            ImageUrl = string.IsNullOrEmpty(product.ImageUrl) ? null : urlContent($"~/images/products/{product.ImageUrl}"),
            ImageUrls = ImageUrlsBuilder.Build(
                product.Images?.Select(i => (i.FileName, i.SortOrder)),
                product.ImageUrl,
                "images/products",
                urlContent),
            UserId = product.UserId
        };
    }
}
