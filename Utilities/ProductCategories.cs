namespace ArtistryNetAPI.Utilities
{
    public static class ProductCategories
    {
        public static readonly IReadOnlyList<string> All = new[]
        {
            "Painting",
            "Photography",
            "Illustration",
            "Printmaking",
            "Sculpture",
            "Ceramics",
            "Textiles",
            "Digital",
            "Jewellery",
            "Books",
            "Magazines",
            "Music",
            "Other"
        };

        public static readonly string InvalidCategoryMessage =
            "Category must be one of: " + string.Join(", ", All);

        public static string? TryGetCanonical(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return null;
            }

            var trimmed = input.Trim();
            foreach (var canonical in All)
            {
                if (string.Equals(canonical, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return canonical;
                }
            }

            return null;
        }
    }
}
