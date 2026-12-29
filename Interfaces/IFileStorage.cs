namespace ArtistryNetAPI.Interfaces
{
    public interface IFileStorage
    {
        Task<string> SaveAsync(IFormFile file, string subfolder);
    }
}
