using System.Net;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Integration;

public class PostEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public PostEndpointsTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetPostCounts_WhenPostMissing_Returns404WithoutToken()
    {
        // Act — no Authorization header set
        var response = await _client.GetAsync("/api/posts/999999/counts");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
