using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Models;
using ArtistryNetAPI.Utilities;
using Microsoft.EntityFrameworkCore;
using ArtistryNetAPI.Data;
using ArtistryNetAPI.Dto;

[Route("api/[controller]")]
[ApiController]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly ApplicationDbContext _context;

    public ProductsController(IProductService productService, ApplicationDbContext context)
    {
        _productService = productService;
        _context = context;
    }

    [HttpPost]
    [RequestFormLimits(MultipartBodyLengthLimit = 60_000_000)]
    [RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> CreateProduct(
        [FromForm] ProductModel model,
        [FromForm(Name = "ImageUrl")] List<IFormFile>? ImageUrl)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == userIdFromToken);
        if (user == null)
        {
            return Unauthorized(new { message = "Invalid user" });
        }

        var validationError = ImageUploadValidation.Validate(ImageUrl, requireAtLeastOne: true);
        if (validationError != null)
        {
            return BadRequest(new { message = validationError });
        }

        string category;
        if (string.IsNullOrWhiteSpace(model.Category))
        {
            category = "Other";
        }
        else
        {
            var canonical = ProductCategories.TryGetCanonical(model.Category);
            if (canonical == null)
            {
                return BadRequest(new { message = ProductCategories.InvalidCategoryMessage });
            }
            category = canonical;
        }

        var quantity = model.Quantity ?? 1;
        if (quantity < 1)
        {
            return BadRequest(new { message = "Quantity must be 1 or greater." });
        }

        string whenSoldOut;
        if (string.IsNullOrWhiteSpace(model.WhenSoldOut))
        {
            whenSoldOut = "Hide";
        }
        else
        {
            if (!WhenSoldOutOptions.IsValid(model.WhenSoldOut))
            {
                return BadRequest(new { message = WhenSoldOutOptions.InvalidMessage });
            }
            whenSoldOut = model.WhenSoldOut;
        }

        var product = new Product
        {
            Title = model.Title,
            Price = model.Price,
            Category = category,
            Quantity = quantity,
            WhenSoldOut = whenSoldOut,
            IsListed = true,
            UserId = userIdFromToken,
            UserName = user.UserName,
            ProfilePhoto = user.ProfilePhoto
        };

        await _productService.CreateProductAsync(product, ImageUrl!, userIdFromToken);

        var firstImageUrl = Url.Content($"~/images/products/{product.ImageUrl}");
        var imageUrls = ImageUrlsBuilder.Build(
            product.Images.Select(i => (i.FileName, i.SortOrder)),
            product.ImageUrl,
            "images/products",
            Url.Content);

        return Ok(new
        {
            Message = "Product created successfully",
            ImageUrl = firstImageUrl,
            ImageUrls = imageUrls
        });
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);
        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var product = await _context.Products.FirstOrDefaultAsync(p => p.Id == id);
        if (product == null)
        {
            return NotFound(new { message = "Product not found" });
        }

        if (product.UserId != userIdFromToken)
        {
            return StatusCode(403, new { message = "You are not authorized to delete this product." });
        }

        await _productService.DeleteProductAsync(id);

        return Ok(new { message = "Product deleted successfully" });
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] UpdateProductDto model)
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);
        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var product = await _context.Products
            .Include(p => p.User)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null)
        {
            return NotFound(new { message = "Product not found" });
        }

        if (product.UserId != userIdFromToken)
        {
            return StatusCode(403, new { message = "You are not authorized to edit this product." });
        }

        if (model.Title != null)
        {
            if (string.IsNullOrWhiteSpace(model.Title))
            {
                return BadRequest(new { message = "Title is required." });
            }
            product.Title = model.Title.Trim();
        }

        if (model.Category != null)
        {
            var canonicalCategory = ProductCategories.TryGetCanonical(model.Category);
            if (canonicalCategory == null)
            {
                return BadRequest(new { message = ProductCategories.InvalidCategoryMessage });
            }
            product.Category = canonicalCategory;
        }

        if (model.Price.HasValue)
        {
            if (model.Price.Value < 0)
            {
                return BadRequest(new { message = "Price must not be negative." });
            }
            product.Price = model.Price.Value;
        }

        if (model.Quantity.HasValue)
        {
            if (model.Quantity.Value < 0)
            {
                return BadRequest(new { message = "Quantity must not be negative." });
            }
            product.Quantity = model.Quantity.Value;
        }

        if (model.WhenSoldOut != null)
        {
            if (!WhenSoldOutOptions.IsValid(model.WhenSoldOut))
            {
                return BadRequest(new { message = WhenSoldOutOptions.InvalidMessage });
            }
            product.WhenSoldOut = model.WhenSoldOut;
        }

        if (model.IsListed.HasValue)
        {
            product.IsListed = model.IsListed.Value;
        }

        await _context.SaveChangesAsync();

        return Ok(MapToDto(product));
    }

    [HttpGet]
    public async Task<IActionResult> GetProducts(
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] decimal? minPrice = null,
        [FromQuery] decimal? maxPrice = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        if (minPrice.HasValue && minPrice.Value < 0)
        {
            return BadRequest(new { message = "minPrice must not be negative." });
        }

        if (maxPrice.HasValue && maxPrice.Value < 0)
        {
            return BadRequest(new { message = "maxPrice must not be negative." });
        }

        if (minPrice.HasValue && maxPrice.HasValue && minPrice.Value > maxPrice.Value)
        {
            return BadRequest(new { message = "minPrice must not be greater than maxPrice." });
        }

        if (page.HasValue && page.Value < 1)
        {
            return BadRequest(new { message = "page must be 1 or greater." });
        }

        if (pageSize.HasValue && (pageSize.Value < 1 || pageSize.Value > 50))
        {
            return BadRequest(new { message = "pageSize must be between 1 and 50." });
        }

        string? canonicalCategory = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            canonicalCategory = ProductCategories.TryGetCanonical(category);
            if (canonicalCategory == null)
            {
                return BadRequest(new { message = ProductCategories.InvalidCategoryMessage });
            }
        }

        IQueryable<Product> query = _context.Products
            .Include(p => p.User)
            .Include(p => p.Images);

        query = query.Where(p =>
            p.IsListed && !(p.Quantity == 0 && p.WhenSoldOut == "Hide"));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim();
            if (trimmed.Length > 0)
            {
                var lowered = trimmed.ToLower();
                query = query.Where(p =>
                    p.Title.ToLower().Contains(lowered) ||
                    (p.User.UserName != null && p.User.UserName.ToLower().Contains(lowered)));
            }
        }

        if (canonicalCategory != null)
        {
            query = query.Where(p => p.Category == canonicalCategory);
        }

        if (minPrice.HasValue)
        {
            query = query.Where(p => p.Price >= minPrice.Value);
        }

        if (maxPrice.HasValue)
        {
            query = query.Where(p => p.Price <= maxPrice.Value);
        }

        query = query.OrderByDescending(p => p.Id);

        if (page.HasValue || pageSize.HasValue)
        {
            var total = await query.CountAsync();
            Response.Headers["X-Total-Count"] = total.ToString();

            var effectivePage = page ?? 1;
            var effectivePageSize = pageSize ?? 12;
            query = query.Skip((effectivePage - 1) * effectivePageSize).Take(effectivePageSize);
        }

        var products = await query.ToListAsync();

        return Ok(products.Select(MapToDto));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetProductByIdAsync(int id)
    {
        var product = await _context.Products
            .Include(p => p.User)
            .Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (product == null) return NotFound();

        if (IsHidden(product))
        {
            var callerId = JwtHelper.GetUserIdFromToken(HttpContext);
            if (callerId == null || callerId != product.UserId)
            {
                return NotFound();
            }
        }

        return Ok(MapToDto(product));
    }

    [HttpGet("user")]
    public async Task<IActionResult> GetUserProducts()
    {
        var userIdFromToken = JwtHelper.GetUserIdFromToken(HttpContext);

        if (userIdFromToken == null)
        {
            return Unauthorized(new { message = "Invalid token" });
        }

        var products = await _context.Products
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => p.UserId == userIdFromToken)
            .OrderByDescending(p => p.Id)
            .ToListAsync();

        return Ok(products.Select(MapToDto));
    }

    [HttpGet("getProductsByUserName/{username}")]
    public async Task<IActionResult> GetProductsByUserNameAsync(string username)
    {
        var user = await _context.Users.SingleOrDefaultAsync(u => u.UserName == username);
        if (user == null)
        {
            return NotFound(new { message = "User not found." });
        }

        var products = await _context.Products
            .Include(p => p.User)
            .Include(p => p.Images)
            .Where(p => p.UserId == user.Id)
            .Where(p => p.IsListed && !(p.Quantity == 0 && p.WhenSoldOut == "Hide"))
            .ToListAsync();

        return Ok(products.Select(MapToDto));
    }

    private static bool IsHidden(Product product) =>
        !product.IsListed || (product.Quantity == 0 && product.WhenSoldOut == "Hide");

    private ProductDto MapToDto(Product product) => new()
    {
        Id = product.Id,
        UserName = product.User?.UserName,
        ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(product.User?.ProfilePhoto)}"),
        Title = product.Title,
        Price = product.Price,
        Category = product.Category,
        Quantity = product.Quantity,
        WhenSoldOut = product.WhenSoldOut,
        IsListed = product.IsListed,
        ImageUrl = string.IsNullOrEmpty(product.ImageUrl) ? null : Url.Content($"~/images/products/{product.ImageUrl}"),
        ImageUrls = ImageUrlsBuilder.Build(
            product.Images?.Select(i => (i.FileName, i.SortOrder)),
            product.ImageUrl,
            "images/products",
            Url.Content),
        UserId = product.UserId
    };
}
