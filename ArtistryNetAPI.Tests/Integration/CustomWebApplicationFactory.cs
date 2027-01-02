using ArtistryNetAPI.Data;
using ArtistryNetAPI.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArtistryNetAPI.Tests.Integration;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = $"IntegrationTests_{Guid.NewGuid()}";

    public const string WebhookSecret = "whsec_test_secret_for_integration_tests";

    public FakePaymentGateway PaymentGateway { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var testSettings = new Dictionary<string, string?>
            {
                ["JwtSettings:Key"] = "integration-test-signing-key-32-bytes-minimum!!",
                ["JwtSettings:Issuer"] = "TestIssuer",
                ["JwtSettings:Audience"] = "TestAudience",
                ["JwtSettings:DurationInMinutes"] = "60",
                ["ConnectionStrings:DefaultConnection"] = "DoesNotMatter_OverriddenBelow",
                ["Frontend:BaseUrl"] = "http://localhost:5173",
                ["Stripe:SecretKey"] = "sk_test_ignored",
                ["Stripe:WebhookSecret"] = WebhookSecret
            };
            config.AddInMemoryCollection(testSettings);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));

            services.RemoveAll<IFileStorage>();
            services.AddSingleton<IFileStorage, InMemoryFileStorage>();

            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(PaymentGateway);
        });
    }
}

internal class InMemoryFileStorage : IFileStorage
{
    public Task<string> SaveAsync(IFormFile file, string subfolder)
    {
        var name = $"{Guid.NewGuid():N}_{Path.GetFileName(file.FileName)}";
        return Task.FromResult(name);
    }
}
