using System.Text.Json;
using Catalog.Contracts.IntegrationEvents;
using Catalog.Domain.Entities;
using Catalog.Domain.Enums;
using Catalog.Domain.ValueObjects;
using Catalog.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Catalog.Infrastructure.IntegrationTests.ReadServices;

public sealed partial class CatalogCacheIntegrationTests
{
    [TestMethod]
    public async Task ProductChanges_StageEachKindWithTheOwningStoreAndProduct()
    {
        await using var provider = BuildProvider("00:01:00", "00:05:00");
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var store = Guid.NewGuid();
        var product = Product.CreateVariant(store, "Keyboard", Slug.Create("keyboard"));
        var category = Category.Create(store, "Hardware", Slug.Create("hardware"));
        var attribute = AttributeDefinition.Create(store, "Color", AttributeCode.Create("color"), AttributeDataType.String);
        db.AddRange(product, category, attribute);
        await db.SaveChangesAsync();

        product.UpdateDetails("Mechanical keyboard", null, null);
        product.ChangeBrand(null);
        product.ChangeSlug(Slug.Create("mechanical-keyboard"));
        product.AssignCategories([category.Id]);
        product.SetProductAttributeValue(attribute.Id, "blue");
        product.SetProductAttributeValue(attribute.Id, "green");
        product.AddVariant(Sku.Create("KEY-2"), "Green", 0, []);
        product.AddMedia(MediaType.Image, "https://example.org/keyboard.jpg", null, true, 0);
        product.Activate();
        await db.SaveChangesAsync();
        product.Publish();
        await db.SaveChangesAsync();
        product.Unpublish();
        await db.SaveChangesAsync();
        product.Archive();
        await db.SaveChangesAsync();
        await db.SaveChangesAsync();

        var rows = await db.OutboxMessages.AsNoTracking()
            .Where(x => x.StoreId == store && x.EventType == ProductChangedIntegrationEvent.EventType)
            .ToListAsync();
        var kinds = new List<ProductChangeKind>();
        foreach (var row in rows)
        {
            var change = JsonSerializer.Deserialize<ProductChangedIntegrationEvent>(row.Payload, JsonSerializerOptions.Web)!;
            Assert.AreEqual(row.EventType, row.RoutingKey);
            Assert.AreEqual(row.Id, change.Id);
            Assert.AreEqual(store, change.StoreId);
            Assert.AreEqual(product.Id, change.ProductId);
            kinds.Add(change.Kind);
        }
        CollectionAssert.AreEquivalent(Enum.GetValues<ProductChangeKind>(), kinds);
    }
}
