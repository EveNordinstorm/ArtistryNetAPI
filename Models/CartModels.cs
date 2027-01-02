namespace ArtistryNetAPI.Models
{
    public class AddCartItemModel
    {
        public int ProductId { get; set; }
        public int? Quantity { get; set; }
    }

    public class UpdateCartItemModel
    {
        public int Quantity { get; set; }
    }
}
