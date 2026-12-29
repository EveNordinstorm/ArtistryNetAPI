using ArtistryNetAPI.Entities;

namespace ArtistryNetAPI.Interfaces
{
    public interface ITokenService
    {
        string GenerateToken(ApplicationUser user);
    }
}
