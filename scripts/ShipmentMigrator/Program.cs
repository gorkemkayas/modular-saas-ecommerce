using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Order.Infrastructure.DependencyInjection;
using Order.Infrastructure.Persistence;
using Shipment.Infrastructure.DependencyInjection;
using Shipment.Infrastructure.Persistence;

var repositoryRoot = Directory.GetCurrentDirectory();
var hostProjectPath = Path.Combine(repositoryRoot, "src", "Host", "ECommerce.API");
var userSecretsPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "Microsoft",
    "UserSecrets",
    "716d3c42-2c8e-4814-914e-b9e97da19bc3",
    "secrets.json");

var configuration = new ConfigurationBuilder()
    .SetBasePath(hostProjectPath)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile("appsettings.Development.json", optional: true)
    .AddJsonFile(userSecretsPath, optional: true)
    .AddEnvironmentVariables()
    .Build();

var services = new ServiceCollection();
services.AddLogging();
services.AddMediatR(options => options.RegisterServicesFromAssembly(typeof(Order.Application.AssemblyReference).Assembly));
services.AddOrderInfrastructure(configuration);
services.AddShipmentInfrastructure(configuration);

await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();
await ApplyMigrationAsync<OrderDbContext>("Order");
await ApplyMigrationAsync<ShipmentDbContext>("Shipment");

async Task ApplyMigrationAsync<TContext>(string moduleName) where TContext : DbContext
{
    var connectionString = configuration[$"Modules:{moduleName}:Database:ConnectionString"];
    if (string.IsNullOrWhiteSpace(connectionString) ||
        string.Equals(connectionString, "SET_VIA_USER_SECRETS", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException($"{moduleName} connection string is not configured.");
    }

    var context = scope.ServiceProvider.GetRequiredService<TContext>();

    var knownMigrations = context.Database.GetMigrations().ToArray();
    var appliedBefore = context.Database.GetAppliedMigrations().ToArray();
    var pendingBefore = context.Database.GetPendingMigrations().ToArray();

    Console.WriteLine($"{moduleName}: known={knownMigrations.Length}, appliedBefore={appliedBefore.Length}, pendingBefore={pendingBefore.Length}");
    foreach (var migration in pendingBefore)
    {
        Console.WriteLine($"{moduleName}: pending {migration}");
    }

    await context.Database.MigrateAsync();

    var appliedAfter = context.Database.GetAppliedMigrations().ToArray();
    Console.WriteLine($"{moduleName}: appliedAfter={appliedAfter.Length}");
}
