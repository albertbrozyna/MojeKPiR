using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Symulacje;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.Pojazdy;

/// <summary>Warunki umowy leasingu operacyjnego, kwoty netto.</summary>
public sealed record UmowaLeasinguDane(
    string? Numer, string? Finansujacy, DateOnly DataOdbioru, decimal WartoscNetto, decimal OplataWstepna, decimal Rata, int LiczbaRat, DateOnly PierwszaRata, decimal Wykup, decimal StawkaVatProc);

/// <summary>Opłata z harmonogramu; VAT liczony od całej opłaty i dzielony na obie części. <paramref name="Koszt"/> — ile z niej będzie kosztem podatkowym, <c>null</c> dla wykupu i gdy karta nie pozwala tego policzyć.</summary>
public sealed record OplataLeasinguDto(string Rodzaj, string Etykieta, DateOnly Termin, decimal Kapital, decimal Odsetki, decimal Netto, decimal VatKapital, decimal VatOdsetki, decimal Brutto, decimal? Koszt);

/// <summary>Umowa leasingu pojazdu z harmonogramem; <paramref name="Umowa"/> jest pusta, gdy jej nie wpisano.</summary>
public sealed record LeasingPojazduDto(
    UmowaLeasinguDane? Umowa, decimal? OprocentowanieProc, decimal? SumaOplat, decimal? SumaOdsetek, decimal? SumaKosztow, IReadOnlyList<string> Uwagi, IReadOnlyList<OplataLeasinguDto> Oplaty);

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record PobierzLeasingPojazdu(Guid Id) : IQuery<LeasingPojazduDto>, ITenantScoped;

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record ZapiszLeasingPojazdu(Guid Id, UmowaLeasinguDane Dane) : ICommand<LeasingPojazduDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("pojazdy.edycja")]
[AllowApiKey]
public sealed record UsunLeasingPojazdu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZapiszLeasingPojazduValidator : AbstractValidator<ZapiszLeasingPojazdu>
{
    public ZapiszLeasingPojazduValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.DataOdbioru).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.");
            RuleFor(x => x.Dane.PierwszaRata).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.");
        });
    }
}

/// <summary>Składa harmonogram umowy z częścią będącą kosztem, liczoną tak samo jak w zakupach.</summary>
public sealed class HarmonogramLeasingu(RegulyPojazdowDostep dostep, IRuleSetResolver zestawy, IBusinessCalendar kalendarz, ITranslator translator)
{
    private static readonly LeasingPojazduDto Brak = new(null, null, null, null, null, [], []);

    public async Task<Result<LeasingPojazduDto>> DlaAsync(Pojazd p, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (p.Leasing is not { } u)
        {
            return Brak;
        }

        var dzis = kalendarz.Today();
        var oplaty = new List<OplataLeasinguDto>();
        foreach (var o in u.Harmonogram())
        {
            var (vatKapital, vatOdsetki) = Vat(o, u);
            oplaty.Add(new OplataLeasinguDto(
                o.Rodzaj.ToString(), Etykieta(o, u), o.Termin, o.Kapital, o.Odsetki, o.Netto, vatKapital, vatOdsetki, Brutto(o.Netto, u), await KosztAsync(p, u, o, dzis, cancellationToken).ConfigureAwait(false)));
        }

        var uwagi = new List<string>();
        if (oplaty.Exists(o => o.Koszt is null && o.Rodzaj != nameof(RodzajOplatyLeasingu.Wykup)))
        {
            uwagi.Add(translator.T("pojazd.leasing.uwaga.brak_kosztu"));
        }

        if (await MinimalnyOkresAsync(p, dzis, cancellationToken).ConfigureAwait(false) is { } minimum && u.LiczbaRat < minimum)
        {
            uwagi.Add(translator.T("pojazd.leasing.uwaga.krotka", minimum));
        }

        if (u.Wykup > 0m)
        {
            uwagi.Add(translator.T("pojazd.leasing.uwaga.wykup"));
        }

        return new LeasingPojazduDto(
            new UmowaLeasinguDane(u.Numer, u.Finansujacy, u.DataOdbioru, u.WartoscNetto, u.OplataWstepna, u.Rata, u.LiczbaRat, u.PierwszaRata, u.Wykup, u.StawkaVatProc),
            u.OprocentowanieProc, u.SumaOplat, u.Odsetki, oplaty.Sum(o => o.Koszt ?? 0m), uwagi, oplaty);
    }

    public string Etykieta(OplataLeasingu o, UmowaLeasingu u)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(u);
        return translator.T($"pojazd.leasing.oplata.{o.Rodzaj}", o.Nr, u.LiczbaRat);
    }

    public static decimal Brutto(decimal netto, UmowaLeasingu u)
    {
        ArgumentNullException.ThrowIfNull(u);
        return netto + Grosze(netto * u.StawkaVatProc / 100m);
    }

    /// <summary>Podatek z faktury to podatek od całej raty, więc część odsetkowa bierze resztę.</summary>
    private static (decimal Kapital, decimal Odsetki) Vat(OplataLeasingu o, UmowaLeasingu u)
    {
        var kapital = Grosze(o.Kapital * u.StawkaVatProc / 100m);
        return (kapital, Grosze(o.Netto * u.StawkaVatProc / 100m) - kapital);
    }

    private static decimal Grosze(decimal kwota) => decimal.Round(kwota, 2, MidpointRounding.AwayFromZero);

    /// <summary>Przyszłe opłaty według dzisiejszych reguł i sposobu używania; minione według ich dnia.</summary>
    private async Task<decimal?> KosztAsync(Pojazd p, UmowaLeasingu u, OplataLeasingu o, DateOnly dzis, CancellationToken ct)
    {
        if (o.Rodzaj == RodzajOplatyLeasingu.Wykup)
        {
            return null;
        }

        var dzien = o.Termin < dzis ? o.Termin : dzis;
        var reguly = await dostep.NaDzienAsync(dzien, ct).ConfigureAwait(false);
        if (reguly.IsFailure)
        {
            return null;
        }

        var razem = 0m;
        var (vatKapital, vatOdsetki) = Vat(o, u);
        foreach (var (wydatek, netto, vat) in new[] { (WydatekPojazdu.LeasingKapital, o.Kapital, vatKapital), (WydatekPojazdu.LeasingOdsetki, o.Odsetki, vatOdsetki) }.Where(x => x.Item2 > 0m))
        {
            if (RozliczaniePojazdu.Rozlicz(p, wydatek, dzien, dzis, reguly.Value) is not { IsSuccess: true } r)
            {
                return null;
            }

            var uznany = (netto + vat - Grosze(vat * r.Value.ProcentVat / 100m)) * r.Value.ProcentKup / 100m;
            razem += Grosze(r.Value is { Limit: { } limit, Wartosc: { } wartosc } ? uznany * limit / wartosc : uznany);
        }

        return razem;
    }

    /// <summary>Najkrótsza umowa, przy której raty są kosztem: część normatywnego okresu amortyzacji samochodu osobowego (art. 23b ust. 1 pkt 1 ustawy o PIT).</summary>
    private async Task<int?> MinimalnyOkresAsync(Pojazd p, DateOnly dzien, CancellationToken ct)
    {
        var reguly = await dostep.NaDzienAsync(dzien, ct).ConfigureAwait(false);
        if (reguly.IsFailure || reguly.Value.Rodzaje.FirstOrDefault(r => r.Kod == p.Rodzaj) is not { Osobowy: true } || reguly.Value.Zasady.SymboleKst is not [var symbol, ..])
        {
            return null;
        }

        var zestaw = await zestawy.ForAsync(dzien, ct).ConfigureAwait(false);
        var (leasing, wykaz) = (zestaw.Get(SymulacjeRuleKeys.Leasing), zestaw.Get(SrodkiTrwaleRuleKeys.WykazStawek));
        return leasing.IsSuccess && wykaz.IsSuccess && PozycjaWykazuStawek.Dla(wykaz.Value, symbol) is [{ Stawka: > 0m } pozycja, ..]
            ? (int)Math.Ceiling(1200m / pozycja.Stawka * leasing.Value.MinProcentOkresuAmortyzacji / 100m)
            : null;
    }
}

internal sealed class LeasingPojazduHandler(IPojazdRepository pojazdy, HarmonogramLeasingu harmonogram, RegulyPojazdowDostep reguly, IBusinessCalendar kalendarz)
    : IRequestHandler<PobierzLeasingPojazdu, Result<LeasingPojazduDto>>, IRequestHandler<ZapiszLeasingPojazdu, Result<LeasingPojazduDto>>, IRequestHandler<UsunLeasingPojazdu, Result>
{
    public async Task<Result<LeasingPojazduDto>> Handle(PobierzLeasingPojazdu request, CancellationToken cancellationToken) =>
        await pojazdy.GetAsync(new PojazdId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? await harmonogram.DlaAsync(p, cancellationToken).ConfigureAwait(false)
            : PojazdySupport.NieIstnieje;

    public async Task<Result<LeasingPojazduDto>> Handle(ZapiszLeasingPojazdu request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        var (p, blad) = await UstawAsync(
            request.Id,
            new UmowaLeasingu(
                d.Numer?.Trim() ?? string.Empty, d.Finansujacy?.Trim() ?? string.Empty, d.DataOdbioru, d.WartoscNetto, d.OplataWstepna, d.Rata, d.LiczbaRat, d.PierwszaRata, d.Wykup, d.StawkaVatProc),
            cancellationToken).ConfigureAwait(false);
        return blad is not null ? blad : await harmonogram.DlaAsync(p!, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result> Handle(UsunLeasingPojazdu request, CancellationToken cancellationToken) =>
        (await UstawAsync(request.Id, null, cancellationToken).ConfigureAwait(false)).Blad is { } blad ? blad : Result.Success();

    private async Task<(Pojazd? Pojazd, Error? Blad)> UstawAsync(Guid id, UmowaLeasingu? umowa, CancellationToken ct)
    {
        if (await pojazdy.GetAsync(new PojazdId(id), ct).ConfigureAwait(false) is not { } p)
        {
            return (null, PojazdySupport.NieIstnieje);
        }

        var r = await reguly.NaDzienAsync(kalendarz.Today(), ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return (null, r.Error);
        }

        var wynik = p.UstawLeasing(umowa, r.Value);
        return (p, wynik.IsFailure ? wynik.Error : null);
    }
}

/// <summary>Terminy opłat leasingowych używanych pojazdów, z kwotą brutto.</summary>
internal sealed class ZrodloTerminowLeasingu(IPojazdRepository pojazdy, HarmonogramLeasingu harmonogram, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "leasing";

    public string Nazwa => translator.T("pojazd.terminy.leasing_nazwa");

    public string UprawnienieDoSzczegolow => "pojazdy.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken) =>
    [
        .. from p in await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false)
           let umowa = p.Leasing
           where umowa is not null
           from o in umowa.Harmonogram()
           where o.Termin >= od && o.Termin <= @do && (p.DataDo is not { } koniec || o.Termin <= koniec)
           select new TerminZrodla(
               string.Create(CultureInfo.InvariantCulture, $"{p.Id.Value:N}-{o.Rodzaj.ToString().ToLowerInvariant()}-{o.Nr}"), translator.T("pojazd.terminy.leasing", p.NumerRejestracyjny, harmonogram.Etykieta(o, umowa)),
               o.Termin, $"{umowa.Finansujacy}, {umowa.Numer}", null, Kwota: HarmonogramLeasingu.Brutto(o.Netto, umowa), Link: $"/pojazdy/{p.Id.Value}"),
    ];
}

internal sealed class LeasingMetadataProvider : IFieldMetadataProvider<UmowaLeasinguDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<UmowaLeasinguDane> context) =>
    [
        new("numer", FieldTypes.Text, "pojazd.leasing.pole.numer", 10, Required: true, MaxLength: UmowaLeasingu.MaksymalnaDlugoscNumeru),
        new("finansujacy", FieldTypes.Text, "pojazd.leasing.pole.finansujacy", 20, Required: true, MaxLength: UmowaLeasingu.MaksymalnaDlugoscFinansujacego),
        new("dataOdbioru", FieldTypes.Date, "pojazd.leasing.pole.data_odbioru", 30, Required: true),
        new("wartoscNetto", FieldTypes.Money, "pojazd.leasing.pole.wartosc_netto", 40, Required: true, Min: 0.01m, Max: Pojazd.MaksymalnaKwota),
        new("oplataWstepna", FieldTypes.Money, "pojazd.leasing.pole.oplata_wstepna", 50, Required: true, Min: 0m, Max: Pojazd.MaksymalnaKwota),
        new("rata", FieldTypes.Money, "pojazd.leasing.pole.rata", 60, Required: true, Min: 0.01m, Max: Pojazd.MaksymalnaKwota),
        new("liczbaRat", FieldTypes.WholeNumber, "pojazd.leasing.pole.liczba_rat", 70, Required: true, Min: 1m, Max: UmowaLeasingu.MaksymalnaLiczbaRat),
        new("pierwszaRata", FieldTypes.Date, "pojazd.leasing.pole.pierwsza_rata", 80, Required: true),
        new("wykup", FieldTypes.Money, "pojazd.leasing.pole.wykup", 90, Required: true, Min: 0m, Max: Pojazd.MaksymalnaKwota),
        new("stawkaVatProc", FieldTypes.DecimalNumber, "pojazd.leasing.pole.stawka_vat", 100, Required: true, Min: 0m, Max: 100m),
    ];
}

internal sealed class LeasingUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<UmowaLeasinguDane>(katalog)
{
    public override string Klucz => PojazdyUklady.Leasing;

    public override string Nazwa => "Pojazd — umowa leasingu";

    public override string WymaganeUprawnienie => "pojazdy.odczyt";
}
