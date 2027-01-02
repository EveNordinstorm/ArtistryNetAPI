using ArtistryNetAPI.Interfaces;
using Stripe.Checkout;

namespace ArtistryNetAPI.Services
{
    public class StripePaymentGateway : IPaymentGateway
    {
        private readonly SessionService _sessions;

        public StripePaymentGateway()
        {
            _sessions = new SessionService();
        }

        public async Task<CheckoutSessionResult> CreateCheckoutSessionAsync(CheckoutSessionRequest request)
        {
            var options = new SessionCreateOptions
            {
                Mode = "payment",
                SuccessUrl = request.SuccessUrl,
                CancelUrl = request.CancelUrl,
                ExpiresAt = request.ExpiresAt,
                Metadata = new Dictionary<string, string>
                {
                    ["orderId"] = request.OrderId.ToString()
                },
                LineItems = request.Items.Select(i => new SessionLineItemOptions
                {
                    Quantity = i.Quantity,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = "gbp",
                        UnitAmount = (long)Math.Round(i.UnitPrice * 100m),
                        ProductData = new SessionLineItemPriceDataProductDataOptions
                        {
                            Name = i.Title
                        }
                    }
                }).ToList()
            };

            var session = await _sessions.CreateAsync(options);
            return new CheckoutSessionResult
            {
                Id = session.Id,
                Url = session.Url
            };
        }

        public async Task ExpireSessionAsync(string sessionId)
        {
            await _sessions.ExpireAsync(sessionId);
        }
    }
}
