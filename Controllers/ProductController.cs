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

        var product = new Product
        {
            Title = model.Title,
            Price = model.Price,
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
            return Forbid("You are not authorized to delete this product.");
        }

        await _productService.DeleteProductAsync(id);

        return Ok(new { message = "Product deleted successfully" });
    }

    [HttpGet]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _context.Products
            .Include(p => p.User)
            .Include(p => p.Images)
            .ToListAsync();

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
            .ToListAsync();

        return Ok(products.Select(MapToDto));
    }

    private ProductDto MapToDto(Product product) => new()
    {
        Id = product.Id,
        UserName = product.User?.UserName,
        ProfilePhoto = Url.Content($"~/images/profiles/{Path.GetFileName(product.User?.ProfilePhoto)}"),
        Title = product.Title,
        Price = product.Price,
        ImageUrl = string.IsNullOrEmpty(product.ImageUrl) ? null : Url.Content($"~/images/products/{product.ImageUrl}"),
        ImageUrls = ImageUrlsBuilder.Build(
            product.Images?.Select(i => (i.FileName, i.SortOrder)),
            product.ImageUrl,
            "images/products",
            Url.Content),
        UserId = product.UserId
    };
}
