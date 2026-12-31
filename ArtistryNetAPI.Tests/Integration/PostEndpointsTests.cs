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

    // ---- search + paging on GET /api/posts ----

    [Fact]
    public async Task GetPosts_NoParameters_ReturnsEverythingNewestFirst()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        var p1 = await CreatePostAsync(userName, description: $"{marker} first-post");
        var p2 = await CreatePostAsync(userName, description: $"{marker} second-post");
        var p3 = await CreatePostAsync(userName, description: $"{marker} third-post");

        var posts = await GetPostsAsync();

        var mine = posts.Where(p => p.GetProperty("userName").GetString() == userName).ToList();
        mine.Select(p => p.GetProperty("id").GetInt32()).Should().Equal(new[] { p3, p2, p1 });
    }

    [Fact]
    public async Task GetPosts_SearchByDescription_ReturnsMatching()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreatePostAsync(userName, description: $"{marker}-match-this");
        await CreatePostAsync(userName, description: $"{marker}-skip-this");

        var posts = await GetPostsAsync($"?search={marker}-match");

        posts.Should().HaveCount(1);
        posts[0].GetProperty("description").GetString().Should().Be($"{marker}-match-this");
    }

    [Fact]
    public async Task GetPosts_SearchByAuthorUserName_ReturnsMatching()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreatePostAsync(userName, description: $"{marker}-p1");
        await CreatePostAsync(userName, description: $"{marker}-p2");

        var posts = await GetPostsAsync($"?search={userName}");

        posts.Should().OnlyContain(p => p.GetProperty("userName").GetString() == userName);
        posts.Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task GetPosts_Search_IsCaseInsensitive()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        var fragment = $"CaSe{marker.ToUpperInvariant()}Mix";
        await CreatePostAsync(userName, description: $"{fragment} - mixed in text");

        var upper = await GetPostsAsync($"?search={fragment.ToUpperInvariant()}");
        var lower = await GetPostsAsync($"?search={fragment.ToLowerInvariant()}");

        upper.Should().HaveCount(1);
        lower.Should().HaveCount(1);
        upper[0].GetProperty("description").GetString().Should().Contain(fragment);
        lower[0].GetProperty("description").GetString().Should().Contain(fragment);
    }

    [Fact]
    public async Task GetPosts_Paging_ReturnsCorrectSlice()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        var p1 = await CreatePostAsync(userName, description: $"{marker}-1");
        var p2 = await CreatePostAsync(userName, description: $"{marker}-2");
        var p3 = await CreatePostAsync(userName, description: $"{marker}-3");
        var p4 = await CreatePostAsync(userName, description: $"{marker}-4");
        var p5 = await CreatePostAsync(userName, description: $"{marker}-5");

        var page1 = await GetPostsAsync($"?search={marker}&page=1&pageSize=2");
        var page2 = await GetPostsAsync($"?search={marker}&page=2&pageSize=2");
        var page3 = await GetPostsAsync($"?search={marker}&page=3&pageSize=2");

        page1.Select(p => p.GetProperty("id").GetInt32()).Should().Equal(new[] { p5, p4 });
        page2.Select(p => p.GetProperty("id").GetInt32()).Should().Equal(new[] { p3, p2 });
        page3.Select(p => p.GetProperty("id").GetInt32()).Should().Equal(new[] { p1 });
    }

    [Fact]
    public async Task GetPosts_Paging_PastEndReturnsEmptyArray()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreatePostAsync(userName, description: $"{marker}-a");

        var posts = await GetPostsAsync($"?search={marker}&page=10&pageSize=20");

        posts.Should().BeEmpty();
    }

    [Fact]
    public async Task GetPosts_PageLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/posts?page=0");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task GetPosts_PageSizeLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/posts?pageSize=0");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task GetPosts_PageSizeGreaterThan50_Returns400()
    {
        var response = await _client.GetAsync("/api/posts?pageSize=51");
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task GetPosts_WithSearchAndPaging_SetsXTotalCountToUnpagedTotal()
    {
        var (_, _, userName) = await RegisterAsync();
        var marker = NewMarker();
        for (var i = 0; i < 6; i++)
        {
            await CreatePostAsync(userName, description: $"{marker}-{i}");
        }

        var response = await _client.GetAsync($"/api/posts?search={marker}&page=1&pageSize=2");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        response.Headers.TryGetValues("X-Total-Count", out var header).Should().BeTrue();
        int.Parse(header!.Single()).Should().Be(6);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task GetPosts_WithoutPagingParams_DoesNotSetXTotalCount()
    {
        var response = await _client.GetAsync("/api/posts");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.TryGetValues("X-Total-Count", out _).Should().BeFalse();
    }

    // ---- GET /api/posts/feed ----

    [Fact]
    public async Task GetPostsFeed_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/posts/feed");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Invalid token");
    }

    [Fact]
    public async Task GetPostsFeed_IncludesOwnPostsAndFollowedUsersPosts()
    {
        var (callerToken, callerId, callerName) = await RegisterAsync();
        var (_, followedId, followedName) = await RegisterAsync();
        var (_, _, strangerName) = await RegisterAsync();

        await FollowAsync(callerToken, followedId);

        var myPost = await CreatePostAsync(callerName, description: "mine");
        var followedPost = await CreatePostAsync(followedName, description: "followed");
        var strangerPost = await CreatePostAsync(strangerName, description: "stranger");

        var feed = await GetFeedAsync(callerToken);

        var ids = feed.Select(p => p.GetProperty("id").GetInt32()).ToList();
        ids.Should().Contain(myPost);
        ids.Should().Contain(followedPost);
        ids.Should().NotContain(strangerPost);
    }

    [Fact]
    public async Task GetPostsFeed_ExcludesPostsByUsersNotFollowed()
    {
        var (callerToken, _, _) = await RegisterAsync();
        var (_, _, strangerName) = await RegisterAsync();

        var strangerPost = await CreatePostAsync(strangerName, description: "nope");

        var feed = await GetFeedAsync(callerToken);

        feed.Select(p => p.GetProperty("id").GetInt32()).Should().NotContain(strangerPost);
    }

    [Fact]
    public async Task GetPostsFeed_FollowingNobodyAndNoOwnPosts_ReturnsEmptyArray()
    {
        var (callerToken, _, _) = await RegisterAsync();

        var feed = await GetFeedAsync(callerToken);

        feed.Should().BeEmpty();
    }

    [Fact]
    public async Task GetPostsFeed_IsNewestFirst()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        var (_, followedId, followedName) = await RegisterAsync();
        await FollowAsync(callerToken, followedId);

        var p1 = await CreatePostAsync(callerName, description: "p1");
        var p2 = await CreatePostAsync(followedName, description: "p2");
        var p3 = await CreatePostAsync(callerName, description: "p3");

        var feed = await GetFeedAsync(callerToken);

        var idOrder = feed.Select(p => p.GetProperty("id").GetInt32()).ToList();
        idOrder.IndexOf(p3).Should().BeLessThan(idOrder.IndexOf(p2));
        idOrder.IndexOf(p2).Should().BeLessThan(idOrder.IndexOf(p1));
    }

    [Fact]
    public async Task GetPostsFeed_AfterUnfollowing_ThatUsersPostsNoLongerAppear()
    {
        var (callerToken, _, _) = await RegisterAsync();
        var (_, followedId, followedName) = await RegisterAsync();
        await FollowAsync(callerToken, followedId);

        var followedPost = await CreatePostAsync(followedName, description: "before");

        var feedBefore = await GetFeedAsync(callerToken);
        feedBefore.Select(p => p.GetProperty("id").GetInt32()).Should().Contain(followedPost);

        await UnfollowAsync(callerToken, followedId);

        var feedAfter = await GetFeedAsync(callerToken);
        feedAfter.Select(p => p.GetProperty("id").GetInt32()).Should().NotContain(followedPost);
    }

    // ---- GET /api/shares/feed ----

    [Fact]
    public async Task GetSharesFeed_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/shares/feed");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Invalid token");
    }

    [Fact]
    public async Task GetSharesFeed_IncludesSharesByCallerAndFollowed_EvenIfPostAuthorNotFollowed()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        var (followedToken, followedId, _) = await RegisterAsync();
        var (_, _, strangerName) = await RegisterAsync();

        await FollowAsync(callerToken, followedId);

        var strangerPost = await CreatePostAsync(strangerName, description: "orig-by-stranger");
        var ownPost = await CreatePostAsync(callerName, description: "orig-by-me");

        var followedShareId = await CreateShareAsync(followedToken, strangerPost);
        var ownShareId = await CreateShareAsync(callerToken, ownPost);

        var feed = await GetSharesFeedAsync(callerToken);

        var ids = feed.Select(s => s.GetProperty("id").GetInt32()).ToList();
        ids.Should().Contain(followedShareId);
        ids.Should().Contain(ownShareId);
    }

    [Fact]
    public async Task GetSharesFeed_ExcludesSharesByUsersNotFollowed()
    {
        var (callerToken, _, _) = await RegisterAsync();
        var (strangerToken, _, strangerName) = await RegisterAsync();

        var post = await CreatePostAsync(strangerName, description: "post-for-share");
        var strangerShareId = await CreateShareAsync(strangerToken, post);

        var feed = await GetSharesFeedAsync(callerToken);

        feed.Select(s => s.GetProperty("id").GetInt32()).Should().NotContain(strangerShareId);
    }

    [Fact]
    public async Task GetSharesFeed_IsNewestFirst()
    {
        var (callerToken, _, callerName) = await RegisterAsync();
        var (followedToken, followedId, followedName) = await RegisterAsync();
        await FollowAsync(callerToken, followedId);

        var post1 = await CreatePostAsync(callerName, description: "a");
        var post2 = await CreatePostAsync(followedName, description: "b");

        var share1 = await CreateShareAsync(callerToken, post1);
        var share2 = await CreateShareAsync(followedToken, post2);
        var share3 = await CreateShareAsync(callerToken, post2);

        var feed = await GetSharesFeedAsync(callerToken);

        var idOrder = feed.Select(s => s.GetProperty("id").GetInt32()).ToList();
        idOrder.IndexOf(share3).Should().BeLessThan(idOrder.IndexOf(share2));
        idOrder.IndexOf(share2).Should().BeLessThan(idOrder.IndexOf(share1));
    }

    // ---- route collision ----

    [Fact]
    public async Task PostsFeedRoute_IsMatched_NotTheGetByIdRoute()
    {
        // If `{id}` matched, we'd get 400 (int.TryParse on "feed" fails)
        // or route-not-found. The feed endpoint demands a token so a bearer-less
        // call must be 401 - which it only is if it hit the feed action.
        var response = await _client.GetAsync("/api/posts/feed");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SharesFeedRoute_IsMatched_NotTheGetByIdRoute()
    {
        var response = await _client.GetAsync("/api/shares/feed");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetPostById_StillWorks_AfterFeedRouteAdded()
    {
        var (_, _, callerName) = await RegisterAsync();
        var postId = await CreatePostAsync(callerName, description: "still-works");

        var response = await _client.GetAsync($"/api/posts/{postId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("id").GetInt32().Should().Be(postId);
    }

    [Fact]
    public async Task GetShareById_StillWorks_AfterFeedRouteAdded()
    {
        var (token, _, userName) = await RegisterAsync();
        var postId = await CreatePostAsync(userName, description: "to-share");
        var shareId = await CreateShareAsync(token, postId);

        var response = await _client.GetAsync($"/api/shares/{shareId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("id").GetInt32().Should().Be(shareId);
    }

    // ---- helpers ----

    private static string NewMarker() => $"m{Guid.NewGuid():N}"[..10];

    private async Task<(string token, string userId, string userName)> RegisterAsync()
    {
        var userName = $"fd_{Guid.NewGuid():N}"[..20];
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

    private async Task<string> LoginAsync(string userName)
    {
        var loginResponse = await _client.PostAsJsonAsync("/api/account/login",
            new { UserName = userName, Password = "Password123!" });
        loginResponse.EnsureSuccessStatusCode();
        var body = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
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

    private async Task UnfollowAsync(string followerToken, string followedId)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/followers/{followedId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", followerToken);
        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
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

    private async Task<List<JsonElement>> GetPostsAsync(string queryString = "")
    {
        var response = await _client.GetAsync($"/api/posts{queryString}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

    private async Task<List<JsonElement>> GetFeedAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/posts/feed");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

    private async Task<List<JsonElement>> GetSharesFeedAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/shares/feed");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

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
