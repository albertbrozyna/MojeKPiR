using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using QRCoder;

namespace MojeKpir.Infrastructure.Ksef;

public static class KsefInfrastructureExtensions
{
    /// <summary>Limit odpowiedzi KSeF: UPO i lista faktur sesji mieszczą się z dużym zapasem.</summary>
    private const long MaksOdpowiedz = 16L * 1024 * 1024;

    public static IServiceCollection AddKsefInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IKsefRepository, KsefRepository>();
        services.AddScoped<IKsefZakupyRepository, KsefZakupyRepository>();
        services.AddScoped<IUzgodnienieKsefRepository, UzgodnienieKsefRepository>();
        services.AddScoped<IKsefZakupyGateway, KsefHttpGateway>();
        services.AddScoped<ISejfKsef, SejfKsef>();
        services.AddScoped<IKsefOfflineRepository, KsefOfflineRepository>();
        services.AddScoped<ISejfCertyfikatuOffline, SejfCertyfikatuOffline>();
        services.AddSingleton<IReencryptable, CertyfikatOfflineReencryptor>();
        services.AddSingleton<IKodQr, KodQrPng>();
        services.AddSingleton<IReencryptable, PoswiadczeniaKsefReencryptor>();
        services.AddSingleton<IValidateOptions<KsefOptions>, AtrapaKsefValidator>();
        services.AddSingleton<TokenyKsef>();
        services.AddSingleton<KluczeKsef>();
        services.AddSingleton<SerwerAtrapyKsef>();
        services.AddScoped<IKsefGateway, KsefHttpGateway>();
        services.AddHttpClient(KsefHttpGateway.Klient, (sp, client) =>
            {
                client.Timeout = TimeSpan.FromSeconds(sp.GetRequiredService<IOptions<KsefOptions>>().Value.TimeoutSekundy);
                client.MaxResponseContentBufferSize = MaksOdpowiedz;
                client.DefaultRequestHeaders.Add("X-Error-Format", "problem-details");
            })
            .RedactLoggedHeaders(_ => true)
            .ConfigurePrimaryHttpMessageHandler(sp => sp.GetRequiredService<IOptions<KsefOptions>>().Value.Atrapa
                ? new AtrapaKsefHandler(sp.GetRequiredService<SerwerAtrapyKsef>())
                : new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) });
        return services;
    }
}

/// <summary>Atrapa „przyjmuje” faktury bez żadnego skutku — na produkcyjnej instalacji byłaby złudzeniem wysyłki.</summary>
internal sealed class AtrapaKsefValidator(IHostEnvironment srodowisko) : IValidateOptions<KsefOptions>
{
    public ValidateOptionsResult Validate(string? name, KsefOptions options) => options.Atrapa && srodowisko.IsProduction()
        ? ValidateOptionsResult.Fail("Ksef:Atrapa jest niedozwolona w środowisku Production.")
        : ValidateOptionsResult.Success;
}

internal sealed class KodQrPng : IKodQr
{
    public byte[] Png(string tresc)
    {
        // Poziom M: czytelny po wydruku i skanowaniu; margines należy do kodu.
        using var generator = new QRCodeGenerator();
        using var dane = generator.CreateQrCode(tresc, QRCodeGenerator.ECCLevel.M);
        using var kod = new PngByteQRCode(dane);
        return kod.GetGraphic(8);
    }
}

internal sealed class PolaczenieKsefConfiguration : IEntityTypeConfiguration<PolaczenieKsef>
{
    public void Configure(EntityTypeBuilder<PolaczenieKsef> builder)
    {
        builder.ToTable("ksef_polaczenia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Metoda).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Nip).HasMaxLength(10);
        builder.Property(x => x.OpisBledu).HasMaxLength(PolaczenieKsef.MaksOpisuBledu);
        builder.ComplexProperty(x => x.Poswiadczenie, p =>
        {
            p.Property(x => x.Odcisk).HasMaxLength(64);
            p.Property(x => x.Podmiot).HasMaxLength(500);
        });
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_ksef_polaczenia_firma");
    }
}

internal sealed class SesjaKsefConfiguration : IEntityTypeConfiguration<SesjaKsef>
{
    public void Configure(EntityTypeBuilder<SesjaKsef> builder)
    {
        builder.ToTable("ksef_sesje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Referencja).HasMaxLength(64);
        builder.Property(x => x.OpisStatusu).HasMaxLength(PolaczenieKsef.MaksOpisuBledu);
        builder.Ignore(x => x.Zakonczona);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.OtwartaO });
    }
}

internal sealed class WysylkaKsefConfiguration : IEntityTypeConfiguration<WysylkaKsef>
{
    public void Configure(EntityTypeBuilder<WysylkaKsef> builder)
    {
        builder.ToTable("ksef_wysylki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.NumerFaktury).HasMaxLength(256);
        builder.Property(x => x.NipSprzedawcy).HasMaxLength(10);
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.ComplexProperty(x => x.Formularz, f =>
        {
            f.Property(x => x.KodSystemowy).HasMaxLength(32);
            f.Property(x => x.WersjaSchemy).HasMaxLength(16);
            f.Property(x => x.Kod).HasMaxLength(16);
        });
        builder.Property(x => x.Skrot).HasMaxLength(44);
        builder.Property(x => x.SkrotKorygowanej).HasMaxLength(44);
        builder.Ignore(x => x.PrzedPrzeslaniem);
        builder.Property(x => x.RefSesji).HasMaxLength(64);
        builder.Property(x => x.RefFaktury).HasMaxLength(64);
        builder.Property(x => x.NumerKsef).HasMaxLength(36);
        builder.Property(x => x.OpisBledu).HasMaxLength(WysylkaKsef.MaksOpisuBledu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<SesjaKsef>().WithMany().HasForeignKey(x => x.SesjaId).OnDelete(DeleteBehavior.Restrict);

        // Ostatnia zapora przed podwójną wysyłką: jedna nieodrzucona wysyłka faktury na środowisko, także przy równoczesnych żądaniach.
        builder.HasIndex(x => new { x.TenantId, x.FakturaId, x.Srodowisko }).IsUnique().HasFilter("status <> 'Odrzucona'").HasDatabaseName("ux_ksef_wysylki_aktywna");
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko, x.NumerKsef }).IsUnique().HasFilter("numer_ksef IS NOT NULL").HasDatabaseName("ux_ksef_wysylki_numer");
        builder.HasIndex(x => new { x.TenantId, x.NastepnaProbaO }).HasFilter("nastepna_proba_o IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.ZleconoO });
    }
}

internal sealed class PlikKsefConfiguration : IEntityTypeConfiguration<PlikKsef>
{
    public void Configure(EntityTypeBuilder<PlikKsef> builder)
    {
        builder.ToTable("ksef_pliki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Skrot).HasMaxLength(44);
        builder.Property(x => x.Tresc).HasColumnType("bytea");
        builder.HasOne<WysylkaKsef>().WithMany().HasForeignKey(x => x.WysylkaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.WysylkaId, x.Rodzaj }).IsUnique().HasDatabaseName("ux_ksef_pliki_rodzaj");
    }
}

internal sealed class KsefRepository(AppDbContext db) : IKsefRepository
{
    public void Add(PolaczenieKsef polaczenie) => db.Set<PolaczenieKsef>().Add(polaczenie);

    public void Remove(PolaczenieKsef polaczenie) => db.Set<PolaczenieKsef>().Remove(polaczenie);

    public async Task<PolaczenieKsef?> PolaczenieAsync(CancellationToken cancellationToken) =>
        await db.Set<PolaczenieKsef>().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public void Add(WysylkaKsef wysylka) => db.Set<WysylkaKsef>().Add(wysylka);

    public void Add(PlikKsef plik) => db.Set<PlikKsef>().Add(plik);

    public void Add(SesjaKsef sesja) => db.Set<SesjaKsef>().Add(sesja);

    public async Task<WysylkaKsef?> WysylkaAsync(WysylkaKsefId id, CancellationToken cancellationToken) =>
        await db.Set<WysylkaKsef>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WysylkaKsef>> SzukajAsync(KryteriaWysylekKsef kryteria, CancellationToken cancellationToken)
    {
        var q = db.Set<WysylkaKsef>().AsNoTracking();
        if (kryteria.Status is { } s)
        {
            q = q.Where(w => w.Status == s);
        }

        if (kryteria.FakturaId is { } f)
        {
            q = q.Where(w => w.FakturaId == f);
        }

        return await q.OrderByDescending(w => w.ZleconoO).ThenByDescending(w => w.Id).Skip(kryteria.Pominiecie).Take(kryteria.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WysylkaKsef>> AktywneAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numeryFaktur, CancellationToken cancellationToken) =>
        await db.Set<WysylkaKsef>().AsNoTracking().Where(w => w.Srodowisko == srodowisko && w.Status != StatusWysylkiKsef.Odrzucona && numeryFaktur.Contains(w.NumerFaktury))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<WysylkaKsef?> AktywnaAsync(SrodowiskoKsef srodowisko, Guid fakturaId, CancellationToken cancellationToken) =>
        await db.Set<WysylkaKsef>().AsNoTracking().FirstOrDefaultAsync(
            w => w.Srodowisko == srodowisko && w.FakturaId == fakturaId && w.Status != StatusWysylkiKsef.Odrzucona, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WysylkaKsef>> DoObslugiAsync(SrodowiskoKsef srodowisko, DateTimeOffset teraz, int limit, CancellationToken cancellationToken) =>
        await db.Set<WysylkaKsef>().Where(w => w.Srodowisko == srodowisko && w.NastepnaProbaO <= teraz).OrderBy(w => w.NastepnaProbaO).ThenBy(w => w.Id).Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> CzyWTokuAsync(CancellationToken cancellationToken) =>
        await db.Set<WysylkaKsef>().AnyAsync(
            w => w.Status == StatusWysylkiKsef.Oczekuje || w.Status == StatusWysylkiKsef.Przesylana || w.Status == StatusWysylkiKsef.Przetwarzana, cancellationToken).ConfigureAwait(false);

    public async Task<PlikKsef?> PlikAsync(WysylkaKsefId wysylka, RodzajPlikuKsef rodzaj, CancellationToken cancellationToken) =>
        await db.Set<PlikKsef>().AsNoTracking().FirstOrDefaultAsync(p => p.WysylkaId == wysylka && p.Rodzaj == rodzaj, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SesjaKsef>> SesjeAsync(int limit, CancellationToken cancellationToken) =>
        await db.Set<SesjaKsef>().AsNoTracking().OrderByDescending(s => s.OtwartaO).ThenByDescending(s => s.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SesjaKsef>> SesjeNiezakonczoneAsync(SrodowiskoKsef srodowisko, DateTimeOffset przed, int limit, CancellationToken cancellationToken) =>
        await db.Set<SesjaKsef>().Where(s => s.Srodowisko == srodowisko && s.OtwartaO < przed && (s.Status == StatusSesjiKsef.Otwarta || s.Status == StatusSesjiKsef.Zamknieta))
            .OrderByDescending(s => s.OtwartaO).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Poświadczenia KSeF przy rotacji klucza firmy.</summary>
internal sealed class PoswiadczeniaKsefReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "ksef-poswiadczenie";

    public IReadOnlyCollection<string> Kolumny => ["ksef_polaczenia.poswiadczenie_zaszyfrowane"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var p = await db.Set<PolaczenieKsef>().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (p is null || !await encryptor.NeedsReencryptionAsync(p.PoswiadczenieZaszyfrowane, tenant, cancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        var kontekst = SejfKsef.Kontekst(tenant, p.Id);
        var jawne = await encryptor.DecryptAsync(p.PoswiadczenieZaszyfrowane, kontekst, cancellationToken).ConfigureAwait(false);
        p.PodmienSzyfrogram(await encryptor.EncryptAsync(jawne, kontekst, cancellationToken).ConfigureAwait(false));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return 1;
    }
}
