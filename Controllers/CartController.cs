using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArtistryNetAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CartController : ControllerBase
    {
        private const int MaxPreOrderPerItem = 99;

        private readonly ApplicationDbContext _context;

        public CartController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetCart()
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }
            return Ok(await LoadCartDtoAsync(userId));
        }

        [HttpPost("items")]
        public async Task<IActionResult> AddItem([FromBody] AddCartItemModel model)
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var quantityToAdd = model.Quantity ?? 1;
            if (quantityToAdd < 1)
            {
                return BadRequest(new { message = "Quantity must be 1 or greater." });
            }

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == model.ProductId);
            if (product == null || IsHidden(product))
            {
                return NotFound(new { message = "Product not found." });
            }

            if (product.UserId == userId)
            {
                return BadRequest(new { message = "You can't buy your own product." });
            }

            var existing = await _context.CartItems.FirstOrDefaultAsync(
                c => c.UserId == userId && c.ProductId == product.Id);
            var newQuantity = (existing?.Quantity ?? 0) + quantityToAdd;

            var availabilityError = CheckAvailability(product, newQuantity);
            if (availabilityError != null)
            {
                return BadRequest(new { message = availabilityError });
            }

            if (existing == null)
            {
                _context.CartItems.Add(new CartItem
                {
                    UserId = userId,
                    ProductId = product.Id,
                    Quantity = newQuantity,
                    AddedAt = DateTime.UtcNow
                });
            }
            else
            {
                existing.Quantity = newQuantity;
            }

            await _context.SaveChangesAsync();
            return Ok(await LoadCartDtoAsync(userId));
        }

        [HttpPut("items/{productId:int}")]
        public async Task<IActionResult> SetItem(int productId, [FromBody] UpdateCartItemModel model)
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            if (model.Quantity < 1)
            {
                return BadRequest(new { message = "Quantity must be 1 or greater." });
            }

            var item = await _context.CartItems.FirstOrDefaultAsync(
                c => c.UserId == userId && c.ProductId == productId);
            if (item == null)
            {
                return NotFound(new { message = "Cart item not found." });
            }

            var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == productId);
            if (product == null || IsHidden(product))
            {
                return NotFound(new { message = "Product not found." });
            }

            if (product.UserId == userId)
            {
                return BadRequest(new { message = "You can't buy your own product." });
            }

            var availabilityError = CheckAvailability(product, model.Quantity);
            if (availabilityError != null)
            {
                return BadRequest(new { message = availabilityError });
            }

            item.Quantity = model.Quantity;
            await _context.SaveChangesAsync();
            return Ok(await LoadCartDtoAsync(userId));
        }

        [HttpDelete("items/{productId:int}")]
        public async Task<IActionResult> RemoveItem(int productId)
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var item = await _context.CartItems.FirstOrDefaultAsync(
                c => c.UserId == userId && c.ProductId == productId);
            if (item != null)
            {
                _context.CartItems.Remove(item);
                await _context.SaveChangesAsync();
            }
            return Ok(await LoadCartDtoAsync(userId));
        }

        private static bool IsHidden(Product product) =>
            !product.IsListed || (product.Quantity == 0 && product.WhenSoldOut == "Hide");

        private static string? CheckAvailability(Product product, int desiredQuantity)
        {
            if (product.Quantity == 0 && product.WhenSoldOut == "BackSoon")
            {
                return "This product is unavailable.";
            }

            if (product.Quantity == 0 && product.WhenSoldOut == "PreOrder")
            {
                if (desiredQuantity > MaxPreOrderPerItem)
                {
                    return "You can pre-order up to 99.";
                }
                return null;
            }

            if (desiredQuantity > product.Quantity)
            {
                return $"Only {product.Quantity} available.";
            }

            return null;
        }

        private async Task<List<CartItemDto>> LoadCartDtoAsync(string userId)
        {
            var items = await _context.CartItems
                .Include(c => c.Product).ThenInclude(p => p.User)
                .Include(c => c.Product).ThenInclude(p => p.Images)
                .Where(c => c.UserId == userId)
                .OrderBy(c => c.AddedAt)
                .ThenBy(c => c.Id)
                .ToListAsync();

            return items.Select(c => new CartItemDto
            {
                ProductId = c.ProductId,
                Quantity = c.Quantity,
                Product = ProductMapper.ToDto(c.Product, Url.Content)
            }).ToList();
        }
    }
}
