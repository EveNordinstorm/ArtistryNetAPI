using ArtistryNetAPI.Interfaces;

namespace ArtistryNetAPI.Services
{
    public class LocalFileStorage : IFileStorage
    {
        private readonly IWebHostEnvironment _environment;

        public LocalFileStorage(IWebHostEnvironment environment)
        {
            _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        }

        public async Task<string> SaveAsync(IFormFile file, string subfolder)
        {
            if (file is null) throw new ArgumentNullException(nameof(file));

            var uploadsFolder = Path.Combine(_environment.WebRootPath, subfolder);
            Directory.CreateDirectory(uploadsFolder);

            var uniqueFileName = $"{Guid.NewGuid()}_{Path.GetFileName(file.FileName)}";
            var filePath = Path.Combine(uploadsFolder, uniqueFileName);

            using var fileStream = new FileStream(filePath, FileMode.Create);
            await file.CopyToAsync(fileStream);

            return uniqueFileName;
        }
    }
}
