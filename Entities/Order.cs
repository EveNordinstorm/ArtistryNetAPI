namespace ArtistryNetAPI.Entities
{
    public class Order
    {
        public int Id { get; set; }

        public string BuyerId { get; set; } = string.Empty;

        public string Status { get; set; } = "Pending";

        public decimal Total { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? PaidAt { get; set; }

        public string? StripeSessionId { get; set; }

        public ApplicationUser Buyer { get; set; } = null!;
        public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
    }
}
