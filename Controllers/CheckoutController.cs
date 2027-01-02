using ArtistryNetAPI.Data;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArtistryNetAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CheckoutController : ControllerBase
    {
        private const int MaxPreOrderPerItem = 99;
        private const decimal StripeMinGbp = 0.30m;

        private readonly ApplicationDbContext _context;
        private readonly IPaymentGateway _paymentGateway;
        private readonly string _frontendBaseUrl;

        public CheckoutController(
            ApplicationDbContext context,
            IPaymentGateway paymentGateway,
            IConfiguration configuration)
        {
            _context = context;
            _paymentGateway = paymentGateway;
            _frontendBaseUrl = configuration["Frontend:BaseUrl"] ?? "http://localhost:5173";
        }

        [HttpPost]
        public async Task<IActionResult> Checkout()
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var cartItems = await _context.CartItems
                .AsNoTracking()
                .Include(c => c.Product)
                .Where(c => c.UserId == userId)
                .OrderBy(c => c.AddedAt)
                .ThenBy(c => c.Id)
                .ToListAsync();

            if (cartItems.Count == 0)
            {
                return BadRequest(new { message = "Your cart is empty." });
            }

            foreach (var ci in cartItems)
            {
                var err = ValidateCartItem(ci, userId);
                if (err != null) return BadRequest(new { message = err });
            }

            var total = cartItems.Sum(ci => ci.Product!.Price * ci.Quantity);
            if (total < StripeMinGbp)
            {
                return BadRequest(new { message = $"Order total must be at least £{StripeMinGbp:0.00}." });
            }

            var order = new Order
            {
                BuyerId = userId,
                Status = "Pending",
                Total = total,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var ci in cartItems)
            {
                var p = ci.Product!;
                order.Items.Add(new OrderItem
                {
                    ProductId = p.Id,
                    SellerId = p.UserId,
                    SellerUserName = p.UserName ?? string.Empty,
                    Title = p.Title,
                    ImageUrl = p.ImageUrl ?? string.Empty,
                    UnitPrice = p.Price,
                    Quantity = ci.Quantity,
                    IsPreOrder = IsPreOrder(p)
                });
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            _context.Orders.Add(order);
            await _context.SaveChangesAsync();

            foreach (var ci in cartItems)
            {
                var p = ci.Product!;
                if (IsPreOrder(p)) continue;

                var affected = await TryDecrementStockAsync(p.Id, ci.Quantity);
                if (affected == 0)
                {
                    await tx.RollbackAsync();
                    var currentQty = (await _context.Products.AsNoTracking()
                        .FirstOrDefaultAsync(pp => pp.Id == p.Id))?.Quantity ?? 0;
                    return BadRequest(new { message = $"Only {currentQty} of \"{p.Title}\" is available." });
                }
            }

            await tx.CommitAsync();

            try
            {
                var result = await _paymentGateway.CreateCheckoutSessionAsync(new CheckoutSessionRequest
                {
                    OrderId = order.Id,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(30),
                    SuccessUrl = $"{_frontendBaseUrl}/checkout/success?order={order.Id}",
                    CancelUrl = $"{_frontendBaseUrl}/checkout/cancelled?order={order.Id}",
                    Items = order.Items.Select(i => new CheckoutLineItem
                    {
                        Title = i.Title,
                        UnitPrice = i.UnitPrice,
                        Quantity = i.Quantity
                    }).ToList()
                });

                order.StripeSessionId = result.Id;
                await _context.SaveChangesAsync();
                return Ok(new { orderId = order.Id, url = result.Url });
            }
            catch
            {
                await ReleaseOrderAsync(_context, order.Id);
                return StatusCode(502, new { message = "Payment gateway error." });
            }
        }

        [HttpPost("{orderId:int}/cancel")]
        public async Task<IActionResult> CancelOrder(int orderId)
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null || order.BuyerId != userId)
            {
                return NotFound(new { message = "Order not found." });
            }

            if (order.Status != "Pending")
            {
                return Ok();
            }

            if (!string.IsNullOrEmpty(order.StripeSessionId))
            {
                try
                {
                    await _paymentGateway.ExpireSessionAsync(order.StripeSessionId);
                }
                catch
                {
                    return Ok();
                }
            }

            await ReleaseOrderAsync(_context, order.Id);
            return Ok();
        }

        private static bool IsPreOrder(Product p) =>
            p.Quantity == 0 && p.WhenSoldOut == "PreOrder";

        private static string? ValidateCartItem(CartItem ci, string userId)
        {
            var p = ci.Product;
            var title = p?.Title ?? "product";

            if (p == null || !p.IsListed || (p.Quantity == 0 && p.WhenSoldOut == "Hide"))
            {
                return $"\"{title}\" is not available.";
            }
            if (p.UserId == userId)
            {
                return $"You can't buy your own product \"{title}\".";
            }
            if (p.Quantity == 0 && p.WhenSoldOut == "BackSoon")
            {
                return $"\"{title}\" is unavailable.";
            }
            if (IsPreOrder(p))
            {
                if (ci.Quantity > MaxPreOrderPerItem)
                {
                    return $"You can pre-order up to {MaxPreOrderPerItem} of \"{title}\".";
                }
                return null;
            }
            if (ci.Quantity > p.Quantity)
            {
                return $"Only {p.Quantity} of \"{title}\" is available.";
            }
            return null;
        }

        private async Task<int> TryDecrementStockAsync(int productId, int quantity)
        {
            if (_context.Database.IsRelational())
            {
                return await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE Products SET Quantity = Quantity - {quantity} WHERE Id = {productId} AND Quantity >= {quantity}");
            }
            var p = await _context.Products.FirstOrDefaultAsync(pp => pp.Id == productId);
            if (p == null || p.Quantity < quantity) return 0;
            p.Quantity -= quantity;
            await _context.SaveChangesAsync();
            return 1;
        }

        internal static async Task ReleaseOrderAsync(ApplicationDbContext context, int orderId)
        {
            var order = await context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == orderId);
            if (order == null || order.Status != "Pending") return;

            order.Status = "Cancelled";
            foreach (var item in order.Items)
            {
                if (item.IsPreOrder || !item.ProductId.HasValue) continue;
                var p = await context.Products.FirstOrDefaultAsync(pp => pp.Id == item.ProductId.Value);
                if (p != null) p.Quantity += item.Quantity;
            }

            await context.SaveChangesAsync();
        }
    }
}
