using System.Net;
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
