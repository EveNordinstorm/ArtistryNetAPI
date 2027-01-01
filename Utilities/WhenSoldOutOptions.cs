namespace ArtistryNetAPI.Utilities
{
    public static class WhenSoldOutOptions
    {
        public static readonly IReadOnlyList<string> All = new[]
        {
            "Hide",
            "BackSoon",
            "PreOrder"
        };

        public static readonly string InvalidMessage =
            "WhenSoldOut must be one of: " + string.Join(", ", All);

        public static bool IsValid(string? value) =>
            value != null && All.Contains(value);
    }
}
