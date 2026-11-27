using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing.Postgres;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

public sealed class ConventionTests : IClassFixture<ConventionTests.Fixture>
{
    private readonly Fixture _fixture;

    public ConventionTests(Fixture fixture) => _fixture = fixture;

    public sealed class Fixture : PostgresFixture, IAsyncLifetime
    {
        public ServiceProvider Services { get; private set; } = null!;

        public new async ValueTask InitializeAsync()
        {
            await base.InitializeAsync();
            await ExecuteAsOwnerAsync("""
                CREATE TABLE IF NOT EXISTS convention_gizmos (
                    id uuid PRIMARY KEY,
                    price numeric NOT NULL,
                    ulub_dzien date NOT NULL
                );
                GRANT SELECT, INSERT, UPDATE ON convention_gizmos TO mojekpir_app;
                """);

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:App"] = AppConnectionString,
            }).Build();
            var catalog = ModuleCatalog.Create(config, typeof(ConventionTests).Assembly);
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
            services.AddApplication(config, catalog);
            services.AddInfrastructure(config, catalog);
            Services = services.BuildServiceProvider();
        }

        public new async ValueTask DisposeAsync()
        {
            await Services.DisposeAsync();
            await base.DisposeAsync();
        }
    }

    public readonly record struct GizmoId(Guid Value) : IStronglyTypedId;

    public sealed class Gizmo(GizmoId id, decimal price, DateOnly ulubDzien) : Entity<GizmoId>(id)
    {
        public decimal Price { get; private set; } = price;

        public DateOnly UlubDzien { get; private set; } = ulubDzien;
    }

    internal sealed class GizmoConfiguration : Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<Gizmo>
    {
        public void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Gizmo> builder)
        {
            builder.ToTable("convention_gizmos");
            builder.HasKey(x => x.Id);
            builder.Property(x => x.Price).HasColumnName("price");
            builder.Property(x => x.UlubDzien).HasColumnName("ulub_dzien");
        }
    }

    private AppDbContext Db() => _fixture.Services.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    [Fact]
    public async Task Decimal_has_precision_18_2()
    {
        var entityType = Db().Model.FindEntityType(typeof(Gizmo))!;
        var property = entityType.FindProperty("Price")!;
        property.GetPrecision().ShouldBe(18);
        property.GetScale().ShouldBe(2);
    }

    [Fact]
    public async Task Strongly_typed_id_is_converted_and_date_only_roundtrips()
    {
        var id = new GizmoId(Guid.CreateVersion7());
        var expected = new DateOnly(2026, 3, 17);

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(new Gizmo(id, 12.34m, expected));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await db.Set<Gizmo>().SingleAsync(g => g.Id == id, TestContext.Current.CancellationToken);
            loaded.UlubDzien.ShouldBe(expected);
        }

        await using var connection = new NpgsqlConnection(_fixture.AppConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT id FROM convention_gizmos WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id.Value);
        (await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)).ShouldBe(id.Value);
    }

    [Fact]
    public async Task Concurrent_update_maps_to_error_conflict()
    {
        var id = new GizmoId(Guid.CreateVersion7());
        using (var scope = _fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(new Gizmo(id, 1m, new DateOnly(2026, 1, 1)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var scopeA = _fixture.Services.CreateScope();
        using var scopeB = _fixture.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<AppDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<AppDbContext>();
        var uowA = scopeA.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var uowB = scopeB.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var gizmoA = await dbA.Set<Gizmo>().SingleAsync(g => g.Id == id, TestContext.Current.CancellationToken);
        var gizmoB = await dbB.Set<Gizmo>().SingleAsync(g => g.Id == id, TestContext.Current.CancellationToken);

        await uowA.BeginAsync(TestContext.Current.CancellationToken);
        dbA.Entry(gizmoA).Property(nameof(Gizmo.Price)).CurrentValue = 2m;
        await uowA.CommitAsync(TestContext.Current.CancellationToken);

        await uowB.BeginAsync(TestContext.Current.CancellationToken);
        dbB.Entry(gizmoB).Property(nameof(Gizmo.Price)).CurrentValue = 3m;
        await Should.ThrowAsync<ConcurrencyConflictException>(() => uowB.CommitAsync(TestContext.Current.CancellationToken));
    }
}
