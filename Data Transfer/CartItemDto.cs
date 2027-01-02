namespace ArtistryNetAPI.Dto
{
    public class CartItemDto
    {
        public int ProductId { get; set; }
        public int Quantity { get; set; }
        public ProductDto Product { get; set; } = new();
    }
}
