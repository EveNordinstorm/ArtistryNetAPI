using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Utilities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ArtistryNetAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class OrdersController : ControllerBase
    {
        private readonly ApplicationDbContext _context;

        public OrdersController(ApplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetMyOrders()
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var orders = await _context.Orders
                .Include(o => o.Items)
                .Where(o => o.BuyerId == userId && o.Status == "Paid")
                .OrderByDescending(o => o.PaidAt)
                .ThenByDescending(o => o.Id)
                .ToListAsync();

            return Ok(orders.Select(ToDto));
        }

        [HttpGet("sales")]
        public async Task<IActionResult> GetSales()
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var items = await _context.OrderItems
                .Include(i => i.Order).ThenInclude(o => o.Buyer)
                .Where(i => i.SellerId == userId && i.Order.Status == "Paid")
                .OrderByDescending(i => i.Order.PaidAt)
                .ThenByDescending(i => i.Id)
                .ToListAsync();

            return Ok(items.Select(i => new SaleItemDto
            {
                OrderId = i.OrderId,
                PaidAt = i.Order.PaidAt,
                BuyerUserName = i.Order.Buyer?.UserName ?? string.Empty,
                Title = i.Title,
                ImageUrl = i.ImageUrl,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                IsPreOrder = i.IsPreOrder
            }));
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetOrder(int id)
        {
            var userId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (userId == null)
            {
                return Unauthorized(new { message = "Invalid token" });
            }

            var order = await _context.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.Id == id);
            if (order == null || order.BuyerId != userId)
            {
                return NotFound(new { message = "Order not found." });
            }

            return Ok(ToDto(order));
        }

        private static OrderDto ToDto(Order o) => new()
        {
            Id = o.Id,
            Status = o.Status,
            Total = o.Total,
            CreatedAt = o.CreatedAt,
            PaidAt = o.PaidAt,
            Items = o.Items.Select(i => new OrderItemDto
            {
                ProductId = i.ProductId,
                Title = i.Title,
                ImageUrl = i.ImageUrl,
                SellerUserName = i.SellerUserName,
                UnitPrice = i.UnitPrice,
                Quantity = i.Quantity,
                IsPreOrder = i.IsPreOrder
            }).ToList()
        };
    }
}
