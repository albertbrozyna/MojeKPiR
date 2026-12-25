using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing.Postgres;
using Npgsql;

namespace MojeKpir.Infrastructure.IntegrationTests;

public sealed class EncryptionTests : IClassFixture<EncryptionTests.Fixture>
{
    private readonly Fixture _fixture;

    public EncryptionTests(Fixture fixture) => _fixture = fixture;

    public sealed class Fixture : PostgresFixture, IAsyncLifetime
    {
        public ServiceProvider Services { get; private set; } = null!;

        public string KeyPath { get; } = Path.Combine(Path.GetTempPath(), "mojekpir-enc-" + Guid.CreateVersion7().ToString("N"), "kek.bin");

        public new async ValueTask InitializeAsync()
        {
            await base.InitializeAsync();
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:App"] = AppConnectionString,
                ["Keys:Local:Path"] = KeyPath,
            }).Build();
            var catalog = ModuleCatalog.Create(config, typeof(EncryptionTests).Assembly);
            var services = new ServiceCollection();
            services.AddLogging(b => b.SetMinimumLevel(LogLevel.None));
            services.AddApplication(config, catalog);
            services.AddInfrastructure(config, catalog);
            services.AddSingleton<IReencryptable, FakeReencryptable>();
            Services = services.BuildServiceProvider();
        }

        public new async ValueTask DisposeAsync()
        {
            await Services.DisposeAsync();
            await base.DisposeAsync();
        }
    }

    private sealed class FakeReencryptable : IReencryptable
    {
        public int Remaining { get; set; }

        public string Name => "fake";

        public IReadOnlyCollection<string> Kolumny => [];

        public Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
        {
            var done = Math.Min(batchSize, Remaining);
            Remaining -= done;
            return Task.FromResult(done);
        }
    }

    private IFieldEncryptor Encryptor => _fixture.Services.GetRequiredService<IFieldEncryptor>();

    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    [Fact]
    public async Task Round_trip_i_wartosc_zaszyfrowana_nie_zawiera_jawnego_tekstu()
    {
        var ctx = new EncryptionContext(NewTenant(), "konto-bankowe", "rec-1");

        var protectedValue = await Encryptor.EncryptAsync("PL61109010140000071219812874", ctx, TestContext.Current.CancellationToken);

        protectedValue.ShouldStartWith("v1.1.");
        protectedValue.ShouldNotContain("PL61");
        (await Encryptor.DecryptAsync(protectedValue, ctx, TestContext.Current.CancellationToken)).ShouldBe("PL61109010140000071219812874");
        var second = await Encryptor.EncryptAsync("PL61109010140000071219812874", ctx, TestContext.Current.CancellationToken);
        second.ShouldNotBe(protectedValue);
    }

    [Fact]
    public async Task Inny_tenant_cel_lub_rekord_oraz_modyfikacja_powoduja_blad()
    {
        var tenant = NewTenant();
        var ctx = new EncryptionContext(tenant, "totp", "u1");
        var protectedValue = await Encryptor.EncryptAsync("sekret", ctx, TestContext.Current.CancellationToken);

        await Should.ThrowAsync<CryptographicException>(() => Encryptor.DecryptAsync(protectedValue, ctx with { Tenant = NewTenant() }, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<CryptographicException>(() => Encryptor.DecryptAsync(protectedValue, ctx with { Purpose = "inny" }, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<CryptographicException>(() => Encryptor.DecryptAsync(protectedValue, ctx with { RecordId = "u2" }, TestContext.Current.CancellationToken));

        var parts = protectedValue.Split('.');
        var tampered = $"{parts[0]}.{parts[1]}.{parts[2]}.{(parts[3][0] == 'A' ? 'B' : 'A')}{parts[3][1..]}";
        await Should.ThrowAsync<CryptographicException>(() => Encryptor.DecryptAsync(tampered, ctx, TestContext.Current.CancellationToken));
        await Should.ThrowAsync<CryptographicException>(() => Encryptor.DecryptAsync("v1.1.zly", ctx, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Rotacja_DEK_nowe_dane_ida_nowa_wersja_a_stare_pozostaja_czytelne()
    {
        var tenant = NewTenant();
        var ctx = new EncryptionContext(tenant, "cel", "r");
        var old = await Encryptor.EncryptAsync("stare", ctx, TestContext.Current.CancellationToken);
        var rotation = _fixture.Services.GetRequiredService<IDekRotation>();

        (await rotation.RotateAsync(tenant, TestContext.Current.CancellationToken)).ShouldBe(2);
        var fresh = await Encryptor.EncryptAsync("nowe", ctx, TestContext.Current.CancellationToken);

        fresh.ShouldStartWith("v1.2.");
        (await Encryptor.DecryptAsync(old, ctx, TestContext.Current.CancellationToken)).ShouldBe("stare");
        (await Encryptor.DecryptAsync(fresh, ctx, TestContext.Current.CancellationToken)).ShouldBe("nowe");
        (await Encryptor.NeedsReencryptionAsync(old, tenant, TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await Encryptor.NeedsReencryptionAsync(fresh, tenant, TestContext.Current.CancellationToken)).ShouldBeFalse();
    }

    [Fact]
    public async Task Klucze_w_bazie_sa_owiniete_a_DEK_tenantow_roznia_sie()
    {
        var a = NewTenant();
        var b = NewTenant();
        var blindA = await _fixture.Services.GetRequiredService<IBlindIndexer>().ComputeAsync("x", "p", a, TestContext.Current.CancellationToken);
        var blindB = await _fixture.Services.GetRequiredService<IBlindIndexer>().ComputeAsync("x", "p", b, TestContext.Current.CancellationToken);

        blindA.ShouldNotBe(blindB);
        var wrapped = new List<byte[]>();
        foreach (var tenant in new[] { a, b })
        {
            await using var owner = new NpgsqlConnection(_fixture.OwnerConnectionString);
            await owner.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand(
                "SELECT set_config('app.current_tenant', @t, false); ", owner);
            command.Parameters.AddWithValue("t", tenant.Value.ToString());
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await using var select = new NpgsqlCommand("SELECT zaszyfrowany_dek FROM encryption_keys WHERE tenant_id = @t", owner);
            select.Parameters.AddWithValue("t", tenant.Value);
            wrapped.Add((byte[])(await select.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
        }

        wrapped[0].ShouldNotBe(wrapped[1]);
        wrapped.ShouldAllBe(w => w.Length == 12 + 32 + 16);
        File.Exists(_fixture.KeyPath).ShouldBeTrue();
        File.ReadAllText(_fixture.KeyPath).ShouldNotContain("\"Keys\"");
    }

    [Fact]
    public async Task Blind_index_jest_deterministyczny_per_tenant_i_cel_i_stabilny_po_rotacji()
    {
        var tenant = NewTenant();
        var indexer = _fixture.Services.GetRequiredService<IBlindIndexer>();

        var first = await indexer.ComputeAsync("jan@example.com", "email", tenant, TestContext.Current.CancellationToken);
        await _fixture.Services.GetRequiredService<IDekRotation>().RotateAsync(tenant, TestContext.Current.CancellationToken);

        (await indexer.ComputeAsync("jan@example.com", "email", tenant, TestContext.Current.CancellationToken)).ShouldBe(first);
        (await indexer.ComputeAsync("jan@example.com", "inny-cel", tenant, TestContext.Current.CancellationToken)).ShouldNotBe(first);
        (await indexer.ComputeAsync("ala@example.com", "email", tenant, TestContext.Current.CancellationToken)).ShouldNotBe(first);
    }

    [Fact]
    public async Task Runner_reszyfrowania_przetwarza_wszystkie_partie()
    {
        var fake = _fixture.Services.GetServices<IReencryptable>().OfType<FakeReencryptable>().Single();
        fake.Remaining = 25;
        using var scope = _fixture.Services.CreateScope();

        var total = await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunAsync(NewTenant(), 10, TestContext.Current.CancellationToken);

        total.ShouldBe(25);
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Current.ShouldNotBeNull();
    }
}

public sealed class TotpTests
{
    // RFC 6238, dodatek B (SHA-1): sekret ASCII "12345678901234567890"; kod 6-cyfrowy to ostatnie 6 cyfr 8-cyfrowych wektorów.
    private const string Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    private static MojeKpir.Application.Identity.Mfa.ITotp Totp()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:App"] = "Host=x" }).Build();
        services.AddLogging();
        services.AddApplication(config, ModuleCatalog.Create(config, typeof(TotpTests).Assembly));
        services.AddInfrastructure(config, ModuleCatalog.Create(config, typeof(TotpTests).Assembly));
        return services.BuildServiceProvider().GetRequiredService<MojeKpir.Application.Identity.Mfa.ITotp>();
    }

    [Theory]
    [InlineData(59, "287082", 1)]
    [InlineData(1111111109, "081804", 37037036)]
    [InlineData(1234567890, "005924", 41152263)]
    [InlineData(2000000000, "279037", 66666666)]
    public void Wektory_RFC_6238(long unix, string code, long step)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(unix);

        Totp().Verify(Secret, code, at).ShouldBe(step);
        Totp().Verify(Secret, code, at.AddSeconds(30)).ShouldBe(step); // tolerancja ±1 krok
        Totp().Verify(Secret, code, at.AddSeconds(90)).ShouldBeNull();
        Totp().Verify(Secret, "12345", at).ShouldBeNull();
        Totp().Verify(Secret, "abcdef", at).ShouldBeNull();
    }
}
