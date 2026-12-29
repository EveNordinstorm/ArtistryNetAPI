using Microsoft.AspNetCore.Http;

namespace ArtistryNetAPI.Models
{
    public class RegisterModel
    {
        public IFormFile? ProfilePhoto { get; set; }
        public required string UserName { get; set; }
        public required string Email { get; set; }
        public required string Password { get; set; }
        public string Bio { get; set; } = string.Empty;
        public IFormFile? BannerPhoto { get; set; }
    }
}
