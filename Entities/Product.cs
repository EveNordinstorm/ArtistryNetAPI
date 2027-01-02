namespace ArtistryNetAPI.Entities
{
    public class Product
    {
        public int Id { get; set; }

        public string UserId { get; set; } = string.Empty;

        public string UserName { get; set; } = string.Empty;

        public string ProfilePhoto { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string ImageUrl { get; set; } = string.Empty;

        public decimal Price { get; set; }

        public string Category { get; set; } = "Other";

        public int Quantity { get; set; } = 1;

        public string WhenSoldOut { get; set; } = "Hide";

        public bool IsListed { get; set; } = true;

        public ApplicationUser User { get; set; } = null!;
        public ICollection<ProductImage> Images { get; set; } = new List<ProductImage>();
    }
}
