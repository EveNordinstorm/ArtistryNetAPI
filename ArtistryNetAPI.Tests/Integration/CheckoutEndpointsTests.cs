using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArtistryNetAPI.Tests.Integration;

public class CheckoutEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public CheckoutEndpointsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Checkout_WithoutToken_Returns401()
    {
        var response = await _client.PostAsync("/api/checkout", null);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Checkout_EmptyCart_Returns400()
    {
        var (token, _) = await RegisterAsync();

        var response = await _client.SendAsync(Auth(HttpMethod.Post, token, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Your cart is empty.");
    }

    [Fact]
    public async Task Checkout_HiddenProduct_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 1);
        await UpdateProductAsync(sellerToken, pid, new { isListed = false });

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("Mug");
    }

    [Fact]
    public async Task Checkout_BackSoonProduct_Returns400Unavailable()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Shirt", 5m, quantity: 1, whenSoldOut: "BackSoon");
        await AddItemAsync(buyerToken, pid, 1);
        await UpdateProductAsync(sellerToken, pid, new { quantity = 0 });

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("Shirt");
    }

    [Fact]
    public async Task Checkout_ExceedsStock_Returns400WithAvailableMessage()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 3);
        await UpdateProductAsync(sellerToken, pid, new { quantity = 1 });

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Only 1 of \"Mug\" is available.");
    }

    [Fact]
    public async Task Checkout_OwnProduct_Returns400()
    {
        var (token, _) = await RegisterAsync();
        var pid = await CreateProductAsync(token, "Self", 5m, quantity: 3);
        await ForceAddCartEntryAsync(token, pid, 1);

        var response = await _client.SendAsync(Auth(HttpMethod.Post, token, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("your own product");
    }

    [Fact]
    public async Task Checkout_PreOrderOver99_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Zine", 1m, quantity: 99, whenSoldOut: "PreOrder");
        await AddItemAsync(buyerToken, pid, 99);
        await UpdateProductAsync(sellerToken, pid, new { quantity = 0 });

        using (var scope = _factory.Services.CreateScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
            var item = ctx.CartItems.Single(c => c.ProductId == pid);
            item.Quantity = 100;
            ctx.SaveChanges();
        }

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("Zine");
    }

    [Fact]
    public async Task Checkout_TotalBelowMinimum_Returns400()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Sticker", 0.10m, quantity: 2);
        await AddItemAsync(buyerToken, pid, 2);

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Contain("0.30");
    }

    [Fact]
    public async Task Checkout_ReservesStockAndCreatesSession()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("orderId").GetInt32().Should().BeGreaterThan(0);
        body.GetProperty("url").GetString().Should().NotBeNullOrEmpty();

        // Stock reserved
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(1);
        var order = ctx.Orders.Include(o => o.Items).Single(o => o.Id == body.GetProperty("orderId").GetInt32());
        order.Status.Should().Be("Pending");
        order.StripeSessionId.Should().NotBeNull();
        order.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task Checkout_PreOrderItem_LeavesStockZero()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Zine", 5m, quantity: 1, whenSoldOut: "PreOrder");
        await UpdateProductAsync(sellerToken, pid, new { quantity = 0 });
        await AddItemAsync(buyerToken, pid, 3);

        var response = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(0);
        var orderId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();
        var item = ctx.OrderItems.Single(i => i.OrderId == orderId);
        item.IsPreOrder.Should().BeTrue();
    }

    [Fact]
    public async Task Checkout_TwoBuyersRacingForLastItem_OnlyOneSucceeds()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerAToken, _) = await RegisterAsync();
        var (buyerBToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Painting", 20m, quantity: 1);
        await AddItemAsync(buyerAToken, pid, 1);
        await AddItemAsync(buyerBToken, pid, 1);

        var a = await _client.SendAsync(Auth(HttpMethod.Post, buyerAToken, "/api/checkout"));
        var b = await _client.SendAsync(Auth(HttpMethod.Post, buyerBToken, "/api/checkout"));

        (new[] { a.StatusCode, b.StatusCode }).Should().ContainSingle(s => s == HttpStatusCode.OK);
        (new[] { a.StatusCode, b.StatusCode }).Should().ContainSingle(s => s == HttpStatusCode.BadRequest);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Orders.Count(o => o.Items.Any(i => i.ProductId == pid)).Should().Be(1);
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(0);
    }

    [Fact]
    public async Task Cancel_RestoresStockAndMarksCancelled()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        checkout.StatusCode.Should().Be(HttpStatusCode.OK);
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var cancel = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, $"/api/checkout/{orderId}/cancel"));
        cancel.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(3);
        ctx.Orders.Single(o => o.Id == orderId).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task Cancel_IsSafeToCallTwice()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 1);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var once = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, $"/api/checkout/{orderId}/cancel"));
        var twice = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, $"/api/checkout/{orderId}/cancel"));

        once.StatusCode.Should().Be(HttpStatusCode.OK);
        twice.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(3);
    }

    [Fact]
    public async Task Cancel_OrderNotCallers_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 1);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var response = await _client.SendAsync(Auth(HttpMethod.Post, otherToken, $"/api/checkout/{orderId}/cancel"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Webhook_InvalidSignature_Returns400()
    {
        var content = new StringContent("{\"id\":\"evt_test\"}", Encoding.UTF8, "application/json");
        content.Headers.Remove("Content-Type");
        content.Headers.Add("Content-Type", "application/json");
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/stripe/webhook") { Content = content };
        req.Headers.Add("Stripe-Signature", "t=1,v1=deadbeef");

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Webhook_CompletedSession_MarksPaidAndClearsCart()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var webhook = await SendWebhookAsync(BuildSessionCompletedJson(orderId, "cs_test_abc"));
        webhook.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        var order = ctx.Orders.Single(o => o.Id == orderId);
        order.Status.Should().Be("Paid");
        order.PaidAt.Should().NotBeNull();
        ctx.CartItems.Where(c => c.ProductId == pid).Should().BeEmpty();
    }

    [Fact]
    public async Task Webhook_SameCompletedEventTwice_NoopsSecondTime()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var json = BuildSessionCompletedJson(orderId, "cs_test_abc");
        var once = await SendWebhookAsync(json);
        once.StatusCode.Should().Be(HttpStatusCode.OK);

        DateTime? firstPaidAt;
        using (var scope1 = _factory.Services.CreateScope())
        {
            var ctx1 = scope1.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
            firstPaidAt = ctx1.Orders.Single(o => o.Id == orderId).PaidAt;
        }

        var twice = await SendWebhookAsync(json);
        twice.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Orders.Single(o => o.Id == orderId).PaidAt.Should().Be(firstPaidAt);
    }

    [Fact]
    public async Task Webhook_ExpiredSession_ReleasesOrder()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        var webhook = await SendWebhookAsync(BuildSessionExpiredJson(orderId, "cs_test_abc"));
        webhook.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        ctx.Products.Single(p => p.Id == pid).Quantity.Should().Be(3);
        ctx.Orders.Single(o => o.Id == orderId).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task Orders_OnlyReturnsCallersPaidOrders()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerAToken, _) = await RegisterAsync();
        var (buyerBToken, _) = await RegisterAsync();
        var pid1 = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        var pid2 = await CreateProductAsync(sellerToken, "Cup", 5m, quantity: 3);

        await AddItemAsync(buyerAToken, pid1, 1);
        var checkoutA = await _client.SendAsync(Auth(HttpMethod.Post, buyerAToken, "/api/checkout"));
        var orderAId = (await checkoutA.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();
        await SendWebhookAsync(BuildSessionCompletedJson(orderAId, "cs_A"));

        await AddItemAsync(buyerBToken, pid2, 1);
        var checkoutB = await _client.SendAsync(Auth(HttpMethod.Post, buyerBToken, "/api/checkout"));
        var orderBId = (await checkoutB.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();
        await SendWebhookAsync(BuildSessionCompletedJson(orderBId, "cs_B"));

        var aOrders = await GetJsonAsync(buyerAToken, "/api/orders");
        aOrders.EnumerateArray().Select(o => o.GetProperty("id").GetInt32()).Should().ContainSingle().Which.Should().Be(orderAId);

        var bOrders = await GetJsonAsync(buyerBToken, "/api/orders");
        bOrders.EnumerateArray().Select(o => o.GetProperty("id").GetInt32()).Should().ContainSingle().Which.Should().Be(orderBId);
    }

    [Fact]
    public async Task Order_ById_NotCallers_Returns404()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 1);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/orders/{orderId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Order_ById_ReturnsAnyStatusForOwner()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 1);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();

        // Still Pending
        var body = await GetJsonAsync(buyerToken, $"/api/orders/{orderId}");
        body.GetProperty("status").GetString().Should().Be("Pending");
    }

    [Fact]
    public async Task Sales_OnlyVisibleToSeller()
    {
        var (sellerToken, _) = await RegisterAsync();
        var (buyerToken, _) = await RegisterAsync();
        var pid = await CreateProductAsync(sellerToken, "Mug", 5m, quantity: 3);
        await AddItemAsync(buyerToken, pid, 2);
        var checkout = await _client.SendAsync(Auth(HttpMethod.Post, buyerToken, "/api/checkout"));
        var orderId = (await checkout.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orderId").GetInt32();
        await SendWebhookAsync(BuildSessionCompletedJson(orderId, "cs_sales"));

        var sellerSales = await GetJsonAsync(sellerToken, "/api/orders/sales");
        var sellerSalesList = sellerSales.EnumerateArray().Where(s => s.GetProperty("orderId").GetInt32() == orderId).ToList();
        sellerSalesList.Should().HaveCount(1);
        sellerSalesList[0].GetProperty("title").GetString().Should().Be("Mug");
        sellerSalesList[0].GetProperty("buyerUserName").GetString().Should().NotBeNullOrEmpty();

        var buyerSales = await GetJsonAsync(buyerToken, "/api/orders/sales");
        buyerSales.EnumerateArray().Where(s => s.GetProperty("orderId").GetInt32() == orderId).Should().BeEmpty();
    }

    // ---- helpers ----

    private static HttpRequestMessage Auth(HttpMethod method, string token, string path, object? body = null)
    {
        var req = new HttpRequestMessage(method, path);
        if (body != null) req.Content = JsonContent.Create(body);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return req;
    }

    private async Task<JsonElement> GetJsonAsync(string token, string path)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task AddItemAsync(string token, int productId, int quantity)
    {
        var response = await _client.SendAsync(Auth(HttpMethod.Post, token, "/api/cart/items", new { productId, quantity }));
        response.EnsureSuccessStatusCode();
    }

    private async Task SetItemAsync(string token, int productId, int quantity, bool expectSuccess)
    {
        var response = await _client.SendAsync(Auth(HttpMethod.Put, token, $"/api/cart/items/{productId}", new { quantity }));
        if (expectSuccess) response.EnsureSuccessStatusCode();
    }

    private async Task ForceAddCartEntryAsync(string token, int productId, int quantity)
    {
        using var scope = _factory.Services.CreateScope();
        var ctx = scope.ServiceProvider.GetRequiredService<ArtistryNetAPI.Data.ApplicationDbContext>();
        var userId = await GetUserIdFromTokenAsync(token);
        ctx.CartItems.Add(new ArtistryNetAPI.Entities.CartItem
        {
            UserId = userId,
            ProductId = productId,
            Quantity = quantity,
            AddedAt = DateTime.UtcNow
        });
        await ctx.SaveChangesAsync();
    }

    private async Task<string> GetUserIdFromTokenAsync(string token)
    {
        var handler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(token);
        return jwt.Claims.First(c => c.Type == System.Security.Claims.ClaimTypes.NameIdentifier).Value;
    }

    private async Task<(string token, string userName)> RegisterAsync()
    {
        var userName = $"ch_{Guid.NewGuid():N}"[..20];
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
        if (quantity.HasValue) form.Add(new StringContent(quantity.Value.ToString()), "Quantity");
        if (whenSoldOut != null) form.Add(new StringContent(whenSoldOut), "WhenSoldOut");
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

    private async Task<HttpResponseMessage> SendWebhookAsync(string json)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signedPayload = $"{timestamp}.{json}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(CustomWebApplicationFactory.WebhookSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(signedPayload));
        var hex = Convert.ToHexString(hash).ToLowerInvariant();
        var header = $"t={timestamp},v1={hex}";

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/stripe/webhook")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        req.Headers.Add("Stripe-Signature", header);
        return await _client.SendAsync(req);
    }

    private static string BuildSessionCompletedJson(int orderId, string sessionId) =>
        $$"""
        {
          "id": "evt_{{Guid.NewGuid():N}}",
          "type": "checkout.session.completed",
          "data": {
            "object": {
              "id": "{{sessionId}}",
              "object": "checkout.session",
              "metadata": { "orderId": "{{orderId}}" },
              "payment_status": "paid"
            }
          }
        }
        """;

    private static string BuildSessionExpiredJson(int orderId, string sessionId) =>
        $$"""
        {
          "id": "evt_{{Guid.NewGuid():N}}",
          "type": "checkout.session.expired",
          "data": {
            "object": {
              "id": "{{sessionId}}",
              "object": "checkout.session",
              "metadata": { "orderId": "{{orderId}}" },
              "payment_status": "unpaid"
            }
          }
        }
        """;
}
