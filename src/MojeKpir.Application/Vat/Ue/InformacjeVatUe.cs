using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Ue;

public static class VatUeRuleKeys
{
    public static readonly RuleKey<ZasadyInformacjiUe> Informacja = new("vat.informacja_ue");

    /// <summary>Kody części informacji, które składa także podatnik zwolniony z VAT.</summary>
    public static readonly RuleKey<IReadOnlyList<string>> ZakresZwolnionych = new("vat.informacja_ue_zwolnieni");
}

internal sealed class VatUeRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(VatUeRuleKeys.Informacja.Name, typeof(ZasadyInformacjiUe), "Informacja podsumowująca VAT-UE i korekta VAT-UEK: termin, części, struktury XML", "zasady"),
         new(VatUeRuleKeys.ZakresZwolnionych.Name, typeof(IReadOnlyList<string>), "Informacja VAT-UE: części, które składa także podatnik zwolniony z VAT", "lista")];
}

public interface IInformacjaVatUeRepository
{
    void Add(InformacjaVatUe informacja);

    /// <summary>Zatwierdzone wersje za miesiące od–do, rosnąco wg miesiąca i wersji.</summary>
    Task<IReadOnlyList<InformacjaVatUe>> WersjeAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken);
}

public sealed record WersjaVatUeDto(int Wersja, string Formularz, DateTimeOffset ZatwierdzonoO, int LiczbaPozycji, decimal Razem, string? Uzasadnienie);

/// <summary>
/// Informacja za miesiąc liczona na bieżąco z ewidencji; <see cref="Status"/> jak w rozliczeniu VAT. <see cref="Zmiany"/> — różnice względem ostatniej
/// zatwierdzonej wersji, czyli treść następnej korekty.
/// </summary>
public sealed record InformacjaVatUeDto(
    string Miesiac, DateOnly Termin, string Status, int Wersja, decimal Dostawy, decimal Nabycia, decimal Uslugi, decimal Razem, IReadOnlyList<PozycjaVatUe> Pozycje,
    IReadOnlyList<ZmianaVatUe> Zmiany, IReadOnlyList<string> BezNumeru, string? Uzasadnienie, IReadOnlyList<string> Ostrzezenia, IReadOnlyList<WersjaVatUeDto> Wersje)
{
    /// <summary>Numery z tej informacji, których VIES nie potwierdził w ostatnim sprawdzeniu. Informacja, nie blokada.</summary>
    public IReadOnlyList<string> NiepotwierdzoneVies { get; init; } = [];
}

/// <summary>Wyliczenie informacji z zapisów ewidencji i zatwierdzonych wersji, a dla czasu zwolnienia z VAT — wprost z dokumentów.</summary>
public sealed class LiczenieVatUe(
    IVatRepository vat, IInformacjaVatUeRepository informacje, IRuleSetResolver reguly, DniWolneKatalog dniWolne, IWeryfikacjaKontrahentaRepository weryfikacje,
    TransakcjeUeZwolnionych zwolnieni, OstrzezeniaRejestracjiUe rejestracja)
{
    internal sealed record Wyliczenie(ZasadyInformacjiUe Zasady, ZestawienieVatUe Zestawienie, InformacjaVatUe? Ostatnia, InformacjaVatUeDto Dto)
    {
        public bool Pusta => Dto.Pozycje.Count == 0 && Dto.BezNumeru.Count == 0 && Ostatnia is null;
    }

    internal static string Kod(DateOnly miesiac) => miesiac.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    internal async Task<Result<IReadOnlyList<Wyliczenie>>> WyliczAsync(DateOnly od, DateOnly @do, CancellationToken ct)
    {
        var zapisy = (await vat.UjeteAsync(od, @do, ct).ConfigureAwait(false)).ToLookup(z => z.Miesiac);
        var bezEwidencji = (await zwolnieni.ZapisyAsync(od, @do, ct).ConfigureAwait(false)).ToLookup(z => z.Miesiac);
        var wersje = (await informacje.WersjeAsync(od, @do, ct).ConfigureAwait(false)).ToLookup(i => i.Miesiac);
        var oczekujace = (await vat.OczekujaceAsync(ct).ConfigureAwait(false)).Where(o => o.Powod == PowodyOczekiwaniaVat.DowodyWdt).ToList();
        var wynik = new List<Wyliczenie>();
        for (var m = od; m <= @do; m = m.AddMonths(1))
        {
            var zasady = (await reguly.ForAsync(m, ct).ConfigureAwait(false)).Get(VatUeRuleKeys.Informacja);
            if (zasady.IsFailure)
            {
                return zasady.Error;
            }

            var w = Wylicz(zasady.Value, m, zapisy[m].Concat(bezEwidencji[m]), [.. wersje[m]], oczekujace.Any(o => OkresyVat.PoczatekMiesiaca(o.DataVat) == m));
            var dodatkowe = new List<string>();
            if (bezEwidencji.Contains(m))
            {
                dodatkowe.Add("vat.ostrzezenie.ue_zwolniony");
            }

            if (w.Dto.Pozycje.Count > 0 && await rejestracja.NiezarejestrowanaAsync(m.AddMonths(1).AddDays(-1), ct).ConfigureAwait(false))
            {
                dodatkowe.Add(OstrzezeniaRejestracjiUe.Informacja);
            }

            wynik.Add(w with { Dto = w.Dto with { Ostrzezenia = [.. w.Dto.Ostrzezenia, .. dodatkowe] } });
        }

        var numery = wynik.SelectMany(w => Numery(w.Dto)).Distinct(StringComparer.Ordinal).ToList();
        var niepotwierdzone = (await weryfikacje.NiepotwierdzoneViesAsync(numery, ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        return niepotwierdzone.Count == 0 ? wynik : wynik.ConvertAll(w => w with { Dto = ZVies(w.Dto, niepotwierdzone) });
    }

    private static IEnumerable<string> Numery(InformacjaVatUeDto i) => i.Pozycje.Select(p => p.Kraj + p.Numer);

    private static InformacjaVatUeDto ZVies(InformacjaVatUeDto i, HashSet<string> niepotwierdzone) =>
        Numery(i).Where(niepotwierdzone.Contains).Distinct(StringComparer.Ordinal).ToList() is { Count: > 0 } numery
            ? i with { NiepotwierdzoneVies = numery, Ostrzezenia = [.. i.Ostrzezenia, "vat.ostrzezenie.ue_vies"] }
            : i;

    internal async Task<Result<Wyliczenie>> WyliczAsync(DateOnly miesiac, CancellationToken ct)
    {
        var w = await WyliczAsync(miesiac, miesiac, ct).ConfigureAwait(false);
        return w.IsFailure ? w.Error : w.Value[0];
    }

    private Wyliczenie Wylicz(ZasadyInformacjiUe zasady, DateOnly miesiac, IEnumerable<ZapisVat> zapisy, List<InformacjaVatUe> wersje, bool brakDowodow)
    {
        var zestawienie = ZestawienieVatUe.Oblicz(zapisy, zasady);
        var ostatnia = wersje.LastOrDefault();
        IReadOnlyList<ZmianaVatUe> zmiany = ostatnia is null ? [] : ZestawienieVatUe.Porownaj(ostatnia.Pozycje, zestawienie.Pozycje);
        var status = ostatnia is null ? StatusyRozliczeniaVat.Robocze
            : zmiany.Count > 0 || zestawienie.BezNumeru.Count > 0 ? StatusyRozliczeniaVat.WymagaKorekty
            : StatusyRozliczeniaVat.Zatwierdzone;
        List<string> ostrzezenia = [];
        if (zestawienie.BezNumeru.Count > 0)
        {
            ostrzezenia.Add("vat.ostrzezenie.ue_brak_numeru");
        }

        if (brakDowodow)
        {
            ostrzezenia.Add("vat.ostrzezenie.ue_dowody");
        }

        decimal Suma(string? sekcja) => zestawienie.Pozycje.Where(p => sekcja is null || p.Sekcja == sekcja).Sum(p => p.Kwota);
        var dto = new InformacjaVatUeDto(
            Kod(miesiac), DzienRoboczy.Przesun(zasady.Termin(miesiac), PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny), status, ostatnia?.Wersja ?? 0,
            Suma("Dostawy"), Suma("Nabycia"), Suma("Uslugi"), Suma(null), zestawienie.Pozycje, zmiany, zestawienie.BezNumeru, null, ostrzezenia, [.. wersje.Select(i => Wersja(zasady, i))]);
        return new Wyliczenie(zasady, zestawienie, ostatnia, dto);
    }

    internal static WersjaVatUeDto Wersja(ZasadyInformacjiUe zasady, InformacjaVatUe i) => new(
        i.Wersja, (i.Wersja == 1 ? zasady.Informacja : zasady.Korekta).KodFormularza, i.ZatwierdzonoO, i.Pozycje.Count, i.Pozycje.Sum(p => p.Kwota), i.Uzasadnienie);
}

/// <summary>Miesiące roku, w których jest co wykazać albo coś już zatwierdzono; miesiąc bez transakcji nie wymaga informacji.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record InformacjeVatUeRoku(int? Rok) : IQuery<CursorPage<InformacjaVatUeDto>>, ITenantScoped;

public sealed class InformacjeVatUeRokuValidator : AbstractValidator<InformacjeVatUeRoku>
{
    public InformacjeVatUeRokuValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

internal sealed class InformacjeVatUeRokuHandler(LiczenieVatUe liczenie, IBusinessCalendar kalendarz) : IRequestHandler<InformacjeVatUeRoku, Result<CursorPage<InformacjaVatUeDto>>>
{
    public async Task<Result<CursorPage<InformacjaVatUeDto>>> Handle(InformacjeVatUeRoku request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var rok = request.Rok ?? dzis.Year;
        var ostatni = rok < dzis.Year ? 12 : rok == dzis.Year ? dzis.Month : 0;
        if (ostatni == 0)
        {
            return new CursorPage<InformacjaVatUeDto>([], null);
        }

        var w = await liczenie.WyliczAsync(new DateOnly(rok, 1, 1), new DateOnly(rok, ostatni, 1), cancellationToken).ConfigureAwait(false);
        return w.IsFailure ? w.Error : new CursorPage<InformacjaVatUeDto>([.. w.Value.Where(x => !x.Pusta).Select(x => x.Dto).Reverse()], null);
    }
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record PobierzInformacjeVatUe(string Miesiac) : IQuery<InformacjaVatUeDto>, ITenantScoped;

public sealed class PobierzInformacjeVatUeValidator : AbstractValidator<PobierzInformacjeVatUe>
{
    public PobierzInformacjeVatUeValidator() => RuleFor(x => x.Miesiac).Matches(VatSupport.WzorzecMiesiaca).WithMessage("Miesiąc w postaci RRRR-MM.");
}

internal sealed class PobierzInformacjeVatUeHandler(LiczenieVatUe liczenie) : IRequestHandler<PobierzInformacjeVatUe, Result<InformacjaVatUeDto>>
{
    public async Task<Result<InformacjaVatUeDto>> Handle(PobierzInformacjeVatUe request, CancellationToken cancellationToken)
    {
        if (OkresyVat.ParsujMiesiac(request.Miesiac) is not { } miesiac)
        {
            return Error.Validation("vat.okres", "Okres w postaci RRRR-MM.");
        }

        var w = await liczenie.WyliczAsync(miesiac, cancellationToken).ConfigureAwait(false);
        return w.IsFailure ? w.Error : w.Value.Dto;
    }
}

/// <summary><paramref name="Razem"/> — suma pozycji widziana przez użytkownika; inna przy zatwierdzaniu oznacza, że ewidencja zmieniła się w międzyczasie.</summary>
public sealed record ZatwierdzenieVatUeDane(string? Uzasadnienie, decimal? Razem = null);

/// <summary>Zatwierdza informację za zakończony miesiąc (VAT-UE) albo jej korektę (VAT-UEK).</summary>
[RequiresPermission("vat.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzInformacjeVatUe(string Miesiac, ZatwierdzenieVatUeDane Dane)
    : ICommand<InformacjaVatUeDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public const string TypZasobu = "informacja-vat-ue";

    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => TypZasobu;

    string IAuditSubject.ResourceId => Miesiac;
}

public sealed class ZatwierdzInformacjeVatUeValidator : AbstractValidator<ZatwierdzInformacjeVatUe>
{
    public ZatwierdzInformacjeVatUeValidator()
    {
        RuleFor(x => x.Miesiac).Matches(VatSupport.WzorzecMiesiaca).WithMessage("Miesiąc w postaci RRRR-MM.");
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Uzasadnienie).MaximumLength(ZapisVat.MaksymalnaDlugoscUzasadnienia).When(x => x.Dane is not null).OverridePropertyName("uzasadnienie");
    }
}

internal sealed class ZatwierdzInformacjeVatUeHandler(
    IInformacjaVatUeRepository informacje, LiczenieVatUe liczenie, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZatwierdzInformacjeVatUe, Result<InformacjaVatUeDto>>
{
    public async Task<Result<InformacjaVatUeDto>> Handle(ZatwierdzInformacjeVatUe request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (OkresyVat.ParsujMiesiac(request.Miesiac) is not { } miesiac)
        {
            return Error.Validation("vat.okres", "Okres w postaci RRRR-MM.");
        }

        if (miesiac.AddMonths(1) > kalendarz.Today())
        {
            return Error.BusinessRule("vat.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        var wyliczenie = await liczenie.WyliczAsync(miesiac, cancellationToken).ConfigureAwait(false);
        if (wyliczenie.IsFailure)
        {
            return wyliczenie.Error;
        }

        var w = wyliczenie.Value;
        if (request.Dane.Razem is { } widziane && widziane != w.Dto.Razem)
        {
            return Error.Conflict("vat.ewidencja_zmieniona", "Ewidencja zmieniła się w międzyczasie — sprawdź rozliczenie jeszcze raz.");
        }

        var i = InformacjaVatUe.Zatwierdz(new InformacjaVatUeId(ids.NewId()), tenantId, miesiac, w.Ostatnia, w.Zestawienie, request.Dane.Uzasadnienie, time.GetUtcNow());
        if (i.IsFailure)
        {
            return i.Error;
        }

        informacje.Add(i.Value);
        return w.Dto with
        {
            Status = StatusyRozliczeniaVat.Zatwierdzone, Wersja = i.Value.Wersja, Zmiany = [], Wersje = [.. w.Dto.Wersje, LiczenieVatUe.Wersja(w.Zasady, i.Value)],
        };
    }
}

/// <summary>Plik XML zatwierdzonej wersji: pierwsza to VAT-UE, następne — VAT-UEK. Plik zawiera dane osobowe podatnika, stąd uprawnienie jak do plików JPK i ślad w audycie.</summary>
[RequiresPermission("jpk.odczyt")]
public sealed record PobierzPlikVatUe(string Miesiac, int? Wersja) : ICommand<TrescPlikuVatUe>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZatwierdzInformacjeVatUe.TypZasobu;

    string IAuditSubject.ResourceId => Miesiac;
}

public sealed record TrescPlikuVatUe(string Nazwa, byte[] Tresc);

public sealed class PobierzPlikVatUeValidator : AbstractValidator<PobierzPlikVatUe>
{
    public PobierzPlikVatUeValidator()
    {
        RuleFor(x => x.Miesiac).Matches(VatSupport.WzorzecMiesiaca).WithMessage("Miesiąc w postaci RRRR-MM.");
        RuleFor(x => x.Wersja).GreaterThan(0).When(x => x.Wersja is not null);
    }
}

internal sealed class PobierzPlikVatUeHandler(IInformacjaVatUeRepository informacje, IRuleSetResolver reguly, VatKontekst kontekst, DanePodatnikaJpk profil)
    : IRequestHandler<PobierzPlikVatUe, Result<TrescPlikuVatUe>>
{
    public async Task<Result<TrescPlikuVatUe>> Handle(PobierzPlikVatUe request, CancellationToken cancellationToken)
    {
        if (OkresyVat.ParsujMiesiac(request.Miesiac) is not { } miesiac)
        {
            return Error.Validation("vat.okres", "Okres w postaci RRRR-MM.");
        }

        var wersje = await informacje.WersjeAsync(miesiac, miesiac, cancellationToken).ConfigureAwait(false);
        if ((request.Wersja is { } nr ? wersje.FirstOrDefault(i => i.Wersja == nr) : wersje.Count > 0 ? wersje[^1] : null) is not { } informacja)
        {
            return Error.NotFound("vat.ue_nie_istnieje", "Nie ma takiej zatwierdzonej informacji VAT-UE.");
        }

        var zasady = (await reguly.ForAsync(miesiac, cancellationToken).ConfigureAwait(false)).Get(VatUeRuleKeys.Informacja);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        if (Nip.Create((await kontekst.FirmaAsync(cancellationToken).ConfigureAwait(false))?.Nip) is not { IsSuccess: true } nip)
        {
            return Error.BusinessRule("vat.ue_brak_nip", "Profil firmy nie ma NIP — uzupełnij dane firmy przed pobraniem pliku.");
        }

        var podatnik = await profil.PodatnikAsync(null, false, miesiac.AddMonths(1).AddDays(-1), cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var poprzednia = wersje.FirstOrDefault(i => i.Wersja == informacja.Wersja - 1);
        var xml = VatUeBudowniczy.Zbuduj(new WejscieVatUe(zasady.Value, miesiac, nip.Value.Value, podatnik.Value, informacja.Pozycje, poprzednia?.Pozycje));
        var formularz = (poprzednia is null ? zasady.Value.Informacja : zasady.Value.Korekta).KodFormularza;
        return new TrescPlikuVatUe($"{formularz}_{LiczenieVatUe.Kod(miesiac)}_{informacja.Wersja.ToString(CultureInfo.InvariantCulture)}.xml", System.Text.Encoding.UTF8.GetBytes(xml));
    }
}
