using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
        var response = await _client.GetAsync("/api/posts/999999/counts");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreatePost_WithMultipleImages_RespondsWithOrderedImageUrlsAndRoundTrips()
    {
        // Arrange — register + login to get an auth token
        var userName = $"up_{Guid.NewGuid():N}"[..20];
        var token = await RegisterAndGetTokenAsync(userName);

        var createForm = new MultipartFormDataContent
        {
            { new StringContent("post with 2 images"), "Description" }
        };
        AttachImage(createForm, "red.jpg", "image/jpeg");
        AttachImage(createForm, "blue.png", "image/png");

        using var createReq = new HttpRequestMessage(HttpMethod.Post, "/api/posts") { Content = createForm };
        createReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Act — create
        var createResponse = await _client.SendAsync(createReq);
        createResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var createBody = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var postId = createBody.GetProperty("id").GetInt32();
        var createdUrls = createBody.GetProperty("imageUrls").EnumerateArray().Select(e => e.GetString()!).ToList();
        createdUrls.Should().HaveCount(2);
        createdUrls[0].Should().EndWith("_red.jpg");
        createdUrls[1].Should().EndWith("_blue.png");

        // Act — fetch back (no auth: this endpoint is public)
        var getResponse = await _client.GetAsync($"/api/posts/{postId}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var getBody = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        var fetchedUrls = getBody.GetProperty("imageUrls").EnumerateArray().Select(e => e.GetString()!).ToList();
        fetchedUrls.Should().HaveCount(2);
        fetchedUrls[0].Should().EndWith("_red.jpg");
        fetchedUrls[1].Should().EndWith("_blue.png");
    }

    [Fact]
    public async Task CreatePost_WithTooManyImages_Returns400()
    {
        var userName = $"many_{Guid.NewGuid():N}"[..20];
        var token = await RegisterAndGetTokenAsync(userName);

        var createForm = new MultipartFormDataContent { { new StringContent("too many"), "Description" } };
        for (var i = 0; i < 6; i++)
        {
            AttachImage(createForm, $"img{i}.jpg", "image/jpeg");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/posts") { Content = createForm };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("maximum");
    }

    [Fact]
    public async Task CreateProduct_WithNoImages_Returns400()
    {
        var userName = $"np_{Guid.NewGuid():N}"[..20];
        var token = await RegisterAndGetTokenAsync(userName);

        var form = new MultipartFormDataContent
        {
            { new StringContent("Thing"), "Title" },
            { new StringContent("9.99"), "Price" }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("At least one image is required");
    }

    // ---- helpers ----

    private async Task<string> RegisterAndGetTokenAsync(string userName)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(userName), "UserName" },
            { new StringContent($"{userName}@test.com"), "Email" },
            { new StringContent("Password123!"), "Password" },
            { new StringContent("Bio"), "Bio" }
        };

        var response = await _client.PostAsync("/api/account/register", form);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    private static void AttachImage(MultipartFormDataContent form, string fileName, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes($"fake-{fileName}");
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "ImageUrl", fileName);
    }
}
