using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Integration;

public class AccountEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public AccountEndpointsTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    private static MultipartFormDataContent BuildRegisterForm(string userName, string password = "Password123!")
    {
        return new MultipartFormDataContent
        {
            { new StringContent(userName), "UserName" },
            { new StringContent($"{userName}@test.com"), "Email" },
            { new StringContent(password), "Password" },
            { new StringContent("Portfolio bio"), "Bio" }
        };
    }

    [Fact]
    public async Task Register_WithValidData_Returns200AndIssuesToken()
    {
        // Arrange
        var userName = $"alice_{Guid.NewGuid():N}"[..20];
        var form = BuildRegisterForm(userName);

        // Act
        var response = await _client.PostAsync("/api/account/register", form);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("token").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Register_ThenLogin_WithMatchingCredentials_Returns200AndIssuesToken()
    {
        // Arrange
        var userName = $"bob_{Guid.NewGuid():N}"[..20];
        var password = "Password123!";
        var form = BuildRegisterForm(userName, password);

        // Act — register, then login
        var registerResponse = await _client.PostAsync("/api/account/register", form);
        registerResponse.EnsureSuccessStatusCode();

        var loginResponse = await _client.PostAsJsonAsync("/api/account/login", new
        {
            UserName = userName,
            Password = password
        });

        // Assert
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await loginResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("token").GetString().Should().NotBeNullOrEmpty();
        body.GetProperty("userName").GetString().Should().Be(userName);
    }

    [Fact]
    public async Task Register_WithDuplicateUsername_Returns400WithTakenMessage()
    {
        // Arrange
        var userName = $"dup_{Guid.NewGuid():N}"[..20];

        // Act — register the same username twice
        (await _client.PostAsync("/api/account/register", BuildRegisterForm(userName))).EnsureSuccessStatusCode();
        var second = await _client.PostAsync("/api/account/register", BuildRegisterForm(userName));

        // Assert
        second.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await second.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("That username is already taken.");
    }

    [Fact]
    public async Task SearchUsers_MatchesByPartialUsername()
    {
        var prefix = NewPrefix();
        await RegisterUserAsync($"{prefix}alpha");
        await RegisterUserAsync($"{prefix}beta");
        await RegisterUserAsync($"other_{Guid.NewGuid():N}"[..20]);

        var results = await SearchAsync($"query={prefix}");

        results.Should().HaveCount(2);
        results.Select(r => r.GetProperty("userName").GetString())
            .Should().BeEquivalentTo(new[] { $"{prefix}alpha", $"{prefix}beta" });
    }

    [Fact]
    public async Task SearchUsers_IsCaseInsensitive()
    {
        var prefix = NewPrefix();
        var userName = $"{prefix}MiXeD";
        await RegisterUserAsync(userName);

        var upperResults = await SearchAsync($"query={prefix.ToUpperInvariant()}");
        var lowerResults = await SearchAsync($"query={prefix.ToLowerInvariant()}");

        upperResults.Should().HaveCount(1);
        lowerResults.Should().HaveCount(1);
        upperResults[0].GetProperty("userName").GetString().Should().Be(userName);
        lowerResults[0].GetProperty("userName").GetString().Should().Be(userName);
    }

    [Fact]
    public async Task SearchUsers_StartsWithResults_ComeBeforeContainsResults()
    {
        var token = NewPrefix();
        await RegisterUserAsync($"zzz{token}mid");
        await RegisterUserAsync($"{token}zeta");
        await RegisterUserAsync($"aaa{token}end");
        await RegisterUserAsync($"{token}alpha");

        var results = await SearchAsync($"query={token}");

        results.Select(r => r.GetProperty("userName").GetString()).Should().Equal(new[]
        {
            $"{token}alpha",
            $"{token}zeta",
            $"aaa{token}end",
            $"zzz{token}mid"
        });
    }

    [Fact]
    public async Task SearchUsers_BlankQuery_ReturnsEmptyArray()
    {
        var prefix = NewPrefix();
        await RegisterUserAsync($"{prefix}a");

        var emptyResult = await SearchAsync("query=");
        var whitespaceResult = await SearchAsync("query=%20%20");
        var missingResult = await SearchAsync("");

        emptyResult.Should().BeEmpty();
        whitespaceResult.Should().BeEmpty();
        missingResult.Should().BeEmpty();
    }

    [Fact]
    public async Task SearchUsers_ExcludesCallerWhenTokenSent_IncludesWhenNot()
    {
        var prefix = NewPrefix();
        var token = await RegisterAndGetTokenAsync($"{prefix}self");
        await RegisterUserAsync($"{prefix}other");

        var anonResults = await SearchAsync($"query={prefix}");
        var authedResults = await SearchAsync($"query={prefix}", token);

        anonResults.Select(r => r.GetProperty("userName").GetString())
            .Should().BeEquivalentTo(new[] { $"{prefix}self", $"{prefix}other" });

        authedResults.Select(r => r.GetProperty("userName").GetString())
            .Should().Equal(new[] { $"{prefix}other" });
    }

    [Fact]
    public async Task SearchUsers_Paging_ReturnsCorrectSlice()
    {
        var prefix = NewPrefix();
        await RegisterUserAsync($"{prefix}a");
        await RegisterUserAsync($"{prefix}b");
        await RegisterUserAsync($"{prefix}c");
        await RegisterUserAsync($"{prefix}d");
        await RegisterUserAsync($"{prefix}e");

        var page1 = await SearchAsync($"query={prefix}&page=1&pageSize=2");
        var page2 = await SearchAsync($"query={prefix}&page=2&pageSize=2");
        var page3 = await SearchAsync($"query={prefix}&page=3&pageSize=2");

        page1.Select(r => r.GetProperty("userName").GetString())
            .Should().Equal(new[] { $"{prefix}a", $"{prefix}b" });
        page2.Select(r => r.GetProperty("userName").GetString())
            .Should().Equal(new[] { $"{prefix}c", $"{prefix}d" });
        page3.Select(r => r.GetProperty("userName").GetString())
            .Should().Equal(new[] { $"{prefix}e" });
    }

    [Fact]
    public async Task SearchUsers_Paging_PastEndReturnsEmptyArray()
    {
        var prefix = NewPrefix();
        await RegisterUserAsync($"{prefix}a");

        var results = await SearchAsync($"query={prefix}&page=10&pageSize=20");

        results.Should().BeEmpty();
    }

    [Fact]
    public async Task SearchUsers_PageLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/account/search?query=x&page=0");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SearchUsers_PageSizeLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/account/search?query=x&pageSize=0");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SearchUsers_PageSizeGreaterThan50_Returns400()
    {
        var response = await _client.GetAsync("/api/account/search?query=x&pageSize=51");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SearchUsers_ResponseItems_ContainOnlyIdUserNameAndProfilePhoto()
    {
        var prefix = NewPrefix();
        var userName = $"{prefix}only";
        await RegisterUserAsync(userName);

        var results = await SearchAsync($"query={userName}");

        results.Should().HaveCount(1);
        var item = results[0];
        item.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("id", "userName", "profilePhoto");
        item.GetProperty("userName").GetString().Should().Be(userName);
        item.TryGetProperty("email", out _).Should().BeFalse();
        item.TryGetProperty("bio", out _).Should().BeFalse();
    }

    [Fact]
    public async Task SearchRoute_IsMatched_NotTheGetByIdRoute()
    {
        // If the "{id}" route won, GET /api/account/search would try to look up
        // a user with id = "search" and return NotFound, not a JSON array.
        var response = await _client.GetAsync("/api/account/search");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
    }

    [Fact]
    public async Task GetUserById_StillWorksForRealId_AfterSearchRouteAdded()
    {
        var prefix = NewPrefix();
        var userName = $"{prefix}me";
        await RegisterUserAsync(userName);

        var results = await SearchAsync($"query={userName}");
        results.Should().HaveCount(1);
        var id = results[0].GetProperty("id").GetString();

        var response = await _client.GetAsync($"/api/account/{id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("userName").GetString().Should().Be(userName);
    }

    // ---- helpers ----

    private static string NewPrefix() => $"s{Guid.NewGuid():N}"[..9];

    private async Task RegisterUserAsync(string userName)
    {
        var response = await _client.PostAsync("/api/account/register", BuildRegisterForm(userName));
        response.EnsureSuccessStatusCode();
    }

    private async Task<string> RegisterAndGetTokenAsync(string userName)
    {
        var response = await _client.PostAsync("/api/account/register", BuildRegisterForm(userName));
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("token").GetString()!;
    }

    private async Task<List<JsonElement>> SearchAsync(string queryString, string? token = null)
    {
        var url = string.IsNullOrEmpty(queryString)
            ? "/api/account/search"
            : $"/api/account/search?{queryString}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (token != null)
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        // Arrange
        var userName = $"charlie_{Guid.NewGuid():N}"[..20];
        var form = BuildRegisterForm(userName, "RightPassword123!");
        (await _client.PostAsync("/api/account/register", form)).EnsureSuccessStatusCode();

        // Act
        var loginResponse = await _client.PostAsJsonAsync("/api/account/login", new
        {
            UserName = userName,
            Password = "WrongPassword123!"
        });

        // Assert
        loginResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
