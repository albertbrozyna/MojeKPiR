using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Przelewy;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Wyciagi;

namespace MojeKpir.Infrastructure.Przelewy;

internal static class PrzelewyInfrastructureExtensions
{
    public static IServiceCollection AddPrzelewyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPaczkiPrzelewowRepository, PaczkiPrzelewowRepository>();
        services.AddSingleton<IReencryptable, PozycjePaczekReencryptor>();
        services.AddSingleton<IReencryptable, PlikiPaczekReencryptor>();
        services.AddSingleton<IReencryptable, UstawieniaPrzelewowReencryptor>();
        return services;
    }
}

internal sealed class PaczkaPrzelewowConfiguration : IEntityTypeConfiguration<PaczkaPrzelewow>
{
    public void Configure(EntityTypeBuilder<PaczkaPrzelewow> builder)
    {
        builder.ToTable("paczki_przelewow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(PaczkaPrzelewow.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Format).HasMaxLength(PaczkaPrzelewow.MaksymalnaDlugoscFormatu);
        builder.Property(x => x.Stan).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Suma).HasPrecision(18, 2);
        builder.Property(x => x.NazwaPliku).HasMaxLength(100);
        builder.Property(x => x.SkrotPliku).HasMaxLength(64);
        builder.Property(x => x.PowodAnulowania).HasMaxLength(PaczkaPrzelewow.MaksymalnaDlugoscPowodu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasMany(x => x.Pozycje).WithOne().HasForeignKey(x => x.PaczkaId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Pozycje).HasField("_pozycje").UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.HasIndex(x => new { x.TenantId, x.UtworzonoO, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.DataRealizacji });
        builder.HasIndex(x => x.TenantId).HasFilter("stan IN ('Robocza', 'Zweryfikowana', 'Wygenerowana')").HasDatabaseName("ix_paczki_przelewow_otwarte");
    }
}

internal sealed class PozycjaPaczkiConfiguration : IEntityTypeConfiguration<PozycjaPaczki>
{
    public void Configure(EntityTypeBuilder<PozycjaPaczki> builder)
    {
        builder.ToTable("paczki_pozycje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasMaxLength(40);
        builder.Property(x => x.OdbiorcaNazwa).HasMaxLength(PozycjaPaczki.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.OdbiorcaAdres1).HasMaxLength(300);
        builder.Property(x => x.OdbiorcaAdres2).HasMaxLength(300);
        builder.Property(x => x.OdbiorcaNip).HasMaxLength(10);
        builder.Property(x => x.RachunekZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.RachunekMaskowany).HasMaxLength(40);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.KwotaVat).HasPrecision(18, 2);
        builder.Property(x => x.Tytul).HasMaxLength(PozycjaPaczki.MaksymalnaDlugoscTytulu);
        builder.Property(x => x.NumerDokumentu).HasMaxLength(PozycjaPaczki.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Symbol).HasMaxLength(20);
        builder.Property(x => x.Okres).HasMaxLength(7);
        builder.Property<List<WynikSprawdzeniaPrzelewu>>("_wyniki").HasColumnName("wyniki").HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, ParowanieJson.Opcje), s => JsonSerializer.Deserialize<List<WynikSprawdzeniaPrzelewu>>(s, ParowanieJson.Opcje)!,
            ParowanieJson.Porownywacz<List<WynikSprawdzeniaPrzelewu>>());
        builder.Ignore(x => x.Wyniki);
        builder.Ignore(x => x.RyzykaDoAkceptacji);
        builder.Ignore(x => x.WymagaPotwierdzenia);
        builder.OwnsOne(x => x.Akceptacja, a =>
        {
            a.Property(x => x.UzytkownikId).HasColumnName("akceptacja_uzytkownik_id");
            a.Property(x => x.O).HasColumnName("akceptacja_o");
            a.Property(x => x.Uzasadnienie).HasColumnName("akceptacja_uzasadnienie").HasMaxLength(PozycjaPaczki.MaksymalnaDlugoscUzasadnienia);
            a.Property(x => x.Kody).HasColumnName("akceptacja_kody").HasColumnType("jsonb").HasConversion(
                v => JsonSerializer.Serialize(v, ParowanieJson.Opcje), s => JsonSerializer.Deserialize<IReadOnlyList<string>>(s, ParowanieJson.Opcje)!,
                ParowanieJson.Porownywacz<IReadOnlyList<string>>());
        });
        builder.HasIndex(x => new { x.TenantId, x.RozrachunekId });

        // Jedna zapłata należy najwyżej do jednej pozycji — także przy równoległym oznaczaniu paczek.
        builder.HasIndex(x => new { x.TenantId, x.ZapisId }).IsUnique().HasFilter("zapis_id IS NOT NULL").HasDatabaseName("ux_paczki_pozycje_zapis");
    }
}

internal sealed class PlikPaczkiConfiguration : IEntityTypeConfiguration<PlikPaczki>
{
    public void Configure(EntityTypeBuilder<PlikPaczki> builder)
    {
        builder.ToTable("paczki_pliki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TrescZaszyfrowana).HasColumnType("text");
        builder.HasOne<PaczkaPrzelewow>().WithMany().HasForeignKey(x => x.PaczkaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.PaczkaId }).IsUnique();
    }
}

internal sealed class UstawieniaPrzelewowConfiguration : IEntityTypeConfiguration<UstawieniaPrzelewow>
{
    public void Configure(EntityTypeBuilder<UstawieniaPrzelewow> builder)
    {
        builder.ToTable("przelewy_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.RachunekZusZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.RachunekZusMaskowany).HasMaxLength(40);
        builder.Property(x => x.Dane).HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, ParowanieJson.Opcje), s => JsonSerializer.Deserialize<DaneUstawienPrzelewow>(s, ParowanieJson.Opcje)!, ParowanieJson.Porownywacz<DaneUstawienPrzelewow>());
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_przelewy_ustawienia_firma");
    }
}

internal sealed class PaczkiPrzelewowRepository(AppDbContext db) : IPaczkiPrzelewowRepository
{
    private static readonly StanPaczki[] Otwarte = [StanPaczki.Robocza, StanPaczki.Zweryfikowana, StanPaczki.Wygenerowana];

    public void Add(PaczkaPrzelewow paczka) => db.Set<PaczkaPrzelewow>().Add(paczka);

    public void Add(PlikPaczki plik) => db.Set<PlikPaczki>().Add(plik);

    public void Add(UstawieniaPrzelewow ustawienia) => db.Set<UstawieniaPrzelewow>().Add(ustawienia);

    public async Task<PaczkaPrzelewow?> GetAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken) =>
        await db.Set<PaczkaPrzelewow>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<PaczkaPrzelewow?> DoZmianyAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM paczki_przelewow WHERE id = {id.Value} FOR UPDATE", cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PaczkaPrzelewow>> SzukajAsync(KryteriaPaczek kryteria, CancellationToken cancellationToken)
    {
        var q = db.Set<PaczkaPrzelewow>().AsNoTracking().IgnoreAutoIncludes();
        if (kryteria.Stan is { } s && Enum.TryParse<StanPaczki>(s, out var stan))
        {
            q = q.Where(p => p.Stan == stan);
        }

        if (kryteria.Od is { } od)
        {
            q = q.Where(p => p.DataRealizacji >= od);
        }

        if (kryteria.Do is { } @do)
        {
            q = q.Where(p => p.DataRealizacji <= @do);
        }

        if (!string.IsNullOrEmpty(kryteria.Fraza))
        {
            var wzorzec = "%" + kryteria.Fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(p => EF.Functions.ILike(p.Nazwa!, wzorzec) || p.Pozycje.Any(x => EF.Functions.ILike(x.OdbiorcaNazwa, wzorzec) || EF.Functions.ILike(x.Tytul!, wzorzec)));
        }

        var sortowane = (kryteria.Sortowanie, kryteria.Malejaco) switch
        {
            ("dataRealizacji", true) => q.OrderByDescending(p => p.DataRealizacji).ThenByDescending(p => p.Id),
            ("dataRealizacji", false) => q.OrderBy(p => p.DataRealizacji).ThenBy(p => p.Id),
            ("suma", true) => q.OrderByDescending(p => p.Suma).ThenByDescending(p => p.Id),
            ("suma", false) => q.OrderBy(p => p.Suma).ThenBy(p => p.Id),
            (_, true) => q.OrderByDescending(p => p.UtworzonoO).ThenByDescending(p => p.Id),
            _ => q.OrderBy(p => p.UtworzonoO).ThenBy(p => p.Id),
        };
        return await sortowane.Skip(kryteria.Pominiecie).Take(kryteria.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlikPaczki?> PlikAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken) =>
        await db.Set<PlikPaczki>().AsNoTracking().FirstOrDefaultAsync(p => p.PaczkaId == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PrzelewInnejPaczki>> InneOtwarteAsync(PaczkaPrzelewowId pomin, CancellationToken cancellationToken) =>
        await (from p in db.Set<PaczkaPrzelewow>()
               join x in db.Set<PozycjaPaczki>() on p.Id equals x.PaczkaId
               where p.Id != pomin && Otwarte.Contains(p.Stan)
               orderby p.DataRealizacji, p.Id, x.Lp
               select new PrzelewInnejPaczki(p.Id.Value, p.Nazwa, p.DataRealizacji, p.Stan, x.Rodzaj, x.RozrachunekId, x.Symbol, x.Okres, x.Kwota)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task ZablokujRozrachunkiAsync(IReadOnlyCollection<Guid> rozrachunki, CancellationToken cancellationToken)
    {
        if (rozrachunki.Count > 0)
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM rozrachunki WHERE id = ANY({rozrachunki.ToArray()}) ORDER BY id FOR UPDATE", cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlySet<Guid>> ZajeteZapisyAsync(IReadOnlyCollection<Guid> zapisy, CancellationToken cancellationToken) =>
        zapisy.Count == 0
            ? new HashSet<Guid>()
            : await db.Set<PozycjaPaczki>().Where(p => p.ZapisId != null && zapisy.Contains(p.ZapisId.Value)).Select(p => p.ZapisId!.Value).ToHashSetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<UstawieniaPrzelewow?> UstawieniaAsync(CancellationToken cancellationToken) =>
        await db.Set<UstawieniaPrzelewow>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Wspólny przebieg ponownego szyfrowania po rotacji klucza firmy.</summary>
internal abstract class PrzelewyReencryptor<T>(IServiceScopeFactory scopes) : IReencryptable
    where T : class
{
    public abstract string Name { get; }

    public abstract IReadOnlyCollection<string> Kolumny { get; }

    protected abstract (string? Szyfrogram, EncryptionContext Kontekst) Pole(T encja, TenantId tenant);

    protected abstract void Podmien(T encja, string szyfrogram);

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var zrobione = 0;
        foreach (var encja in await db.Set<T>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            var (szyfrogram, kontekst) = Pole(encja, tenant);
            if (zrobione >= batchSize || szyfrogram is null || !await encryptor.NeedsReencryptionAsync(szyfrogram, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var jawne = await encryptor.DecryptAsync(szyfrogram, kontekst, cancellationToken).ConfigureAwait(false);
            Podmien(encja, await encryptor.EncryptAsync(jawne, kontekst, cancellationToken).ConfigureAwait(false));
            zrobione++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return zrobione;
    }
}

internal sealed class PozycjePaczekReencryptor(IServiceScopeFactory scopes) : PrzelewyReencryptor<PozycjaPaczki>(scopes)
{
    public override string Name => PrzelewySupport.PurposeRachunek;

    public override IReadOnlyCollection<string> Kolumny => ["paczki_pozycje.rachunek_zaszyfrowany"];

    protected override (string? Szyfrogram, EncryptionContext Kontekst) Pole(PozycjaPaczki encja, TenantId tenant) => (encja.RachunekZaszyfrowany, PrzelewySupport.Rachunek(tenant, encja.Id.Value));

    protected override void Podmien(PozycjaPaczki encja, string szyfrogram) => encja.PodmienSzyfrogram(szyfrogram);
}

internal sealed class PlikiPaczekReencryptor(IServiceScopeFactory scopes) : PrzelewyReencryptor<PlikPaczki>(scopes)
{
    public override string Name => PrzelewySupport.PurposePlik;

    public override IReadOnlyCollection<string> Kolumny => ["paczki_pliki.tresc_zaszyfrowana"];

    protected override (string? Szyfrogram, EncryptionContext Kontekst) Pole(PlikPaczki encja, TenantId tenant) => (encja.TrescZaszyfrowana, PrzelewySupport.Plik(tenant, encja.Id.Value));

    protected override void Podmien(PlikPaczki encja, string szyfrogram) => encja.PodmienSzyfrogram(szyfrogram);
}

internal sealed class UstawieniaPrzelewowReencryptor(IServiceScopeFactory scopes) : PrzelewyReencryptor<UstawieniaPrzelewow>(scopes)
{
    public override string Name => PrzelewySupport.PurposeZus;

    public override IReadOnlyCollection<string> Kolumny => ["przelewy_ustawienia.rachunek_zus_zaszyfrowany"];

    protected override (string? Szyfrogram, EncryptionContext Kontekst) Pole(UstawieniaPrzelewow encja, TenantId tenant) => (encja.RachunekZusZaszyfrowany, PrzelewySupport.Zus(tenant, encja.Id.Value));

    protected override void Podmien(UstawieniaPrzelewow encja, string szyfrogram) => encja.PodmienSzyfrogram(szyfrogram);
}
