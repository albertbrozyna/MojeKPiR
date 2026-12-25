using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ksef;

internal sealed class FakturaSprzedazyKsefConfiguration : IEntityTypeConfiguration<FakturaSprzedazyKsef>
{
    public void Configure(EntityTypeBuilder<FakturaSprzedazyKsef> builder)
    {
        builder.ToTable("ksef_sprzedaz");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerKsef).HasMaxLength(MetadaneFakturyKsef.MaksNumeruKsef);
        builder.Property(x => x.NumerFaktury).HasMaxLength(MetadaneFakturyKsef.MaksNumeruFaktury);
        builder.Property(x => x.SprzedawcaNip).HasMaxLength(10);
        builder.Property(x => x.NabywcaRodzaj).HasMaxLength(NabywcaFakturyKsef.MaksRodzaju);
        builder.Property(x => x.NabywcaId).HasMaxLength(NabywcaFakturyKsef.MaksIdentyfikatora);
        builder.Property(x => x.NabywcaNazwa).HasMaxLength(MetadaneFakturyKsef.MaksNazwy);
        builder.Property(x => x.Netto).HasPrecision(18, 2);
        builder.Property(x => x.Vat).HasPrecision(18, 2);
        builder.Property(x => x.Brutto).HasPrecision(18, 2);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Rodzaj).HasMaxLength(16);
        builder.Property(x => x.KodSystemowy).HasMaxLength(32);
        builder.Property(x => x.Skrot).HasMaxLength(MetadaneFakturyKsef.DlugoscSkrotu);
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko, x.NumerKsef }).IsUnique().HasDatabaseName("ux_ksef_sprzedaz_numer");
        builder.HasIndex(x => new { x.TenantId, x.DataWystawienia });
        builder.HasIndex(x => new { x.TenantId, x.NumerFaktury });
    }
}

internal sealed class WyjasnienieRoznicyKsefConfiguration : IEntityTypeConfiguration<WyjasnienieRoznicyKsef>
{
    public void Configure(EntityTypeBuilder<WyjasnienieRoznicyKsef> builder)
    {
        builder.ToTable("ksef_wyjasnienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Regula).HasMaxLength(WyjasnienieRoznicyKsef.MaksReguly);
        builder.Property(x => x.Obiekt).HasMaxLength(1);
        builder.Property(x => x.Odcisk).HasMaxLength(WyjasnienieRoznicyKsef.DlugoscOdcisku);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WyjasnienieRoznicyKsef.MaksUzasadnienia);
        builder.Ignore(x => x.Aktywne);
        builder.Ignore(x => x.DomainEvents);

        // Najwyżej jedno obowiązujące wyjaśnienie różnicy, także przy dwóch równoczesnych żądaniach.
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko, x.Regula, x.ObiektId, x.DrugiId }).IsUnique().AreNullsDistinct(false).HasFilter("cofnieto_o IS NULL")
            .HasDatabaseName("ux_ksef_wyjasnienia_aktywne");
        builder.HasIndex(x => new { x.TenantId, x.ObiektId });
    }
}

internal sealed class UzgodnienieKsefRepository(AppDbContext db) : IUzgodnienieKsefRepository
{
    /// <summary>Jak daleko od dat okresu szukamy odpowiedników zakupu tego samego dostawcy (numer porównujemy w obrębie roku).</summary>
    private const int DniOdpowiednikow = 366;

    public void Add(FakturaSprzedazyKsef faktura) => db.Set<FakturaSprzedazyKsef>().Add(faktura);

    public void Add(WyjasnienieRoznicyKsef wyjasnienie) => db.Set<WyjasnienieRoznicyKsef>().Add(wyjasnienie);

    public async Task<IReadOnlySet<string>> ZnaneNumeryAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numery, CancellationToken cancellationToken) =>
        await db.Set<FakturaSprzedazyKsef>().Where(f => f.Srodowisko == srodowisko && numery.Contains(f.NumerKsef)).Select(f => f.NumerKsef).ToHashSetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DaneUzgodnienia> DaneAsync(SrodowiskoKsef srodowisko, DateOnly od, DateOnly doDnia, bool sprzedaz, bool zakupy, CancellationToken cancellationToken)
    {
        var dane = DaneUzgodnienia.Puste;
        dane = sprzedaz ? await SprzedazAsync(dane, srodowisko, od, doDnia, cancellationToken).ConfigureAwait(false) : dane;
        return zakupy ? await ZakupyAsync(dane, srodowisko, od, doDnia, cancellationToken).ConfigureAwait(false) : dane;
    }

    public async Task<DateOnly?> DzienAsync(ObiektRoznicy obiekt, Guid id, CancellationToken cancellationToken) => obiekt switch
    {
        ObiektRoznicy.Faktura => await db.Set<Faktura>().Where(f => f.Id == new FakturaId(id)).Select(f => (DateOnly?)f.DataWystawienia).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
        ObiektRoznicy.SprzedazKsef => await db.Set<FakturaSprzedazyKsef>().Where(f => f.Id == new FakturaSprzedazyKsefId(id)).Select(f => (DateOnly?)f.DataWystawienia)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
        ObiektRoznicy.ZakupKsef => await db.Set<FakturaZakupuKsef>().Where(f => f.Id == new FakturaZakupuKsefId(id)).Select(f => (DateOnly?)f.DataWystawienia)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
        ObiektRoznicy.DokumentZakupu => await db.Set<DokumentZakupu>().Where(f => f.Id == new DokumentZakupuId(id)).Select(f => (DateOnly?)f.DataWystawienia)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false),
        _ => null,
    };

    public async Task<IReadOnlyList<WyjasnienieRoznicyKsef>> WyjasnieniaAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<Guid> obiekty, CancellationToken cancellationToken) =>
        obiekty.Count == 0 ? [] : await db.Set<WyjasnienieRoznicyKsef>().AsNoTracking().Where(w => w.Srodowisko == srodowisko && obiekty.Contains(w.ObiektId))
            .OrderByDescending(w => w.KiedyO).ThenByDescending(w => w.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<WyjasnienieRoznicyKsef?> AktywneAsync(SrodowiskoKsef srodowisko, string regula, Guid obiektId, Guid? drugiId, CancellationToken cancellationToken) =>
        await db.Set<WyjasnienieRoznicyKsef>().FirstOrDefaultAsync(
            w => w.Srodowisko == srodowisko && w.Regula == regula && w.ObiektId == obiektId && w.DrugiId == drugiId && w.CofnietoO == null, cancellationToken).ConfigureAwait(false);

    private async Task<DaneUzgodnienia> SprzedazAsync(DaneUzgodnienia dane, SrodowiskoKsef srodowisko, DateOnly od, DateOnly doDnia, CancellationToken ct)
    {
        var fakturyQ = db.Set<Faktura>().AsNoTracking().Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma);
        var ksefQ = db.Set<FakturaSprzedazyKsef>().AsNoTracking().Where(s => s.Srodowisko == srodowisko);
        var wysylkiQ = db.Set<WysylkaKsef>().AsNoTracking().Where(w => w.Srodowisko == srodowisko);

        var faktury = await fakturyQ.Where(f => f.DataWystawienia >= od && f.DataWystawienia <= doDnia).ToListAsync(ct).ConfigureAwait(false);
        var ksef = await ksefQ.Where(s => s.DataWystawienia >= od && s.DataWystawienia <= doDnia).ToListAsync(ct).ConfigureAwait(false);

        // Faktury programu dla pozycji listy KSeF, które wypadły poza okres albo mają inny numer.
        List<string> numeryKsef = [.. ksef.Select(s => s.NumerKsef)];
        List<string> numery = [.. ksef.Select(s => s.NumerFaktury)];
        List<FakturaId> znane = [.. faktury.Select(f => f.Id)];
        var wyslane = await wysylkiQ.Where(w => w.NumerKsef != null && numeryKsef.Contains(w.NumerKsef)).Select(w => w.FakturaId).ToListAsync(ct).ConfigureAwait(false);
        List<FakturaId> brakujace = [.. wyslane.Select(i => new FakturaId(i)).Except(znane)];
        faktury.AddRange(await fakturyQ.Where(f => !znane.Contains(f.Id) && (brakujace.Contains(f.Id) || (f.Numer != null && numery.Contains(f.Numer)))).ToListAsync(ct).ConfigureAwait(false));

        List<Guid> ids = [.. faktury.Select(f => f.Id.Value)];
        var wysylki = await wysylkiQ.Where(w => ids.Contains(w.FakturaId)).ToListAsync(ct).ConfigureAwait(false);
        List<string> numeryWysylek = [.. wysylki.Where(w => w.NumerKsef is not null).Select(w => w.NumerKsef!).Except(numeryKsef, StringComparer.Ordinal)];
        List<string> numeryFaktur = [.. faktury.Where(f => f.Numer is not null).Select(f => f.Numer!)];
        ksef.AddRange(await ksefQ.Where(s => !numeryKsef.Contains(s.NumerKsef) && (numeryWysylek.Contains(s.NumerKsef) || numeryFaktur.Contains(s.NumerFaktury))).ToListAsync(ct).ConfigureAwait(false));
        return dane with
        {
            Faktury = faktury, SprzedazKsef = ksef, Wysylki = wysylki,
            Offline = await db.Set<FakturaOffline>().AsNoTracking().Where(o => o.Srodowisko == srodowisko && ids.Contains(o.FakturaId)).ToListAsync(ct).ConfigureAwait(false),
            ZapisyVat = await db.Set<ZapisVat>().AsNoTracking().Where(z => z.Rejestr == RejestrVat.Sprzedaz && ids.Contains(z.DokumentId)).ToListAsync(ct).ConfigureAwait(false),
        };
    }

    private async Task<DaneUzgodnienia> ZakupyAsync(DaneUzgodnienia dane, SrodowiskoKsef srodowisko, DateOnly od, DateOnly doDnia, CancellationToken ct)
    {
        var dokumentyQ = db.Set<DokumentZakupu>().AsNoTracking().Where(d => d.Status != StatusDokumentuZakupu.Anulowany);
        var ksefQ = db.Set<FakturaZakupuKsef>().AsNoTracking().Where(z => z.Srodowisko == srodowisko);

        // Dzień nadania zależy od strefy czasu — bierzemy dobę zapasu, a dokładną granicę sprawdza porównanie.
        var (odO, doO) = (new DateTimeOffset(od, TimeOnly.MinValue, TimeSpan.Zero).AddDays(-1), new DateTimeOffset(doDnia, TimeOnly.MinValue, TimeSpan.Zero).AddDays(2));
        var ksef = await ksefQ.Where(z => (z.DataWystawienia >= od && z.DataWystawienia <= doDnia) || (z.DataNadania >= odO && z.DataNadania < doO)).ToListAsync(ct).ConfigureAwait(false);
        var dokumenty = await dokumentyQ.Where(d => (d.DataWystawienia >= od && d.DataWystawienia <= doDnia) || (d.DataWplywu >= od && d.DataWplywu <= doDnia)).ToListAsync(ct).ConfigureAwait(false);

        List<DokumentZakupuId> znane = [.. dokumenty.Select(d => d.Id)];
        List<DokumentZakupuId> powiazane = [.. ksef.Where(z => z.DokumentId is not null).Select(z => new DokumentZakupuId(z.DokumentId!.Value))];
        List<string?> numeryKsef = [.. ksef.Select(z => z.NumerKsef)];
        List<string?> nipy = [.. ksef.Select(z => DokumentZakupu.NormalizujNip(z.SprzedawcaNip)).Distinct()];
        List<string> numery = [.. ksef.Select(z => DokumentZakupu.NormalizujNumer(z.NumerFaktury)).Distinct()];
        var (najwczesniej, najpozniej) = ksef.Count == 0 ? (od, doDnia) : (ksef.Min(z => z.DataWystawienia).AddDays(-DniOdpowiednikow), ksef.Max(z => z.DataWystawienia).AddDays(DniOdpowiednikow));
        dokumenty.AddRange(await dokumentyQ.Where(d => !znane.Contains(d.Id)
                && (powiazane.Contains(d.Id) || numeryKsef.Contains(d.NumerKsef)
                    || (d.DataWystawienia >= najwczesniej && d.DataWystawienia <= najpozniej && (nipy.Contains(d.DostawcaNip) || (d.DostawcaNip == null && numery.Contains(d.NumerNormalny))))))
            .ToListAsync(ct).ConfigureAwait(false));

        // Faktury KSeF spoza okresu, do których należą te dokumenty — inaczej program proponowałby zajęty dokument.
        List<Guid?> ids = [.. dokumenty.Select(d => (Guid?)d.Id.Value)];
        List<string> numeryDokumentow = [.. dokumenty.Where(d => d.NumerKsef is not null).Select(d => d.NumerKsef!)];
        List<FakturaZakupuKsefId> znaneKsef = [.. ksef.Select(z => z.Id)];
        ksef.AddRange(await ksefQ.Where(z => !znaneKsef.Contains(z.Id) && (ids.Contains(z.DokumentId) || numeryDokumentow.Contains(z.NumerKsef))).ToListAsync(ct).ConfigureAwait(false));
        List<Guid> zKsef = [.. ksef.Where(z => z.DokumentId is not null).Select(z => z.DokumentId!.Value)];
        return dane with
        {
            ZakupyKsef = ksef, Dokumenty = dokumenty,
            Ksiegowania = await db.Set<AutoksiegowanieDokumentu>().AsNoTracking().Where(a => zKsef.Contains(a.DokumentId)).ToListAsync(ct).ConfigureAwait(false),
        };
    }
}
