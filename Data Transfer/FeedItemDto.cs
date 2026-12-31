namespace ArtistryNetAPI.Dto
{
    public class FeedItemDto
    {
        public string Type { get; set; } = string.Empty;
        public PostDto? Post { get; set; }
        public SharesDto? Share { get; set; }
    }
}
