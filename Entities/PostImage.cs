namespace ArtistryNetAPI.Entities
{
    public class PostImage
    {
        public int Id { get; set; }
        public int PostId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public int SortOrder { get; set; }

        public Post Post { get; set; } = null!;
    }
}
