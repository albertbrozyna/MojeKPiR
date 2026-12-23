using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Vat.Jpk;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public sealed record StawkaZapisuVatDto(string Stawka, decimal Netto, decimal Vat, decimal Odliczenie, bool SrodkiTrwale);

public sealed record ZapisVatDto(
    Guid Id, string Rejestr, string Rodzaj, string Status, Guid DokumentId, string DokumentTyp, string Numer, string? NumerKsef, DateOnly DataWystawienia, DateOnly DataVat,
    string? Miesiac, string Zasada, string? PowodOczekiwania, string? Uzasadnienie, StronaFakturyDto? Kontrahent, IReadOnlyList<StawkaZapisuVatDto> Stawki,
    decimal NettoRazem, decimal VatRazem, decimal KwotaPodatku, bool Rozliczony,
    OznaczeniaJpkVatDto Oznaczenia)
{
    internal static ZapisVatDto Z(ZapisVat z) => new(
        z.Id.Value, z.Rejestr.ToString(), z.Rodzaj.ToString(), z.Status.ToString(), z.DokumentId, z.DokumentTyp, z.Numer, z.NumerKsef, z.DataWystawienia, z.DataVat,
        z.Miesiac?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), z.Zasada, z.PowodOczekiwania, z.Uzasadnienie, StronaFakturyDto.Z(z.Kontrahent),
        [.. z.Stawki.Select(s => new StawkaZapisuVatDto(s.Stawka, s.Netto, s.Vat, s.Odliczenie, s.SrodkiTrwale))], z.NettoRazem, z.VatRazem, z.KwotaPodatku, z.RozliczenieId is not null,
        OznaczeniaJpkVatDto.Z(z.Oznaczenia));
}

public static class VatSupport
{
    public const string TypZapisu = "zapis-vat";
    public const string TypRozliczenia = "rozliczenie-vat";
    public const string WzorzecMiesiaca = @"^\d{4}-(0[1-9]|1[0-2])$";

    internal static readonly Error ZapisNieIstnieje = Error.NotFound("vat.zapis_nie_istnieje", "Zapis VAT nie istnieje.");

    internal static Error Pole(string pole, string opis) =>
        Error.Validation("vat.ujecie_niepoprawne", "Okres ujęcia jest niepoprawny.", new Dictionary<string, string[]> { [pole] = [opis] });
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record SzukajZapisowVat(string? Rejestr, string? Status, string? Miesiac, string? Fraza, string? Sort, int? Limit, string? Kursor)
    : IQuery<CursorPage<ZapisVatDto>>, ITenantScoped;

public sealed class SzukajZapisowVatValidator : AbstractValidator<SzukajZapisowVat>
{
    public SzukajZapisowVatValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Rejestr).Must(s => Enum.TryParse<RejestrVat>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Rejestr)).WithMessage("Rejestr: Sprzedaz lub Zakup.");
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusZapisuVat>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Status)).WithMessage("Status: Oczekujacy lub Ujety.");
        RuleFor(x => x.Miesiac).Matches(VatSupport.WzorzecMiesiaca).When(x => !string.IsNullOrEmpty(x.Miesiac)).WithMessage("Miesiąc w postaci RRRR-MM.");
    }
}

internal sealed class SzukajZapisowVatHandler(IVatRepository vat, ICursorCodec cursors) : IRequestHandler<SzukajZapisowVat, Result<CursorPage<ZapisVatDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataVat", "numer", "miesiac"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<ZapisVatDto>>> Handle(SzukajZapisowVat request, CancellationToken cancellationToken)
    {
        var sort = SortSpec.Parse(request.Sort, Dozwolone, new SortField("dataVat", true));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var miesiac = OkresyVat.ParsujMiesiac(request.Miesiac);
        var wiersze = await vat.SzukajAsync(
            new KryteriaZapisowVat(
                Enum.TryParse<RejestrVat>(request.Rejestr, true, out var r) ? r : null, Enum.TryParse<StatusZapisuVat>(request.Status, true, out var s) ? s : null,
                miesiac, miesiac, request.Fraza?.Trim(), pole.Name, pole.Descending, przesuniecie, page.Limit),
            cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}") : null;
        return new CursorPage<ZapisVatDto>([.. wiersze.Take(page.Limit).Select(ZapisVatDto.Z)], next);
    }
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record PobierzZapisVat(Guid Id) : IQuery<ZapisVatDto>, ITenantScoped;

internal sealed class PobierzZapisVatHandler(IVatRepository vat) : IRequestHandler<PobierzZapisVat, Result<ZapisVatDto>>
{
    public async Task<Result<ZapisVatDto>> Handle(PobierzZapisVat request, CancellationToken cancellationToken) =>
        await vat.ZapisAsync(new ZapisVatId(request.Id), cancellationToken).ConfigureAwait(false) is { } z ? ZapisVatDto.Z(z) : VatSupport.ZapisNieIstnieje;
}

/// <summary>
/// Decyzja o ujęciu: <paramref name="Data"/> — dzień zdarzenia (zapłata, potwierdzenie odbioru korekty, inny moment powstania obowiązku);
/// <paramref name="Miesiac"/> — tylko zakup: miesiąc odliczenia w oknie art. 86 ust. 11.
/// </summary>
public sealed record UjecieZapisuVatDane(DateOnly? Data, string? Miesiac, string? Uzasadnienie);

[RequiresPermission("vat.edycja")]
[AllowApiKey]
public sealed record UjmijZapisVat(Guid Id, UjecieZapisuVatDane Dane) : ICommand<ZapisVatDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => VatSupport.TypZapisu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UjmijZapisVatValidator : AbstractValidator<UjmijZapisVat>
{
    public UjmijZapisVatValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Miesiac).Matches(VatSupport.WzorzecMiesiaca).When(x => !string.IsNullOrEmpty(x.Dane.Miesiac)).OverridePropertyName("miesiac")
                .WithMessage("Miesiąc w postaci RRRR-MM.");
            RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(ZapisVat.MaksymalnaDlugoscUzasadnienia).OverridePropertyName("uzasadnienie");
            RuleFor(x => x.Dane).Must(d => d.Data is not null || !string.IsNullOrEmpty(d.Miesiac)).OverridePropertyName("data").WithMessage("Podaj datę albo miesiąc.");
        });
    }
}

internal sealed class UjmijZapisVatHandler(IVatRepository vat, VatKontekst kontekst, EwidencjonowanieVat ewidencja, IRuleSetResolver reguly, IBusinessCalendar kalendarz,
    UjecieDowodow dowody)
    : IRequestHandler<UjmijZapisVat, Result<ZapisVatDto>>
{
    public async Task<Result<ZapisVatDto>> Handle(UjmijZapisVat request, CancellationToken cancellationToken)
    {
        if (await vat.ZapisAsync(new ZapisVatId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return VatSupport.ZapisNieIstnieje;
        }

        var (data, kod, uzasadnienie) = request.Dane;
        if (z.Status == StatusZapisuVat.Oczekujacy && data is null)
        {
            return VatSupport.Pole("data", "Podaj dzień zdarzenia, na które czeka zapis.");
        }

        if (data > kalendarz.Today())
        {
            return VatSupport.Pole("data", "Dzień zdarzenia nie może być w przyszłości.");
        }

        // Inny moment obowiązku niż wynikający z dokumentu to odstępstwo od zasady ogólnej — musi mieć podstawę.
        if (z.Status == StatusZapisuVat.Ujety && data is { } nowa && nowa != z.DataVat && string.IsNullOrWhiteSpace(uzasadnienie))
        {
            return VatSupport.Pole("uzasadnienie", "Podaj podstawę zmiany dnia ujęcia.");
        }

        if (z is { Rejestr: RejestrVat.Sprzedaz, Status: StatusZapisuVat.Oczekujacy } && data is { } otrzymano && string.IsNullOrEmpty(kod)
            && await dowody.MiesiacAsync(z, otrzymano, cancellationToken).ConfigureAwait(false) is { } zDowodami)
        {
            // Dowody rozstrzygają o okresie i stawce 0%, ale nie zmieniają dnia powstania obowiązku podatkowego.
            var ujety = z.Ujmij(z.DataVat, zDowodami, uzasadnienie);
            return ujety.IsFailure ? ujety.Error : ZapisVatDto.Z(z);
        }

        var dzien = data ?? z.DataVat;
        if (z is { Rejestr: RejestrVat.Zakup, Status: StatusZapisuVat.Oczekujacy } && dzien < z.DataVat)
        {
            // Zapłata przed otrzymaniem faktury nie przyspiesza odliczenia (art. 86 ust. 10b pkt 1).
            dzien = z.DataVat;
        }

        var miesiac = dzien;
        if (OkresyVat.ParsujMiesiac(kod) is { } wskazany)
        {
            if (z is { Rejestr: RejestrVat.Zakup, KwotaPodatku: < 0m })
            {
                return VatSupport.Pole("miesiac", "Zmniejszenia podatku naliczonego nie można przesunąć na dogodny okres (art. 86 ust. 19a) — podaj dzień otrzymania korekty.");
            }

            if (z.Rejestr == RejestrVat.Sprzedaz)
            {
                return VatSupport.Pole("miesiac", "Miesiąc podatku należnego wynika z dnia powstania obowiązku podatkowego — podaj datę.");
            }

            var okno = await OknoAsync(dzien, wskazany, cancellationToken).ConfigureAwait(false);
            if (okno.IsFailure)
            {
                return okno.Error;
            }

            miesiac = wskazany;
        }
        else if (z is { Rejestr: RejestrVat.Zakup, KwotaPodatku: >= 0m })
        {
            miesiac = await ewidencja.MiesiacOdliczeniaAsync(dzien, cancellationToken).ConfigureAwait(false);
        }

        var wynik = z.Ujmij(dzien, miesiac, uzasadnienie);
        return wynik.IsFailure ? wynik.Error : ZapisVatDto.Z(z);
    }

    private async Task<Result> OknoAsync(DateOnly prawo, DateOnly wskazany, CancellationToken ct)
    {
        if (await kontekst.OkresAsync(prawo, ct).ConfigureAwait(false) is not { } okres)
        {
            return RozliczanieVat.BrakOkresu;
        }

        var zasady = (await reguly.ForAsync(prawo, ct).ConfigureAwait(false)).Get(VatRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var ile = zasady.Value.NastepneOkresy(okres.Rodzaj);
        var odstep = OkresyVat.Odstep(okres, Domain.SharedKernel.Okresy.OkresPodatkowy.Dla(wskazany, okres.Rodzaj));
        return wskazany < OkresyVat.PoczatekMiesiaca(prawo) || odstep < 0 || odstep > ile
            ? VatSupport.Pole("miesiac", $"Podatek można odliczyć w okresie powstania prawa albo w jednym z {ile} następnych okresów.")
            : Result.Success();
    }
}

/// <summary>Dopisuje brakujące zapisy dla dokumentów z zakresu dat (sprzed włączenia ewidencji albo sprzed ustawienia statusu VAT) — idempotentne.</summary>
[RequiresPermission("vat.edycja")]
[AllowApiKey]
public sealed record UzupelnijEwidencjeVat(DateOnly Od, DateOnly Do) : ICommand<UzupelnienieEwidencjiVatDto>, ITenantScoped;

public sealed record UzupelnienieEwidencjiVatDto(int Dodano, int Pominieto, bool Obcieto);

public sealed class UzupelnijEwidencjeVatValidator : AbstractValidator<UzupelnijEwidencjeVat>
{
    public UzupelnijEwidencjeVatValidator() =>
        RuleFor(x => x).Must(x => x.Od <= x.Do && x.Do <= x.Od.AddYears(1)).OverridePropertyName("do").WithMessage("Zakres dat: najwyżej rok, data od nie późniejsza niż do.");
}

internal sealed class UzupelnijEwidencjeVatHandler(IVatRepository vat, EwidencjonowanieVat ewidencja)
    : IRequestHandler<UzupelnijEwidencjeVat, Result<UzupelnienieEwidencjiVatDto>>
{
    private const int Limit = 1000;

    public async Task<Result<UzupelnienieEwidencjiVatDto>> Handle(UzupelnijEwidencjeVat request, CancellationToken cancellationToken)
    {
        var (faktury, zakupy) = await vat.BezZapisuAsync(request.Od, request.Do, Limit, cancellationToken).ConfigureAwait(false);
        var dodano = 0;
        foreach (var f in faktury)
        {
            dodano += await ewidencja.FakturaAsync(f, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        foreach (var d in zakupy)
        {
            dodano += await ewidencja.ZakupAsync(d, cancellationToken).ConfigureAwait(false) ? 1 : 0;
        }

        return new UzupelnienieEwidencjiVatDto(dodano, faktury.Count + zakupy.Count - dodano, faktury.Count == Limit || zakupy.Count == Limit);
    }
}

internal sealed class ZapisVatActionProvider : IActionProvider<ZapisVatDto>
{
    public IEnumerable<ActionDefinition> GetActions(ZapisVatDto z)
    {
        ArgumentNullException.ThrowIfNull(z);
        yield return new ActionDefinition(
            new ResourceAction("ujmij", "vat.akcja.ujmij", "POST", $"/api/v1/vat/zapisy/{z.Id}/ujecie"), "vat.edycja", z.Rozliczony ? "vat.akcja.rozliczony" : null);
        if (z.Rodzaj != nameof(RodzajZapisuVat.Storno))
        {
            yield return new ActionDefinition(new ResourceAction("oznacz", "vat.akcja.oznacz", "PUT", $"/api/v1/vat/zapisy/{z.Id}/oznaczenia"), "vat.edycja");
        }
    }
}

internal sealed class ZapisVatActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        VatSupport.TypZapisu, "Zapis ewidencji VAT", typeof(ZapisVatDto), r => ((ZapisVatDto)r).Id.ToString(),
        [new ActionDescriptor("ujmij", "Ujmij w okresie", "vat.edycja"), new ActionDescriptor("oznacz", "Oznaczenia JPK", "vat.edycja")]);
}
