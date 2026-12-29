namespace ArtistryNetAPI.Models
{
    public class CommentModel
    {
        public int PostId { get; set; }
        public required string CommentText { get; set; }
    }
}
