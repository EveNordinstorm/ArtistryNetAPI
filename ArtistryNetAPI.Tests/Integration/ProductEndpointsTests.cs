using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Integration;

public class ProductEndpointsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ProductEndpointsTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetProducts_NoParameters_ReturnsAllProductsNewestFirst()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-first", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-second", price: 20m);
        await CreateProductAsync(token, title: $"{marker}-third", price: 30m);

        var products = await GetProductsAsync();

        var mine = products
            .Where(p => p.GetProperty("userName").GetString() == userName)
            .ToList();

        mine.Should().HaveCount(3);
        mine[0].GetProperty("title").GetString().Should().Be($"{marker}-third");
        mine[1].GetProperty("title").GetString().Should().Be($"{marker}-second");
        mine[2].GetProperty("title").GetString().Should().Be($"{marker}-first");
    }

    [Fact]
    public async Task GetProducts_SearchByTitle_ReturnsMatchingProducts()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-cool-painting", price: 50m);
        await CreateProductAsync(token, title: $"{marker}-other-item", price: 60m);

        var products = await GetProductsAsync($"?search={marker}-cool");

        products.Should().HaveCount(1);
        products[0].GetProperty("title").GetString().Should().Be($"{marker}-cool-painting");
    }

    [Fact]
    public async Task GetProducts_SearchBySellerUserName_ReturnsMatchingProducts()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-a", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-b", price: 20m);

        var products = await GetProductsAsync($"?search={userName}");

        products.Should().OnlyContain(p => p.GetProperty("userName").GetString() == userName);
        products.Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task GetProducts_Search_IsCaseInsensitive()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();
        var mixedCaseFragment = $"ZqMix{marker.ToUpperInvariant()}xL";

        await CreateProductAsync(token, title: $"{mixedCaseFragment} widget", price: 15m);

        var upperResult = await GetProductsAsync($"?search={mixedCaseFragment.ToUpperInvariant()}");
        var lowerResult = await GetProductsAsync($"?search={mixedCaseFragment.ToLowerInvariant()}");

        upperResult.Should().HaveCount(1);
        lowerResult.Should().HaveCount(1);
        upperResult[0].GetProperty("title").GetString().Should().Be($"{mixedCaseFragment} widget");
        lowerResult[0].GetProperty("title").GetString().Should().Be($"{mixedCaseFragment} widget");
    }

    [Fact]
    public async Task GetProducts_CategoryFilter_ReturnsOnlyThatCategory()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-paint", price: 10m, category: "Painting");
        await CreateProductAsync(token, title: $"{marker}-photo", price: 20m, category: "Photography");
        await CreateProductAsync(token, title: $"{marker}-other", price: 30m);

        var products = await GetProductsAsync($"?search={marker}&category=Painting");

        products.Should().HaveCount(1);
        products[0].GetProperty("title").GetString().Should().Be($"{marker}-paint");
        products[0].GetProperty("category").GetString().Should().Be("Painting");
    }

    [Fact]
    public async Task GetProducts_CategoryFilter_IsCaseInsensitive()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-paint", price: 10m, category: "Painting");

        var products = await GetProductsAsync($"?search={marker}&category=pAiNtInG");

        products.Should().HaveCount(1);
        products[0].GetProperty("category").GetString().Should().Be("Painting");
    }

    [Fact]
    public async Task GetProducts_MinPriceOnly_IncludesBound()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-low", price: 9m);
        await CreateProductAsync(token, title: $"{marker}-boundary", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-high", price: 11m);

        var products = await GetProductsAsync($"?search={marker}&minPrice=10");

        products.Select(p => p.GetProperty("title").GetString())
            .Should().BeEquivalentTo(new[] { $"{marker}-high", $"{marker}-boundary" });
    }

    [Fact]
    public async Task GetProducts_MaxPriceOnly_IncludesBound()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-low", price: 9m);
        await CreateProductAsync(token, title: $"{marker}-boundary", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-high", price: 11m);

        var products = await GetProductsAsync($"?search={marker}&maxPrice=10");

        products.Select(p => p.GetProperty("title").GetString())
            .Should().BeEquivalentTo(new[] { $"{marker}-boundary", $"{marker}-low" });
    }

    [Fact]
    public async Task GetProducts_MinAndMaxPrice_IncludesBothBounds()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-5", price: 5m);
        await CreateProductAsync(token, title: $"{marker}-10", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-15", price: 15m);
        await CreateProductAsync(token, title: $"{marker}-20", price: 20m);
        await CreateProductAsync(token, title: $"{marker}-25", price: 25m);

        var products = await GetProductsAsync($"?search={marker}&minPrice=10&maxPrice=20");

        products.Select(p => p.GetProperty("title").GetString())
            .Should().BeEquivalentTo(new[] { $"{marker}-20", $"{marker}-15", $"{marker}-10" });
    }

    [Fact]
    public async Task GetProducts_CombinedSearchCategoryAndPrice_ReturnsMatching()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-paint-cheap", price: 5m, category: "Painting");
        await CreateProductAsync(token, title: $"{marker}-paint-mid", price: 25m, category: "Painting");
        await CreateProductAsync(token, title: $"{marker}-paint-expensive", price: 100m, category: "Painting");
        await CreateProductAsync(token, title: $"{marker}-photo-mid", price: 25m, category: "Photography");

        var products = await GetProductsAsync(
            $"?search={marker}&category=Painting&minPrice=10&maxPrice=50");

        products.Should().HaveCount(1);
        products[0].GetProperty("title").GetString().Should().Be($"{marker}-paint-mid");
        products[0].GetProperty("category").GetString().Should().Be("Painting");
    }

    [Fact]
    public async Task GetProducts_Paging_ReturnsCorrectSlice()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-1", price: 1m);
        await CreateProductAsync(token, title: $"{marker}-2", price: 2m);
        await CreateProductAsync(token, title: $"{marker}-3", price: 3m);
        await CreateProductAsync(token, title: $"{marker}-4", price: 4m);
        await CreateProductAsync(token, title: $"{marker}-5", price: 5m);

        var page1 = await GetProductsAsync($"?search={marker}&page=1&pageSize=2");
        var page2 = await GetProductsAsync($"?search={marker}&page=2&pageSize=2");
        var page3 = await GetProductsAsync($"?search={marker}&page=3&pageSize=2");

        page1.Select(p => p.GetProperty("title").GetString())
            .Should().Equal(new[] { $"{marker}-5", $"{marker}-4" });

        page2.Select(p => p.GetProperty("title").GetString())
            .Should().Equal(new[] { $"{marker}-3", $"{marker}-2" });

        page3.Select(p => p.GetProperty("title").GetString())
            .Should().Equal(new[] { $"{marker}-1" });
    }

    [Fact]
    public async Task GetProducts_WithFiltersAndPaging_SetsXTotalCountToUnpagedTotal()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        for (var i = 0; i < 6; i++)
        {
            await CreateProductAsync(token, title: $"{marker}-{i}", price: 10m + i, category: "Painting");
        }
        await CreateProductAsync(token, title: $"{marker}-other", price: 10m, category: "Photography");

        var response = await _client.GetAsync($"/api/products?search={marker}&category=Painting&page=1&pageSize=2");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        response.Headers.TryGetValues("X-Total-Count", out var header).Should().BeTrue();
        int.Parse(header!.Single()).Should().Be(6);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task GetProducts_WithoutPagingParams_DoesNotSetXTotalCount()
    {
        var response = await _client.GetAsync("/api/products");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.TryGetValues("X-Total-Count", out _).Should().BeFalse();
    }

    [Fact]
    public async Task GetProducts_Paging_PastEndReturnsEmptyArray()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-a", price: 1m);
        await CreateProductAsync(token, title: $"{marker}-b", price: 2m);

        var response = await _client.GetAsync($"/api/products?search={marker}&page=5&pageSize=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var products = await response.Content.ReadFromJsonAsync<JsonElement>();
        products.ValueKind.Should().Be(JsonValueKind.Array);
        products.GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task GetProducts_NegativeMinPrice_Returns400()
    {
        var response = await _client.GetAsync("/api/products?minPrice=-1");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_NegativeMaxPrice_Returns400()
    {
        var response = await _client.GetAsync("/api/products?maxPrice=-1");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_MinGreaterThanMax_Returns400()
    {
        var response = await _client.GetAsync("/api/products?minPrice=20&maxPrice=10");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_PageLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/products?page=0");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_PageSizeLessThan1_Returns400()
    {
        var response = await _client.GetAsync("/api/products?pageSize=0");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_PageSizeGreaterThan50_Returns400()
    {
        var response = await _client.GetAsync("/api/products?pageSize=51");

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_UnknownCategory_Returns400WithAllowedValues()
    {
        var response = await _client.GetAsync("/api/products?category=NotARealCategory");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var message = body.GetProperty("message").GetString();
        message.Should().StartWith("Category must be one of:");
        message.Should().Contain("Painting")
            .And.Contain("Photography")
            .And.Contain("Illustration")
            .And.Contain("Printmaking")
            .And.Contain("Sculpture")
            .And.Contain("Ceramics")
            .And.Contain("Textiles")
            .And.Contain("Digital")
            .And.Contain("Other");
    }

    [Fact]
    public async Task CreateProduct_WithValidCategory_StoresCanonicalSpelling()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-paint", price: 10m, category: "painting");

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        mine[0].GetProperty("category").GetString().Should().Be("Painting");
    }

    [Fact]
    public async Task CreateProduct_WithMissingCategory_DefaultsToOther()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-nocat", price: 10m);

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        mine[0].GetProperty("category").GetString().Should().Be("Other");
    }

    [Fact]
    public async Task CreateProduct_WithInvalidCategory_Returns400WithAllowedValues()
    {
        var (token, _) = await RegisterAsync();

        var form = new MultipartFormDataContent
        {
            { new StringContent("Bad"), "Title" },
            { new StringContent("1.00"), "Price" },
            { new StringContent("NotARealCategory"), "Category" }
        };
        AttachImage(form, "img.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().StartWith("Category must be one of:");
    }

    [Fact]
    public async Task GetProductById_IncludesCategory()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m, category: "Sculpture");

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        var productId = mine[0].GetProperty("id").GetInt32();

        var getResponse = await _client.GetAsync($"/api/products/{productId}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("category").GetString().Should().Be("Sculpture");
    }

    [Fact]
    public async Task GetProductsByUserName_IncludesCategory()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m, category: "Ceramics");

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        mine[0].GetProperty("category").GetString().Should().Be("Ceramics");
    }

    [Fact]
    public async Task UpdateProduct_AsOwner_UpdatesAllThreeFields()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-original", price: 10m, category: "Painting");
        var product = (await GetProductsByUserNameAsync(userName)).Single();
        var productId = product.GetProperty("id").GetInt32();

        var updateResponse = await SendUpdateAsync(token, productId, new
        {
            title = $"{marker}-updated",
            category = "Printmaking",
            price = 30.5m
        });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatedBody = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();
        updatedBody.GetProperty("title").GetString().Should().Be($"{marker}-updated");
        updatedBody.GetProperty("category").GetString().Should().Be("Printmaking");
        updatedBody.GetProperty("price").GetDecimal().Should().Be(30.5m);

        var getResponse = await _client.GetAsync($"/api/products/{productId}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var getBody = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        getBody.GetProperty("title").GetString().Should().Be($"{marker}-updated");
        getBody.GetProperty("category").GetString().Should().Be("Printmaking");
        getBody.GetProperty("price").GetDecimal().Should().Be(30.5m);
    }

    [Fact]
    public async Task UpdateProduct_CategorySentLowerCase_StoredAsCanonical()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m, category: "Other");
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var updateResponse = await SendUpdateAsync(token, productId, new
        {
            title = $"{marker}-item",
            category = "sculpture",
            price = 10m
        });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("category").GetString().Should().Be("Sculpture");
    }

    [Fact]
    public async Task UpdateProduct_TitleIsTrimmed()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var updateResponse = await SendUpdateAsync(token, productId, new
        {
            title = $"   {marker}-trimmed   ",
            category = "Other",
            price = 10m
        });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("title").GetString().Should().Be($"{marker}-trimmed");
    }

    [Fact]
    public async Task UpdateProduct_AsNonOwner_Returns403AndDoesNotChangeProduct()
    {
        var (ownerToken, ownerName) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(ownerToken, title: $"{marker}-orig", price: 10m, category: "Painting");
        var productId = (await GetProductsByUserNameAsync(ownerName)).Single().GetProperty("id").GetInt32();

        var updateResponse = await SendUpdateAsync(otherToken, productId, new
        {
            title = $"{marker}-hacked",
            category = "Printmaking",
            price = 999m
        });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("You are not authorized to edit this product.");

        var getResponse = await _client.GetAsync($"/api/products/{productId}");
        var getBody = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        getBody.GetProperty("title").GetString().Should().Be($"{marker}-orig");
        getBody.GetProperty("category").GetString().Should().Be("Painting");
        getBody.GetProperty("price").GetDecimal().Should().Be(10m);
    }

    [Fact]
    public async Task UpdateProduct_WithoutToken_Returns401()
    {
        var (ownerToken, ownerName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(ownerToken, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(ownerName)).Single().GetProperty("id").GetInt32();

        var body = JsonContent.Create(new { title = "x", category = "Other", price = 1m });
        using var req = new HttpRequestMessage(HttpMethod.Put, $"/api/products/{productId}") { Content = body };

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var responseBody = await response.Content.ReadFromJsonAsync<JsonElement>();
        responseBody.GetProperty("message").GetString().Should().Be("Invalid token");
    }

    [Fact]
    public async Task UpdateProduct_UnknownId_Returns404()
    {
        var (token, _) = await RegisterAsync();

        var response = await SendUpdateAsync(token, 999999, new
        {
            title = "x",
            category = "Other",
            price = 1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Product not found");
    }

    [Fact]
    public async Task UpdateProduct_TitleOmitted_LeavesTitleUnchanged()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            category = "Other",
            price = 1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("title").GetString().Should().Be($"{marker}-orig");
    }

    [Fact]
    public async Task UpdateProduct_TitleWhitespace_Returns400()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            title = "   ",
            category = "Other",
            price = 1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Title is required.");
    }

    [Fact]
    public async Task UpdateProduct_CategoryOmitted_LeavesCategoryUnchanged()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m, category: "Painting");
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            title = "x",
            price = 1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("category").GetString().Should().Be("Painting");
    }

    [Fact]
    public async Task UpdateProduct_CategoryInvalid_Returns400()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            title = "x",
            category = "Nonsense",
            price = 1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().StartWith("Category must be one of:");
    }

    [Fact]
    public async Task UpdateProduct_PriceOmitted_LeavesPriceUnchanged()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            title = "x",
            category = "Other"
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("price").GetDecimal().Should().Be(10m);
    }

    [Fact]
    public async Task UpdateProduct_PriceNegative_Returns400()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            title = "x",
            category = "Other",
            price = -1m
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("Price must not be negative.");
    }

    [Fact]
    public async Task UpdateProduct_ImagesUnchangedAfterUpdate()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-orig", price: 10m);
        var original = (await GetProductsByUserNameAsync(userName)).Single();
        var productId = original.GetProperty("id").GetInt32();
        var originalImageUrl = original.GetProperty("imageUrl").GetString();
        var originalImageUrls = original.GetProperty("imageUrls").EnumerateArray()
            .Select(e => e.GetString()).ToList();

        var updateResponse = await SendUpdateAsync(token, productId, new
        {
            title = $"{marker}-new",
            category = "Digital",
            price = 42m
        });

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("imageUrl").GetString().Should().Be(originalImageUrl);
        body.GetProperty("imageUrls").EnumerateArray()
            .Select(e => e.GetString()).Should().Equal(originalImageUrls);
    }

    [Fact]
    public async Task CreateProduct_NoStockFields_DefaultsToQuantity1HideListed()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        mine[0].GetProperty("quantity").GetInt32().Should().Be(1);
        mine[0].GetProperty("whenSoldOut").GetString().Should().Be("Hide");
        mine[0].GetProperty("isListed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task CreateProduct_QuantityZero_Returns400()
    {
        var (token, _) = await RegisterAsync();

        var form = new MultipartFormDataContent
        {
            { new StringContent("T"), "Title" },
            { new StringContent("1.00"), "Price" },
            { new StringContent("0"), "Quantity" }
        };
        AttachImage(form, "img.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task CreateProduct_QuantityNegative_Returns400()
    {
        var (token, _) = await RegisterAsync();

        var form = new MultipartFormDataContent
        {
            { new StringContent("T"), "Title" },
            { new StringContent("1.00"), "Price" },
            { new StringContent("-3"), "Quantity" }
        };
        AttachImage(form, "img.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task CreateProduct_InvalidWhenSoldOut_Returns400()
    {
        var (token, _) = await RegisterAsync();

        var form = new MultipartFormDataContent
        {
            { new StringContent("T"), "Title" },
            { new StringContent("1.00"), "Price" },
            { new StringContent("Nope"), "WhenSoldOut" }
        };
        AttachImage(form, "img.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().StartWith("WhenSoldOut must be one of:");
    }

    [Fact]
    public async Task CreateProduct_ValidStockFields_StoresThem()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        var form = new MultipartFormDataContent
        {
            { new StringContent($"{marker}-item"), "Title" },
            { new StringContent("1.00"), "Price" },
            { new StringContent("5"), "Quantity" },
            { new StringContent("BackSoon"), "WhenSoldOut" }
        };
        AttachImage(form, "img.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();

        var mine = await GetProductsByUserNameAsync(userName);
        mine.Should().HaveCount(1);
        mine[0].GetProperty("quantity").GetInt32().Should().Be(5);
        mine[0].GetProperty("whenSoldOut").GetString().Should().Be("BackSoon");
        mine[0].GetProperty("isListed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task UpdateProduct_OwnerCanUpdateStockFieldsOnly()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            quantity = 7,
            whenSoldOut = "PreOrder",
            isListed = false
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("quantity").GetInt32().Should().Be(7);
        body.GetProperty("whenSoldOut").GetString().Should().Be("PreOrder");
        body.GetProperty("isListed").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task UpdateProduct_NonOwnerStockUpdate_Returns403()
    {
        var (ownerToken, ownerName) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(ownerToken, title: $"{marker}-item", price: 10m);
        var productId = (await GetProductsByUserNameAsync(ownerName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(otherToken, productId, new
        {
            quantity = 0,
            isListed = false
        });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UpdateProduct_InvalidWhenSoldOut_Returns400()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            whenSoldOut = "Nope"
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().StartWith("WhenSoldOut must be one of:");
    }

    [Fact]
    public async Task UpdateProduct_NegativeQuantity_Returns400()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetProductsByUserNameAsync(userName)).Single().GetProperty("id").GetInt32();

        var response = await SendUpdateAsync(token, productId, new
        {
            quantity = -1
        });

        await AssertBadRequestWithMessageAsync(response);
    }

    [Fact]
    public async Task GetProducts_HiddenByIsListedFalse_IsExcludedFromListAndCount()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-visible", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-hidden", price: 20m);
        var mineAll = await GetUserProductsAsync(token);
        var hiddenId = mineAll.First(p => p.GetProperty("title").GetString() == $"{marker}-hidden")
            .GetProperty("id").GetInt32();

        var unlist = await SendUpdateAsync(token, hiddenId, new { isListed = false });
        unlist.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await _client.GetAsync($"/api/products?search={marker}&page=1&pageSize=50");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        response.Headers.TryGetValues("X-Total-Count", out var header).Should().BeTrue();
        int.Parse(header!.Single()).Should().Be(1);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetArrayLength().Should().Be(1);
        body[0].GetProperty("title").GetString().Should().Be($"{marker}-visible");
    }

    [Fact]
    public async Task GetProducts_HiddenByQuantityZeroAndHide_IsExcluded()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-visible", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-hidden", price: 20m);
        var mineAll = await GetUserProductsAsync(token);
        var hiddenId = mineAll.First(p => p.GetProperty("title").GetString() == $"{marker}-hidden")
            .GetProperty("id").GetInt32();

        var update = await SendUpdateAsync(token, hiddenId, new { quantity = 0, whenSoldOut = "Hide" });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var products = await GetProductsAsync($"?search={marker}");
        products.Should().HaveCount(1);
        products[0].GetProperty("title").GetString().Should().Be($"{marker}-visible");
    }

    [Fact]
    public async Task GetProductsByUserName_ExcludesHiddenProducts()
    {
        var (token, userName) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-visible", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-hidden", price: 20m);
        var mineAll = await GetUserProductsAsync(token);
        var hiddenId = mineAll.First(p => p.GetProperty("title").GetString() == $"{marker}-hidden")
            .GetProperty("id").GetInt32();

        var unlist = await SendUpdateAsync(token, hiddenId, new { isListed = false });
        unlist.StatusCode.Should().Be(HttpStatusCode.OK);

        var byName = await GetProductsByUserNameAsync(userName);
        byName.Should().HaveCount(1);
        byName[0].GetProperty("title").GetString().Should().Be($"{marker}-visible");
    }

    [Fact]
    public async Task GetUserProducts_IncludesHiddenProducts_NewestFirst()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-a", price: 10m);
        await CreateProductAsync(token, title: $"{marker}-b", price: 20m);
        await CreateProductAsync(token, title: $"{marker}-c", price: 30m);

        var all = await GetUserProductsAsync(token);
        var bId = all.First(p => p.GetProperty("title").GetString() == $"{marker}-b")
            .GetProperty("id").GetInt32();

        var hide = await SendUpdateAsync(token, bId, new { isListed = false });
        hide.StatusCode.Should().Be(HttpStatusCode.OK);

        var mine = await GetUserProductsAsync(token);
        mine.Select(p => p.GetProperty("title").GetString())
            .Should().Equal(new[] { $"{marker}-c", $"{marker}-b", $"{marker}-a" });
    }

    [Fact]
    public async Task GetProductById_HiddenProduct_Returns404ForNonOwnerAndAnonymous()
    {
        var (ownerToken, _) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(ownerToken, title: $"{marker}-hidden", price: 10m);
        var productId = (await GetUserProductsAsync(ownerToken)).Single().GetProperty("id").GetInt32();

        var hide = await SendUpdateAsync(ownerToken, productId, new { isListed = false });
        hide.StatusCode.Should().Be(HttpStatusCode.OK);

        var anon = await _client.GetAsync($"/api/products/{productId}");
        anon.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var otherReq = new HttpRequestMessage(HttpMethod.Get, $"/api/products/{productId}");
        otherReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
        var other = await _client.SendAsync(otherReq);
        other.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var ownerReq = new HttpRequestMessage(HttpMethod.Get, $"/api/products/{productId}");
        ownerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var owner = await _client.SendAsync(ownerReq);
        owner.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UpdateProduct_QuantityBackAbove0_MakesProductPublicAgain()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetUserProductsAsync(token)).Single().GetProperty("id").GetInt32();

        var hide = await SendUpdateAsync(token, productId, new { quantity = 0, whenSoldOut = "Hide" });
        hide.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetProductsAsync($"?search={marker}")).Should().BeEmpty();

        var unhide = await SendUpdateAsync(token, productId, new { quantity = 3 });
        unhide.StatusCode.Should().Be(HttpStatusCode.OK);

        var visible = await GetProductsAsync($"?search={marker}");
        visible.Should().HaveCount(1);
        visible[0].GetProperty("title").GetString().Should().Be($"{marker}-item");
    }

    [Fact]
    public async Task UpdateProduct_IsListedBackToTrue_MakesProductPublicAgain()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetUserProductsAsync(token)).Single().GetProperty("id").GetInt32();

        var hide = await SendUpdateAsync(token, productId, new { isListed = false });
        hide.StatusCode.Should().Be(HttpStatusCode.OK);
        (await GetProductsAsync($"?search={marker}")).Should().BeEmpty();

        var unhide = await SendUpdateAsync(token, productId, new { isListed = true });
        unhide.StatusCode.Should().Be(HttpStatusCode.OK);

        var visible = await GetProductsAsync($"?search={marker}");
        visible.Should().HaveCount(1);
    }

    [Theory]
    [InlineData("BackSoon")]
    [InlineData("PreOrder")]
    public async Task GetProducts_QuantityZeroWithBackSoonOrPreOrder_StaysPublic(string option)
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetUserProductsAsync(token)).Single().GetProperty("id").GetInt32();

        var update = await SendUpdateAsync(token, productId, new { quantity = 0, whenSoldOut = option });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var visible = await GetProductsAsync($"?search={marker}");
        visible.Should().HaveCount(1);
        visible[0].GetProperty("quantity").GetInt32().Should().Be(0);
        visible[0].GetProperty("whenSoldOut").GetString().Should().Be(option);
    }

    [Fact]
    public async Task DeleteProduct_WorksOnHiddenProduct()
    {
        var (token, _) = await RegisterAsync();
        var marker = NewMarker();
        await CreateProductAsync(token, title: $"{marker}-item", price: 10m);
        var productId = (await GetUserProductsAsync(token)).Single().GetProperty("id").GetInt32();

        var hide = await SendUpdateAsync(token, productId, new { isListed = false });
        hide.StatusCode.Should().Be(HttpStatusCode.OK);

        using var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/products/{productId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        (await GetUserProductsAsync(token)).Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteProduct_AsNonOwner_Returns403()
    {
        var (ownerToken, ownerName) = await RegisterAsync();
        var (otherToken, _) = await RegisterAsync();
        var marker = NewMarker();

        await CreateProductAsync(ownerToken, title: $"{marker}-orig", price: 10m);
        var productId = (await GetProductsByUserNameAsync(ownerName)).Single().GetProperty("id").GetInt32();

        using var req = new HttpRequestMessage(HttpMethod.Delete, $"/api/products/{productId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);

        var response = await _client.SendAsync(req);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.GetProperty("message").GetString().Should().Be("You are not authorized to delete this product.");
    }

    // ---- helpers ----

    private static string NewMarker() => $"m{Guid.NewGuid():N}"[..10];

    private async Task<HttpResponseMessage> SendUpdateAsync(string? token, int productId, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, $"/api/products/{productId}")
        {
            Content = JsonContent.Create(body)
        };
        if (token != null)
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return await _client.SendAsync(req);
    }

    private async Task<(string token, string userName)> RegisterAsync()
    {
        var userName = $"pr_{Guid.NewGuid():N}"[..20];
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

    private async Task CreateProductAsync(string token, string title, decimal price, string? category = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(title), "Title" },
            { new StringContent(price.ToString(System.Globalization.CultureInfo.InvariantCulture)), "Price" }
        };
        if (category != null)
        {
            form.Add(new StringContent(category), "Category");
        }
        AttachImage(form, $"{Guid.NewGuid():N}.jpg", "image/jpeg");

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/products") { Content = form };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(req);
        response.EnsureSuccessStatusCode();
    }

    private async Task<List<JsonElement>> GetProductsAsync(string queryString = "")
    {
        var response = await _client.GetAsync($"/api/products{queryString}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.ValueKind.Should().Be(JsonValueKind.Array);
        return body.EnumerateArray().ToList();
    }

    private async Task<List<JsonElement>> GetProductsByUserNameAsync(string userName)
    {
        var response = await _client.GetAsync($"/api/products/getProductsByUserName/{userName}");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.EnumerateArray().ToList();
    }

    private async Task<List<JsonElement>> GetUserProductsAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "/api/products/user");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await _client.SendAsync(req);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.EnumerateArray().ToList();
    }

    private static async Task AssertBadRequestWithMessageAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        body.TryGetProperty("message", out var message).Should().BeTrue();
        message.GetString().Should().NotBeNullOrWhiteSpace();
    }

    private static void AttachImage(MultipartFormDataContent form, string fileName, string contentType)
    {
        var bytes = Encoding.UTF8.GetBytes($"fake-{fileName}");
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(content, "ImageUrl", fileName);
    }
}
