using Microsoft.EntityFrameworkCore;
using ArtistryNetAPI.Data;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;

namespace ArtistryNetAPI.Services
{
    public class ProductService : IProductService
    {
        private readonly ApplicationDbContext _context;
        private readonly IFileStorage _fileStorage;

        public ProductService(ApplicationDbContext context, IFileStorage fileStorage)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _fileStorage = fileStorage ?? throw new ArgumentNullException(nameof(fileStorage));
        }

        public async Task DeleteProductAsync(int id)
        {
            var product = await _context.Products.FindAsync(id);
            if (product != null)
            {
                _context.Products.Remove(product);
                await _context.SaveChangesAsync();
            }
        }

        public async Task<IEnumerable<Product>> GetAllProductsAsync()
        {
            return await _context.Products
                .Include(p => p.User)
                .ToListAsync();
        }

        public async Task<Product?> GetProductByIdAsync(int id)
        {
            return await _context.Products
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<IEnumerable<Product>> GetProductsByUserNameAsync(string username)
        {
            return await _context.Products
                .Include(p => p.User)
                .Where(p => p.User.UserName == username)
                .ToListAsync();
        }

        public async Task CreateProductAsync(Product product, IReadOnlyList<IFormFile> images, string userId)
        {
            product.UserId = userId;

            for (var i = 0; i < images.Count; i++)
            {
                var fileName = await _fileStorage.SaveAsync(images[i], "images/products");
                product.Images.Add(new ProductImage { FileName = fileName, SortOrder = i });
                if (i == 0)
                {
                    product.ImageUrl = fileName;
                }
            }

            _context.Products.Add(product);
            await _context.SaveChangesAsync();
        }

        public async Task UpdateProductAsync(Product product)
        {
            _context.Products.Update(product);
            await _context.SaveChangesAsync();
        }
    }
}
