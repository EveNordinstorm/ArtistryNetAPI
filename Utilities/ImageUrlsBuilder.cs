namespace ArtistryNetAPI.Utilities
{
    /// <summary>
    /// Builds the ImageUrls array that goes on PostDto / ProductDto / OriginalPostDto.
    /// Prefers the ordered list of image rows; falls back to the legacy single ImageUrl
    /// column for items created before multi-image support existed.
    /// </summary>
    public static class ImageUrlsBuilder
    {
        public static List<string> Build(
            IEnumerable<(string FileName, int SortOrder)>? images,
            string? legacyImageUrl,
            string pathPrefix,
            Func<string, string> urlContent)
        {
            if (images != null)
            {
                var ordered = images.OrderBy(i => i.SortOrder).Select(i => i.FileName).ToList();
                if (ordered.Count > 0)
                {
                    return ordered.Select(name => urlContent($"~/{pathPrefix}/{name}")).ToList();
                }
            }

            if (string.IsNullOrEmpty(legacyImageUrl))
            {
                return new List<string>();
            }

            return new List<string> { urlContent($"~/{pathPrefix}/{legacyImageUrl}") };
        }
    }
}
