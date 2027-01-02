using ArtistryNetAPI.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace ArtistryNetAPI.Controllers
{
    [Route("api/stripe")]
    [ApiController]
    public class StripeWebhookController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly string _webhookSecret;

        public StripeWebhookController(ApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            _webhookSecret = configuration["Stripe:WebhookSecret"] ?? string.Empty;
        }

        [HttpPost("webhook")]
        [AllowAnonymous]
        public async Task<IActionResult> Webhook()
        {
            using var reader = new StreamReader(Request.Body);
            var json = await reader.ReadToEndAsync();
            var signature = Request.Headers["Stripe-Signature"].ToString();

            Event stripeEvent;
            try
            {
                stripeEvent = EventUtility.ConstructEvent(
                    json,
                    signature,
                    _webhookSecret,
                    throwOnApiVersionMismatch: false);
            }
            catch (StripeException)
            {
                return BadRequest();
            }

            switch (stripeEvent.Type)
            {
                case "checkout.session.completed":
                    await HandleCompletedAsync(stripeEvent);
                    break;
                case "checkout.session.expired":
                    await HandleExpiredAsync(stripeEvent);
                    break;
            }

            return Ok();
        }

        private async Task HandleCompletedAsync(Event stripeEvent)
        {
            if (stripeEvent.Data.Object is not Session session) return;
            if (session.PaymentStatus != "paid") return;
            if (!TryGetOrderId(session, out var orderId)) return;

            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null || order.Status != "Pending") return;

            order.Status = "Paid";
            order.PaidAt = DateTime.UtcNow;

            var productIds = order.Items
                .Where(i => i.ProductId.HasValue)
                .Select(i => i.ProductId!.Value)
                .ToList();

            if (productIds.Count > 0)
            {
                var toRemove = await _context.CartItems
                    .Where(c => c.UserId == order.BuyerId && productIds.Contains(c.ProductId))
                    .ToListAsync();
                _context.CartItems.RemoveRange(toRemove);
            }

            await _context.SaveChangesAsync();
        }

        private async Task HandleExpiredAsync(Event stripeEvent)
        {
            if (stripeEvent.Data.Object is not Session session) return;
            if (!TryGetOrderId(session, out var orderId)) return;

            await CheckoutController.ReleaseOrderAsync(_context, orderId);
        }

        private static bool TryGetOrderId(Session session, out int orderId)
        {
            orderId = 0;
            return session.Metadata != null
                && session.Metadata.TryGetValue("orderId", out var s)
                && int.TryParse(s, out orderId);
        }
    }
}
