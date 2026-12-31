using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Integration;

public class FeedEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public FeedEndpointsTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetFeed_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/feed");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetFeed_ReturnsOnlyCallerAndFollowedItems_NewestFirstInterleaved()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        var (followedToken, followedId, followedName) = await RegisterAsync();
        var (strangerToken, _, strangerName) = await RegisterAsync();

        await FollowAsync(callerToken, followedId);

        var ownPost1 = await CreatePostAsync(callerName, "own-1");
        await Task.Delay(15);
        var followedPost = await CreatePostAsync(followedName, "followed-post");
        await Task.Delay(15);
        var strangerPost = await CreatePostAsync(strangerName, "stranger-post");
        await Task.Delay(15);
        var ownShare = await CreateShareAsync(callerToken, ownPost1);
        await Task.Delay(15);
        var followedShare = await CreateShareAsync(followedToken, strangerPost);
        await Task.Delay(15);
        var strangerShare = await CreateShareAsync(strangerToken, ownPost1);

        var (items, total) = await GetFeedAsync(callerToken, "?pageSize=50");

        var types = items.Select(i => i.GetProperty("type").GetString()).ToList();
        types.Should().Contain("post");
        types.Should().Contain("share");

        var postIds = items
            .Where(i => i.GetProperty("type").GetString() == "post")
            .Select(i => i.GetProperty("post").GetProperty("id").GetInt32())
            .ToList();
        var shareIds = items
            .Where(i => i.GetProperty("type").GetString() == "share")
            .Select(i => i.GetProperty("share").GetProperty("id").GetInt32())
            .ToList();

        postIds.Should().Contain(new[] { ownPost1, followedPost });
        postIds.Should().NotContain(strangerPost);
        shareIds.Should().Contain(new[] { ownShare, followedShare });
        shareIds.Should().NotContain(strangerShare);

        // Verify newest-first ordering across posts and shares in the caller's feed.
        // Ordered creation: ownPost1, followedPost, ownShare, followedShare (filtered to caller+followed only).
        var orderedSignatures = items.Select(SignatureFor).ToList();
        var ownPost1Pos = orderedSignatures.IndexOf(("post", ownPost1));
        var followedPostPos = orderedSignatures.IndexOf(("post", followedPost));
        var ownSharePos = orderedSignatures.IndexOf(("share", ownShare));
        var followedSharePos = orderedSignatures.IndexOf(("share", followedShare));

        ownPost1Pos.Should().BeGreaterThan(-1);
        followedPostPos.Should().BeGreaterThan(-1);
        ownSharePos.Should().BeGreaterThan(-1);
        followedSharePos.Should().BeGreaterThan(-1);

        followedSharePos.Should().BeLessThan(ownSharePos);
        ownSharePos.Should().BeLessThan(followedPostPos);
        followedPostPos.Should().BeLessThan(ownPost1Pos);

        total.Should().Be(4);
    }

    [Fact]
    public async Task GetFeed_Page2_ContinuesFromPage1_WithNoDuplicates()
    {
        var (callerToken, _, callerName) = await RegisterAsync();

        var id1 = await CreatePostAsync(callerName, "p1");
        await Task.Delay(10);
        var id2 = await CreatePostAsync(callerName, "p2");
        await Task.Delay(10);
        var id3 = await CreatePostAsync(callerName, "p3");
        await Task.Delay(10);
        var id4 = await CreatePostAsync(callerName, "p4");
        await Task.Delay(10);
        var id5 = await CreatePostAsync(callerName, "p5");

        var (page1, total1) = await GetFeedAsync(callerToken, "?page=1&pageSize=2");
        var (page2, total2) = await GetFeedAsync(callerToken, "?page=2&pageSize=2");

        total1.Should().Be(5);
        total2.Should().Be(5);

        var page1Ids = page1.Select(i => i.GetProperty("post").GetProperty("id").GetInt32()).ToList();
        var page2Ids = page2.Select(i => i.GetProperty("post").GetProperty("id").GetInt32()).ToList();

        page1Ids.Should().Equal(new[] { id5, id4 });
        page2Ids.Should().Equal(new[] { id3, id2 });
        page1Ids.Intersect(page2Ids).Should().BeEmpty();
    }

    [Fact]
    public async Task GetFeed_XTotalCount_MatchesUnpagedTotal()
    {
        var (callerToken, _, callerName) = await RegisterAsync();

        for (var i = 0; i < 7; i++)
        {
            await CreatePostAsync(callerName, $"p-{i}");
            await Task.Delay(5);
        }

        var (items, total) = await GetFeedAsync(callerToken, "?page=1&pageSize=3");

        total.Should().Be(7);
        items.Should().HaveCount(3);
    }

    [Fact]
    public async Task GetFeed_ItemShape_PostHasPostAndShareIsNull()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        await CreatePostAsync(callerName, "shape-check");

        var (items, _) = await GetFeedAsync(callerToken, "?page=1&pageSize=5");

        items.Should().HaveCount(1);
        var item = items[0];
        item.GetProperty("type").GetString().Should().Be("post");
        item.GetProperty("post").ValueKind.Should().NotBe(JsonValueKind.Null);
        item.GetProperty("share").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task GetFeed_ItemShape_ShareHasShareAndPostIsNull()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        var postId = await CreatePostAsync(callerName, "for-share");
        await CreateShareAsync(callerToken, postId);

        var (items, _) = await GetFeedAsync(callerToken, "?page=1&pageSize=5");

        var shareItem = items.Single(i => i.GetProperty("type").GetString() == "share");
        shareItem.GetProperty("share").ValueKind.Should().NotBe(JsonValueKind.Null);
        shareItem.GetProperty("post").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ---- helpers ----

    private static (string Type, int Id) SignatureFor(JsonElement item)
    {
        var type = item.GetProperty("type").GetString()!;
        var id = type == "post"
            ? item.GetProperty("post").GetProperty("id").GetInt32()
            : item.GetProperty("share").GetProperty("id").GetInt32();
        return (type, id);
    }

    private async Task<(string token, string userId, string userName)> RegisterAsync()
    {
        var userName = $"fe_{Guid.NewGuid():N}"[..20];
        var form = new MultipartFormDataContent
        {
            { new StringContent(userName), "UserName" },
            { new StringContent($"{userName}@test.com"), "Email" },
            { new StringContent("Password123!"), "Password" },
            { new StringContent("Bio"), "Bio" }
        };

        var response = await _client.PostAsync("/api/account/register", form);
        response.EnsureSuccessStatusCode();

        var token = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("token").GetString()!;

        var detailsResponse = await _client.GetAsync($"/api/account/getUserDetailsByUserName/{userName}");
        detailsResponse.EnsureSuccessStatusCode();
        var userId = (await detailsResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetString()!;

        return (token, userId, userName);
    }

    private async Task<int> CreatePostAsync(string userName, string description)
    {
        var token = await LoginAsync(userName);
        var form = new MultipartFormDataContent
        {
            { new StringContent(description), "Description" }
        };
        AttachImage(form, $"{Guid.NewGuid():N}.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/posts") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetInt32();
    }

    private async Task<int> CreateShareAsync(string token, int postId)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/shares")
        {
            Content = JsonContent.Create(new { PostId = postId })
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("id").GetInt32();
    }

    private async Task FollowAsync(string followerToken, string followedId)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/followers")
        {
            Content = JsonContent.Create(new { FollowedID = followedId })
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", followerToken);
        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
    }

    private async Task<string> LoginAsync(string userName)
    {
        var response = await _client.PostAsJsonAsync("/api/account/login",
            new { UserName = userName, Password = "Password123!" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    private async Task<(List<JsonElement> Items, int Total)> GetFeedAsync(string token, string queryString = "")
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/feed{queryString}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        response.Headers.TryGetValues("X-Total-Count", out var headerValues).Should().BeTrue();
        var total = int.Parse(headerValues!.Single());

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return (body.EnumerateArray().ToList(), total);
    }

    private static void AttachImage(MultipartFormDataContent form, string fileName, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes($"fake-{fileName}");
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "ImageUrl", fileName);
    }
}
