using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Integration;

public class CartEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public CartEndpointsTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetCart_WithoutToken_Returns401()
    {
        var response = await _client.GetAsync("/api/cart");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AddItem_WithoutToken_Returns401()
    {
        var response = await _client.PostAsJsonAsync("/api/cart/items", new { productId = 1, quantity = 1 });
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SetItem_WithoutToken_Returns401()
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, "/api/cart/items/1")
        {
            Content = JsonContent.Create(new { quantity = 1 })
        };
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task RemoveItem_WithoutToken_Returns401()
    {
        var response = await _client.DeleteAsync("/api/cart/items/1");
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetCart_EmptyByDefault()
    {
        var (token, _) = await RegisterAsync();

        var cart = await GetCartAsync(token);

        cart.Should().BeEmpty();
    }

    [Fact]
    public async Task AddItem_NewProduct_AddsWithDefaultQuantity1()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await ReadCartAsync(response);
        cart.Should().HaveCount(1);
        cart[0].GetProperty("productId").GetInt32().Should().Be(productId);
        cart[0].GetProperty("quantity").GetInt32().Should().Be(1);
        cart[0].GetProperty("product").GetProperty("id").GetInt32().Should().Be(productId);
        cart[0].GetProperty("product").GetProperty("quantity").GetInt32().Should().Be(5);
        cart[0].GetProperty("product").GetProperty("isListed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task AddItem_ExplicitQuantity_Stored()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 3 }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await ReadCartAsync(response);
        cart[0].GetProperty("quantity").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task AddItem_SameProductAgain_IncreasesQuantity()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);

        await AddItemAsync(buyerToken, productId, 2);
        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 3 }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await ReadCartAsync(response);
        cart.Should().HaveCount(1);
        cart[0].GetProperty("quantity").GetInt32().Should().Be(5);
    }

    [Fact]
    public async Task AddItem_ProductNotExist_Returns404()
    {
        var (token, _) = await RegisterAsync();

        var response = await _client.SendAsync(AuthPost(token, "/api/cart/items", new { productId = 999_999, quantity = 1 }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Product not found.");
    }

    [Fact]
    public async Task AddItem_HiddenByIsListed_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);
        await UpdateProductAsync(sellerToken, productId, new { isListed = false });

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Product not found.");
    }

    [Fact]
    public async Task AddItem_HiddenByQuantity0AndHide_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 1);
        await UpdateProductAsync(sellerToken, productId, new { quantity = 0, whenSoldOut = "Hide" });

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddItem_OwnProduct_Returns400()
    {
        var (token, _) = await RegisterAsync();
        var productId = await CreateProductAsync(token, "item", 10m, quantity: 5);

        var response = await _client.SendAsync(AuthPost(token, "/api/cart/items", new { productId }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("You can't buy your own product.");
    }

    [Fact]
    public async Task AddItem_BackSoon_Returns400Unavailable()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 1, whenSoldOut: "BackSoon");
        await UpdateProductAsync(sellerToken, productId, new { quantity = 0 });

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("This product is unavailable.");
    }

    [Fact]
    public async Task AddItem_PreOrder_AllowedUpTo99()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 1, whenSoldOut: "PreOrder");
        await UpdateProductAsync(sellerToken, productId, new { quantity = 0 });

        var ok = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 99 }));
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        var cart = await ReadCartAsync(ok);
        cart[0].GetProperty("quantity").GetInt32().Should().Be(99);
    }

    [Fact]
    public async Task AddItem_PreOrder_Over99_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 1, whenSoldOut: "PreOrder");
        await UpdateProductAsync(sellerToken, productId, new { quantity = 0 });

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 100 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("You can pre-order up to 99.");
    }

    [Fact]
    public async Task AddItem_ExceedsStock_Returns400WithAvailableCount()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 3);

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 4 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Only 3 available.");
    }

    [Fact]
    public async Task AddItem_ResultingQuantityExceedsStock_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 3);

        await AddItemAsync(buyerToken, productId, 2);
        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 2 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Only 3 available.");
    }

    [Fact]
    public async Task AddItem_QuantityBelow1_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 3);

        var response = await _client.SendAsync(AuthPost(buyerToken, "/api/cart/items", new { productId, quantity = 0 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetItem_SetsQuantity()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);
        await AddItemAsync(buyerToken, productId, 2);

        var response = await _client.SendAsync(AuthPut(buyerToken, $"/api/cart/items/{productId}", new { quantity = 7 }));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await ReadCartAsync(response);
        cart.Should().HaveCount(1);
        cart[0].GetProperty("quantity").GetInt32().Should().Be(7);
    }

    [Fact]
    public async Task SetItem_ItemNotInCart_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);

        var response = await _client.SendAsync(AuthPut(buyerToken, $"/api/cart/items/{productId}", new { quantity = 3 }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SetItem_QuantityBelow1_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);
        await AddItemAsync(buyerToken, productId, 2);

        var response = await _client.SendAsync(AuthPut(buyerToken, $"/api/cart/items/{productId}", new { quantity = 0 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetItem_ExceedsStock_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 3);
        await AddItemAsync(buyerToken, productId, 1);

        var response = await _client.SendAsync(AuthPut(buyerToken, $"/api/cart/items/{productId}", new { quantity = 4 }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Only 3 available.");
    }

    [Fact]
    public async Task SetItem_HiddenProduct_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);
        await AddItemAsync(buyerToken, productId, 1);
        await UpdateProductAsync(sellerToken, productId, new { isListed = false });

        var response = await _client.SendAsync(AuthPut(buyerToken, $"/api/cart/items/{productId}", new { quantity = 2 }));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Product not found.");
    }

    [Fact]
    public async Task RemoveItem_RemovesFromCart()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);
        await AddItemAsync(buyerToken, productId, 1);

        var response = await _client.SendAsync(AuthDelete(buyerToken, $"/api/cart/items/{productId}"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await ReadCartAsync(response);
        cart.Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveItem_NotInCart_ReturnsEmptyCartNoError()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);

        var response = await _client.SendAsync(AuthDelete(buyerToken, $"/api/cart/items/{productId}"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var cart = await ReadCartAsync(response);
        cart.Should().BeEmpty();
    }

    [Fact]
    public async Task GetCart_OnlyShowsCallersItems()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerAToken, _) = await RegisterAsync();
        var (buyerBToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 10);

        await AddItemAsync(buyerAToken, productId, 2);

        var cartA = await GetCartAsync(buyerAToken);
        var cartB = await GetCartAsync(buyerBToken);

        cartA.Should().HaveCount(1);
        cartB.Should().BeEmpty();
    }

    [Fact]
    public async Task GetCart_OldestFirst()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pA = await CreateProductAsync(sellerToken, "a", 10m, quantity: 5);
        var pB = await CreateProductAsync(sellerToken, "b", 10m, quantity: 5);
        var pC = await CreateProductAsync(sellerToken, "c", 10m, quantity: 5);

        await AddItemAsync(buyerToken, pA, 1);
        await Task.Delay(10);
        await AddItemAsync(buyerToken, pB, 1);
        await Task.Delay(10);
        await AddItemAsync(buyerToken, pC, 1);

        var cart = await GetCartAsync(buyerToken);

        cart.Select(c => c.GetProperty("productId").GetInt32())
            .Should().Equal(new[] { pA, pB, pC });
    }

    [Fact]
    public async Task DeletingProduct_RemovesFromCart()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);
        await AddItemAsync(buyerToken, productId, 1);

        using var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/products/{productId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sellerToken);
        var del = await _client.SendAsync(req);
        del.StatusCode.Should().Be(HttpStatusCode.OK);

        var cart = await GetCartAsync(buyerToken);
        cart.Should().BeEmpty();
    }

    [Fact]
    public async Task HiddenAfterAdded_StillShowsInGetCart()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var productId = await CreateProductAsync(sellerToken, "item", 10m, quantity: 5);
        await AddItemAsync(buyerToken, productId, 2);
        await UpdateProductAsync(sellerToken, productId, new { isListed = false });

        var cart = await GetCartAsync(buyerToken);

        cart.Should().HaveCount(1);
        cart[0].GetProperty("productId").GetInt32().Should().Be(productId);
        cart[0].GetProperty("product").GetProperty("isListed").GetBoolean().Should().BeFalse();
    }

    // ---- helpers ----

    private HttpRequestMessage AuthPost(string token, string path, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private HttpRequestMessage AuthPut(string token, string path, object body)
    {
        var req = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private HttpRequestMessage AuthDelete(string token, string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Delete, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private async Task<List<JsonElement>> GetCartAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/cart");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadCartAsync(response);
    }

    private static async Task<List<JsonElement>> ReadCartAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

    private async Task AddItemAsync(string token, int productId, int quantity)
    {
        var response = await _client.SendAsync(AuthPost(token, "/api/cart/items", new { productId, quantity }));
        response.EnsureSuccessStatusCode();
    }

    private async Task<(string token, string userName)> RegisterAsync()
    {
        var userName = $"c_{Guid.NewGuid():N}"[..20];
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
        return (body.GetProperty("token").GetString()!, userName);
    }

    private async Task<int> CreateProductAsync(
        string token,
        string title,
        decimal price,
        int? quantity = null,
        string? whenSoldOut = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(title), "Title" },
            { new StringContent(price.ToString(System.Globalization.CultureInfo.InvariantCulture)), "Price" }
        };
        if (quantity.HasValue)
        {
            form.Add(new StringContent(quantity.Value.ToString()), "Quantity");
        }
        if (whenSoldOut != null)
        {
            form.Add(new StringContent(whenSoldOut), "WhenSoldOut");
        }
        AttachImage(form, $"{Guid.NewGuid():N}.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();

        using var listReq = new HttpRequestMessage(HttpMethod.Get, "/api/products/user");
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var listResponse = await _client.SendAsync(listReq);
        listResponse.EnsureSuccessStatusCode();
        var list = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        return list.EnumerateArray()
            .First(p => p.GetProperty("title").GetString() == title)
            .GetProperty("id").GetInt32();
    }

    private async Task UpdateProductAsync(string token, int productId, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, $"/api/products/{productId}")
        {
            Content = JsonContent.Create(body)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
    }

    private static void AttachImage(MultipartFormDataContent form, string fileName, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes($"fake-{fileName}");
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "ImageUrl", fileName);
    }
}
