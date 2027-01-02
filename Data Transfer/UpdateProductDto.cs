namespace ArtistryNetAPI.Dto
{
    public class UpdateProductDto
    {
        public string? Title { get; set; }
        public string? Category { get; set; }
        public decimal? Price { get; set; }
        public int? Quantity { get; set; }
        public string? WhenSoldOut { get; set; }
        public bool? IsListed { get; set; }
    }
}
