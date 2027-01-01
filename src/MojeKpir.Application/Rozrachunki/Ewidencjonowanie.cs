using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Rozrachunki z dokumentów — idempotentnie: dokument tworzy rozrachunek albo zmienia kwotę rozrachunku dokumentu, który koryguje.</summary>
public sealed class RozrachunkiDokumentow(
    IRozrachunkiRepository rozrachunki, IFakturaRepository faktury, IDokumentZakupuRepository zakupy, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
{
    private const string PowodAnulowaniaPlatnosci = "Anulowano dokument zakupu";

    public async Task<bool> FakturaAsync(Faktura f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        if (f is not { Status: StatusFaktury.Wystawiona, Numer: { } numer } || f.Rodzaj == RodzajFaktury.Proforma)
        {
            return false;
        }

        if (f.KorygowanaFakturaId is { } pierwotnaId && await faktury.GetAsync(new FakturaId(pierwotnaId), ct).ConfigureAwait(false) is { } pierwotna)
        {
            await FakturaAsync(pierwotna, ct).ConfigureAwait(false);
            if (await rozrachunki.DokumentuAsync(pierwotnaId, ct).ConfigureAwait(false) is { } korygowany)
            {
                return korygowany.Zmien(new DokumentKorygujacy(f.Id.Value, numer, f.DataWystawienia, f.BruttoRazem));
            }
        }

        var r = await UtworzAsync(
            new DaneRozrachunku(
                RodzajRozrachunku.Naleznosc, ZrodloRozrachunku.Faktura, f.Id.Value, numer, f.KontrahentId, f.Nabywca?.Nazwa, f.Nabywca?.Nip, f.DataWystawienia,
                f.TerminPlatnosci ?? (f.Rodzaj == RodzajFaktury.Zaliczkowa ? f.DataWystawienia : null), f.Waluta, f.BruttoRazem),
            ct).ConfigureAwait(false);
        if (r is not null && f.Rodzaj == RodzajFaktury.Zaliczkowa && f.Korekta is null && f.BruttoRazem > 0m)
        {
            // Faktura zaliczkowa potwierdza otrzymaną zapłatę (art. 106b ust. 1 pkt 4), więc rozrachunek od razu jest rozliczony.
            Zaplacone(r, KierunekPlatnosci.Wplyw, f.DataSprzedazy ?? f.DataWystawienia, f.BruttoRazem, FormaPlatnosci.Inna);
        }

        return r is not null;
    }

    public async Task<bool> ZakupAsync(DokumentZakupu d, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);

        // Dowód wewnętrzny dokumentuje koszt bez drugiej strony — nie ma komu płacić.
        if (d.Status != StatusDokumentuZakupu.Zatwierdzony || d.DowodWewnetrzny is not null)
        {
            return false;
        }

        if (d.KorygowanyId is { } pierwotnyId && await zakupy.GetAsync(new DokumentZakupuId(pierwotnyId), ct).ConfigureAwait(false) is { } pierwotny)
        {
            await ZakupAsync(pierwotny, ct).ConfigureAwait(false);
            if (await rozrachunki.DokumentuAsync(pierwotnyId, ct).ConfigureAwait(false) is { } korygowany)
            {
                return korygowany.Zmien(new DokumentKorygujacy(d.Id.Value, d.NumerObcy, d.DataWystawienia, d.BruttoRazem));
            }
        }

        var r = await UtworzAsync(
            new DaneRozrachunku(
                RodzajRozrachunku.Zobowiazanie, ZrodloRozrachunku.Zakup, d.Id.Value, d.NumerObcy, d.KontrahentId, d.Dostawca?.Nazwa, d.DostawcaNip, d.DataWystawienia, d.TerminPlatnosci,
                d.Waluta, d.BruttoRazem),
            ct).ConfigureAwait(false);
        if (r is not null && d.ZaplaconoDnia is { } dzien && d.BruttoRazem > 0m)
        {
            Zaplacone(r, KierunekPlatnosci.Wyplyw, dzien, d.BruttoRazem, d.FormaZaplaty ?? FormaPlatnosci.Inna);
        }

        return r is not null;
    }

    public async Task AnulujZakupAsync(Guid dokumentId, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        if (await rozrachunki.DokumentuAsync(dokumentId, ct).ConfigureAwait(false) is { } wlasny)
        {
            // Płatność wpisana razem z dokumentem znika z nim; zapisane osobno (ręcznie, z banku) zostają do rozliczenia z innym dokumentem.
            foreach (var p in (await rozrachunki.PlatnosciRozrachunkuAsync(wlasny.Id, ct).ConfigureAwait(false)).Where(p => p is { Zrodlo: ZrodloPlatnosci.Dokument, Anulowana: false }))
            {
                var sledzona = (await rozrachunki.PlatnoscAsync(p.Id, ct).ConfigureAwait(false))!;
                sledzona.Anuluj(await rozrachunki.RozrachunkiAsync([.. p.Alokacje.Select(a => a.RozrachunekId)], ct).ConfigureAwait(false), PowodAnulowaniaPlatnosci);
            }

            wlasny.Anuluj(dzis);
        }
        else if (await zakupy.GetAsync(new DokumentZakupuId(dokumentId), ct).ConfigureAwait(false) is { KorygowanyId: { } pierwotny }
            && await rozrachunki.DokumentuAsync(pierwotny, ct).ConfigureAwait(false) is { } korygowany)
        {
            korygowany.CofnijZmiane(dokumentId, dzis);
        }
    }

    private async Task<Rozrachunek?> UtworzAsync(DaneRozrachunku dane, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId || await rozrachunki.DokumentuAsync(dane.DokumentId!.Value, ct).ConfigureAwait(false) is not null)
        {
            return null;
        }

        static string? Skroc(string? s, int max) => s?.Length > max ? s[..max] : s;
        var r = Rozrachunek.Utworz(
            new RozrachunekId(ids.NewId()), tenantId,
            dane with { Numer = Skroc(dane.Numer, Rozrachunek.MaksymalnaDlugoscNumeru)!, KontrahentNazwa = Skroc(dane.KontrahentNazwa, Rozrachunek.MaksymalnaDlugoscNazwy) }, time.GetUtcNow());
        if (r.IsFailure)
        {
            throw new InvalidOperationException($"Nie można utworzyć rozrachunku dokumentu: {r.Error.Code}.");
        }

        rozrachunki.Add(r.Value);
        return r.Value;
    }

    /// <summary>Płatność całości potwierdzona samym dokumentem.</summary>
    private void Zaplacone(Rozrachunek r, KierunekPlatnosci kierunek, DateOnly dzien, decimal kwota, string forma)
    {
        var p = Platnosc.Zarejestruj(
            new PlatnoscId(ids.NewId()), r.TenantId,
            new DanePlatnosci(
                kierunek, dzien, kwota, r.Waluta, forma, r.KontrahentId, r.KontrahentNazwa, r.Numer, ZrodloPlatnosci.Dokument),
            time.GetUtcNow()).Value;
        p.Przypisz(r, kwota);
        rozrachunki.Add(p);
    }
}

internal sealed class FakturaWystawionaRozrachunkiHandler(ITenantContext tenant, IFakturaRepository faktury, RozrachunkiDokumentow ewidencja) : IEventHandler<FakturaWystawiona>
{
    public async Task Handle(FakturaWystawiona domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await faktury.GetAsync(new FakturaId(domainEvent.FakturaId), cancellationToken).ConfigureAwait(false) is { } f)
        {
            await ewidencja.FakturaAsync(f, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class ZakupZatwierdzonyRozrachunkiHandler(ITenantContext tenant, IDokumentZakupuRepository zakupy, RozrachunkiDokumentow ewidencja) : IEventHandler<DokumentZakupuZatwierdzony>
{
    public async Task Handle(DokumentZakupuZatwierdzony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (await zakupy.GetAsync(new DokumentZakupuId(domainEvent.DokumentId), cancellationToken).ConfigureAwait(false) is { } d)
        {
            await ewidencja.ZakupAsync(d, cancellationToken).ConfigureAwait(false);
        }
    }
}

internal sealed class ZakupAnulowanyRozrachunkiHandler(ITenantContext tenant, RozrachunkiDokumentow ewidencja) : IEventHandler<DokumentZakupuAnulowany>
{
    public async Task Handle(DokumentZakupuAnulowany domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        await ewidencja.AnulujZakupAsync(domainEvent.DokumentId, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Dopisuje rozrachunki dokumentów z zakresu dat sprzed włączenia modułu — idempotentnie.</summary>
[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record UzupelnijRozrachunki(DateOnly Od, DateOnly Do) : ICommand<UzupelnienieRozrachunkowDto>, ITenantScoped;

public sealed record UzupelnienieRozrachunkowDto(int Dodano, bool Obcieto);

public sealed class UzupelnijRozrachunkiValidator : AbstractValidator<UzupelnijRozrachunki>
{
    public UzupelnijRozrachunkiValidator() => RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithMessage("Data końcowa nie może być wcześniejsza niż początkowa.");
}

internal sealed class UzupelnijRozrachunkiHandler(IRozrachunkiRepository rozrachunki, RozrachunkiDokumentow ewidencja)
    : IRequestHandler<UzupelnijRozrachunki, Result<UzupelnienieRozrachunkowDto>>
{
    private const int Limit = 500;

    public async Task<Result<UzupelnienieRozrachunkowDto>> Handle(UzupelnijRozrachunki request, CancellationToken cancellationToken)
    {
        var (faktury, zakupy) = await rozrachunki.BezRozrachunkuAsync(request.Od, request.Do, Limit, cancellationToken).ConfigureAwait(false);
        var dodano = 0;
        foreach (var f in faktury)
        {
            dodano += await ewidencja.FakturaAsync(f, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        foreach (var d in zakupy)
        {
            dodano += await ewidencja.ZakupAsync(d, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        return new UzupelnienieRozrachunkowDto(dodano, faktury.Count == Limit || zakupy.Count == Limit);
    }
}
