using Catalog.Application.Caching;
using Catalog.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ECommerce.API.UnitTests.Caching;

[TestClass]
public sealed class CatalogCachePoliciesTests
{
    private const string ProductDetailSection = "Caching:Policies:Catalog:ProductDetail";

    [TestMethod]
    public void ProductDetail_BindsBothExpirationsAndResolvesAsSingleton()
    {
        using var provider = BuildServiceProvider("00:00:42", "00:07:00");

        provider.GetRequiredService<IStartupValidator>().Validate();
        var policies = provider.GetRequiredService<CatalogCachePolicies>();

        using var scope = provider.CreateScope();
        Assert.AreSame(policies, scope.ServiceProvider.GetRequiredService<CatalogCachePolicies>());
        Assert.AreEqual(TimeSpan.FromSeconds(42), policies.ProductDetail.LocalExpiration);
        Assert.AreEqual(TimeSpan.FromMinutes(7), policies.ProductDetail.DistributedExpiration);
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow(null, "00:05:00")]
    [DataRow("00:00:30", null)]
    [DataRow("00:00:00", "00:05:00")]
    [DataRow("00:00:30", "-00:05:00")]
    [DataRow("00:05:00", "00:00:30")]
    public void StartupValidation_RejectsInvalidOrMissingExpirations(
        string? localExpiration,
        string? distributedExpiration)
    {
        using var provider = BuildServiceProvider(localExpiration, distributedExpiration);

        Assert.ThrowsExactly<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    private static ServiceProvider BuildServiceProvider(string? localExpiration, string? distributedExpiration)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Caching:Policies:Catalog:CategoryTree:LocalExpiration"] = "00:01:00",
            ["Caching:Policies:Catalog:CategoryTree:DistributedExpiration"] = "00:15:00"
        };

        if (localExpiration is not null)
            settings.Add($"{ProductDetailSection}:LocalExpiration", localExpiration);

        if (distributedExpiration is not null)
            settings.Add($"{ProductDetailSection}:DistributedExpiration", distributedExpiration);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddCatalogInfrastructure(configuration).BuildServiceProvider();
    }
}
