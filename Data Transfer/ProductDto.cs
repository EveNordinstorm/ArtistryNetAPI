namespace ArtistryNetAPI.Dto
{
    public class ProductDto
    {
        public int Id { get; set; }
        public string UserName { get; set; }
        public string ProfilePhoto { get; set; }
        public string Title { get; set; }
        public decimal Price { get; set; }
        public string Category { get; set; } = "Other";
        public string ImageUrl { get; set; }
        public List<string> ImageUrls { get; set; } = new();
        public string UserId { get; set; }
    }
}
