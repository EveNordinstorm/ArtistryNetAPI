namespace ArtistryNetAPI.Interfaces
{
    public class CheckoutLineItem
    {
        public string Title { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
    }

    public class CheckoutSessionRequest
    {
        public int OrderId { get; set; }
        public string SuccessUrl { get; set; } = string.Empty;
        public string CancelUrl { get; set; } = string.Empty;
        public DateTime ExpiresAt { get; set; }
        public List<CheckoutLineItem> Items { get; set; } = new();
    }

    public class CheckoutSessionResult
    {
        public string Id { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
    }

    public interface IPaymentGateway
    {
        Task<CheckoutSessionResult> CreateCheckoutSessionAsync(CheckoutSessionRequest request);
        Task ExpireSessionAsync(string sessionId);
    }
}
