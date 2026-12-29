using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Zabezpieczenia wydajności z ADR-106: bufor reguł i jedno połączenie na zapytanie.</summary>
public sealed class WydajnoscOdczytuTests(PgFixture pg) : IClassFixture<PgFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Licznik : DbConnectionInterceptor
    {
        public int Otwarcia { get; private set; }

        public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Otwarcia++;
            return Task.CompletedTask;
        }
    }

    private sealed record Zapytanie : IQuery<int>, ITenantScoped;

    [BezWspolnegoPolaczenia]
    private sealed record ZapytanieZewnetrzne : IQuery<int>, ITenantScoped;

    private sealed record ZapytanieBezFirmy : IQuery<int>;

    private async Task<(int Otwarcia, bool Zamkniete)> WykonajAsync<T>(T zapytanie, bool blad = false)
        where T : IQuery<int>
    {
        var licznik = new Licznik();
        await using var kontekst = Kontekst(licznik);
        var behavior = new PolaczenieZapytaniaBehavior<T, Result<int>>(kontekst);
        async Task<Result<int>> Handler()
        {
            for (var i = 0; i < 3; i++)
            {
                await kontekst.Database.ExecuteSqlRawAsync("SELECT 1", Ct);
            }

            return blad ? throw new InvalidOperationException("test") : 1;
        }

        if (blad)
        {
            await Should.ThrowAsync<InvalidOperationException>(() => behavior.Handle(zapytanie, Handler, Ct));
        }
        else
        {
            (await behavior.Handle(zapytanie, Handler, Ct)).Value.ShouldBe(1);
        }

        return (licznik.Otwarcia, kontekst.Database.GetDbConnection().State == System.Data.ConnectionState.Closed);
    }

    private AppDbContext Kontekst(params IInterceptor[] interceptory) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(pg.AppConnectionString).UseSnakeCaseNamingConvention().AddInterceptors(interceptory).Options,
        new ModelAssemblies([typeof(AppDbContext).Assembly]));

    [Fact]
    public async Task Zapytanie_firmy_uzywa_jednego_polaczenia_i_oddaje_je_takze_po_bledzie()
    {
        (await WykonajAsync(new Zapytanie())).ShouldBe((1, true));
        (await WykonajAsync(new Zapytanie(), blad: true)).ShouldBe((1, true));
    }

    [Fact]
    public async Task Zapytanie_do_uslugi_zewnetrznej_i_bez_firmy_nie_trzyma_polaczenia()
    {
        (await WykonajAsync(new ZapytanieZewnetrzne())).ShouldBe((3, true));
        (await WykonajAsync(new ZapytanieBezFirmy())).ShouldBe((3, true));
    }

    [Theory]
    [InlineData(60, false)]
    [InlineData(0, true)]
    public async Task Reguly_sa_buforowane_na_czas_z_konfiguracji(int bufor, bool widacNowaOdRazu)
    {
        var klucz = $"test.bufor{bufor}";
        using var cache = new MemoryCache(new MemoryCacheOptions());
        await using var kontekst = Kontekst();
        var store = new RuleStore(kontekst, cache, Options.Create(new RuleOptions { BuforSekundy = bufor }));
        (await store.ListAsync(klucz, Ct)).ShouldBeEmpty();

        await RuleDataSeeder.SeedFilesAsync(
            pg.OwnerConnectionString,
            [("plik.json", $$"""[{"klucz":"{{klucz}}","wartosc":1,"obowiazujeOd":"2025-01-01","zrodlo":{"url":"u","akt":"a","jednostka":"j"},"status":"Niezweryfikowana"}]""")],
            Ct);

        (await store.ListAsync(klucz, Ct)).Count.ShouldBe(widacNowaOdRazu ? 1 : 0);
        cache.Clear();
        (await store.ListAsync(klucz, Ct)).Count.ShouldBe(1);
    }
}
