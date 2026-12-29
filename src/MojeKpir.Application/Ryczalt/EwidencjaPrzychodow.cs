using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

// ---------- Kontrakty ----------

public sealed record KryteriaEwidencji(int Rok, int? Miesiac, StatusWpisuEwidencji? Status, string? Fraza, int Pominiecie, int Limit);

public interface IEwidencjaPrzychodowRepository
{
    void Add(WpisEwidencji wpis);

    void Remove(WpisEwidencji wpis);

    Task<WpisEwidencji?> GetAsync(WpisEwidencjiId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WpisEwidencji>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy): zaksięgowane wg Lp, potem szkice wg daty przychodu.</summary>
    Task<IReadOnlyList<WpisEwidencji>> SzukajAsync(KryteriaEwidencji kryteria, CancellationToken cancellationToken);

    Task<IReadOnlyList<WpisEwidencji>> RoboczeAsync(int rok, int miesiac, CancellationToken cancellationToken);

    /// <summary>Zaksięgowane zapisy roku wg Lp.</summary>
    Task<IReadOnlyList<WpisEwidencji>> ZaksiegowaneAsync(int rok, CancellationToken cancellationToken);

    Task<WpisEwidencji?> StornoDlaAsync(Guid wpisId, CancellationToken cancellationToken);

    /// <summary>Kolejna Lp roku; blokuje licznik do końca transakcji, więc równoległe księgowania ustawiają się w kolejce.</summary>
    Task<int> NastepnaLpAsync(int rok, CancellationToken cancellationToken);

    void Add(OkresEwidencji okres);

    Task<OkresEwidencji?> OkresAsync(int rok, int miesiac, CancellationToken cancellationToken);

    Task<IReadOnlyList<OkresEwidencji>> OkresyAsync(int rok, CancellationToken cancellationToken);
}

// ---------- DTO ----------

/// <summary>Zapis do ewidencji; <paramref name="Kwoty"/> — przychód w złotych wg kodów stawek ryczałtu.</summary>
public sealed record WpisEwidencjiDane(
    DateOnly DataPrzychodu, string? NumerDowodu, IReadOnlyDictionary<string, decimal>? Kwoty, bool Zbiorczy = false, string? NumerKsef = null, string? KodKraju = null,
    string? IdentyfikatorKontrahenta = null, string? Uwagi = null)
{
    internal DaneWpisuEwidencji DoDomeny() => new(DataPrzychodu, NumerDowodu, Kwoty, Zbiorczy, NumerKsef, KodKraju, IdentyfikatorKontrahenta, Uwagi);
}

/// <summary><see cref="Kolumny"/> — kwoty wg stóp procentowych, czyli kolumn wzoru; puste dla szkicu.</summary>
public sealed record WpisEwidencjiDto(
    Guid Id, string Status, string Rodzaj, int Rok, int Miesiac, int? Lp, DateOnly? DataWpisu, DateOnly DataPrzychodu, string? NumerKsef, string NumerDowodu, string? KodKraju,
    string? IdentyfikatorKontrahenta, bool Zbiorczy, IReadOnlyDictionary<string, decimal> Kwoty, IReadOnlyDictionary<string, decimal> Kolumny, decimal Razem, string? Uwagi,
    Guid? PowiazanyWpisId, string? Uzasadnienie, Guid? DokumentZrodlowyId, string? RegulaZrodlowa, DateTimeOffset UtworzonoO, DateTimeOffset? ZaksiegowanoO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static WpisEwidencjiDto Z(WpisEwidencji w) => new(
        w.Id.Value, w.Status.ToString(), w.Rodzaj.ToString(), w.Rok, w.Miesiac, w.Lp, w.DataWpisu, w.DataPrzychodu, w.NumerKsef, w.NumerDowodu, w.KodKraju, w.IdentyfikatorKontrahenta,
        w.Zbiorczy, w.Kwoty, w.Kolumny, w.Razem, w.Uwagi, w.PowiazanyWpisId, w.Uzasadnienie, w.DokumentZrodlowyId, w.RegulaZrodlowa, w.UtworzonoO, w.ZaksiegowanoO);
}

public static class EwidencjaSupport
{
    public const string TypZasobu = "wpis-ewidencji";
    public const string TypZasobuOkresu = "okres-ewidencji";

    public static readonly Error NieIstnieje = Error.NotFound("ryczalt.wpis_nie_istnieje", "Zapis ewidencji przychodów nie istnieje.");

    public static readonly Error BrakStawek = Error.BusinessRule("ryczalt.brak_stawek", "Nie ma stawek ryczałtu obowiązujących w tym roku.");

    public static readonly Error NieRyczalt = Error.BusinessRule("ryczalt.inna_forma", "W tym dniu firma nie jest na ryczałcie — zmień formę opodatkowania w danych firmy.");

    public static readonly Error WspolnyProg = Error.BusinessRule(
        "ryczalt.wspolny_prog", "Przychody od podmiotów powiązanych i pozostałe razem przekraczają wspólny próg stawki — podziału progu nie da się ustalić z przepisów.");

    public static async Task<Result> SprawdzOtwartyAsync(IEwidencjaPrzychodowRepository ewidencja, DateOnly data, CancellationToken ct) =>
        await ewidencja.OkresAsync(data.Year, data.Month, ct).ConfigureAwait(false) is { Zamkniety: true }
            ? Error.BusinessRule("ryczalt.okres_zamkniety", $"Miesiąc {data:yyyy-MM} ewidencji przychodów jest zamknięty — najpierw go otwórz.")
                .WithArgs(("okres", data.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)))
            : Result.Success();
}

// ---------- Zapytania ----------

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record ListaEwidencji(int? Rok, int? Miesiac, string? Status, string? Fraza, int? Limit, string? Kursor) : IQuery<CursorPage<WpisEwidencjiDto>>, ITenantScoped;

public sealed class ListaEwidencjiValidator : AbstractValidator<ListaEwidencji>
{
    public ListaEwidencjiValidator()
    {
        RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).When(x => x.Miesiac is not null);
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusWpisuEwidencji>(s, true, out _) && !int.TryParse(s, out _)).When(x => !string.IsNullOrEmpty(x.Status))
            .WithMessage("Status: Roboczy lub Zaksiegowany.");
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
    }
}

internal sealed class ListaEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja, ICursorCodec cursors, IBusinessCalendar kalendarz)
    : IRequestHandler<ListaEwidencji, Result<CursorPage<WpisEwidencjiDto>>>
{
    public async Task<Result<CursorPage<WpisEwidencjiDto>>> Handle(ListaEwidencji request, CancellationToken cancellationToken)
    {
        var rok = request.Rok ?? kalendarz.Today().Year;
        var page = new PageRequest(request.Limit, request.Kursor);
        var klucz = $"ewidencja:{rok}:{request.Miesiac}:{request.Status}:{request.Fraza}";
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != klucz || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        StatusWpisuEwidencji? status = Enum.TryParse<StatusWpisuEwidencji>(request.Status, true, out var s) ? s : null;
        var wiersze = await ewidencja.SzukajAsync(new KryteriaEwidencji(rok, request.Miesiac, status, request.Fraza?.Trim(), przesuniecie, page.Limit), cancellationToken).ConfigureAwait(false);
        return new CursorPage<WpisEwidencjiDto>(
            [.. wiersze.Take(page.Limit).Select(WpisEwidencjiDto.Z)], wiersze.Count > page.Limit ? cursors.Encode($"{klucz}|{przesuniecie + page.Limit}") : null);
    }
}

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record PobierzWpisEwidencji(Guid Id) : IQuery<WpisEwidencjiDto>, ITenantScoped;

internal sealed class PobierzWpisEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja) : IRequestHandler<PobierzWpisEwidencji, Result<WpisEwidencjiDto>>
{
    public async Task<Result<WpisEwidencjiDto>> Handle(PobierzWpisEwidencji request, CancellationToken cancellationToken) =>
        await ewidencja.GetAsync(new(request.Id), cancellationToken).ConfigureAwait(false) is { } w ? WpisEwidencjiDto.Z(w) : EwidencjaSupport.NieIstnieje;
}

// ---------- Szkice ----------

public sealed class WpisEwidencjiDaneValidator : AbstractValidator<WpisEwidencjiDane>
{
    public WpisEwidencjiDaneValidator() => RuleFor(x => x.Kwoty).Must(k => k is null || k.Count <= 50).WithMessage("Najwyżej 50 kwot.");
}

[RequiresPermission("ryczalt.edycja")]
[AllowApiKey]
public sealed record DodajWpisEwidencji(WpisEwidencjiDane Dane) : ICommand<WpisEwidencjiDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class DodajWpisEwidencjiValidator : AbstractValidator<DodajWpisEwidencji>
{
    public DodajWpisEwidencjiValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new WpisEwidencjiDaneValidator());
}

internal sealed class DodajWpisEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<DodajWpisEwidencji, Result<WpisEwidencjiDto>>
{
    public async Task<Result<WpisEwidencjiDto>> Handle(DodajWpisEwidencji request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var stawki = await ksiegowanie.StawkiAsync(request.Dane.DataPrzychodu, cancellationToken).ConfigureAwait(false);
        if (stawki.IsFailure)
        {
            return stawki.Error;
        }

        var wpis = WpisEwidencji.Utworz(new(ids.NewId()), tenantId, request.Dane.DoDomeny(), stawki.Value, time.GetUtcNow());
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        ewidencja.Add(wpis.Value);
        return WpisEwidencjiDto.Z(wpis.Value);
    }
}

[RequiresPermission("ryczalt.edycja")]
[AllowApiKey]
public sealed record ZmienWpisEwidencji(Guid Id, WpisEwidencjiDane Dane) : ICommand<WpisEwidencjiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienWpisEwidencjiValidator : AbstractValidator<ZmienWpisEwidencji>
{
    public ZmienWpisEwidencjiValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new WpisEwidencjiDaneValidator());
}

internal sealed class ZmienWpisEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie) : IRequestHandler<ZmienWpisEwidencji, Result<WpisEwidencjiDto>>
{
    public async Task<Result<WpisEwidencjiDto>> Handle(ZmienWpisEwidencji request, CancellationToken cancellationToken)
    {
        if (await ewidencja.GetAsync(new(request.Id), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return EwidencjaSupport.NieIstnieje;
        }

        var otwarty = await EwidencjaSupport.SprawdzOtwartyAsync(ewidencja, wpis.DataPrzychodu, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var stawki = await ksiegowanie.StawkiAsync(request.Dane.DataPrzychodu, cancellationToken).ConfigureAwait(false);
        if (stawki.IsFailure)
        {
            return stawki.Error;
        }

        var wynik = wpis.Zmien(request.Dane.DoDomeny(), stawki.Value);
        return wynik.IsFailure ? wynik.Error : WpisEwidencjiDto.Z(wpis);
    }
}

[RequiresPermission("ryczalt.edycja")]
[AllowApiKey]
public sealed record UsunWpisEwidencji(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunWpisEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja) : IRequestHandler<UsunWpisEwidencji, Result>
{
    public async Task<Result> Handle(UsunWpisEwidencji request, CancellationToken cancellationToken)
    {
        if (await ewidencja.GetAsync(new(request.Id), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return EwidencjaSupport.NieIstnieje;
        }

        var mozna = wpis.MoznaZmienic();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        var otwarty = await EwidencjaSupport.SprawdzOtwartyAsync(ewidencja, wpis.DataPrzychodu, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty;
        }

        ewidencja.Remove(wpis);
        return Result.Success();
    }
}

// ---------- Księgowanie i storno ----------

/// <summary>Wspólne zasady zapisu: stawki dnia, forma opodatkowania, otwarty miesiąc, Lp i rozbicie na kolumny.</summary>
public sealed class KsiegowanieEwidencji(
    IEwidencjaPrzychodowRepository ewidencja, StawkiRyczaltu stawki, IStanPoczatkowyRepository stany, IBusinessCalendar kalendarz, TimeProvider time)
{
    private readonly Dictionary<int, Dictionary<string, decimal>> _dotychczas = [];

    /// <summary>Stawki dla nowego zapisu z daną datą; błąd przy innej formie opodatkowania albo zamkniętym miesiącu.</summary>
    internal async Task<Result<IReadOnlyList<Domain.Pit.StawkaRyczaltu>>> StawkiAsync(DateOnly data, CancellationToken ct)
    {
        if (!await stawki.CzyRyczaltAsync(data, ct).ConfigureAwait(false))
        {
            return EwidencjaSupport.NieRyczalt;
        }

        var otwarty = await EwidencjaSupport.SprawdzOtwartyAsync(ewidencja, data, ct).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var lista = await stawki.StawkiAsync(data, ct).ConfigureAwait(false);
        return lista.Count == 0 ? EwidencjaSupport.BrakStawek : Result<IReadOnlyList<Domain.Pit.StawkaRyczaltu>>.Success(lista);
    }

    internal async Task<Result> ZaksiegujAsync(WpisEwidencji wpis, CancellationToken ct)
    {
        var dozwolone = await StawkiAsync(wpis.DataPrzychodu, ct).ConfigureAwait(false);
        if (dozwolone.IsFailure)
        {
            return dozwolone.Error;
        }

        if (wpis.DataPrzychodu > kalendarz.Today() || wpis.MoznaZmienic().IsFailure)
        {
            // Domena zwróci właściwy błąd, zanim zapis zużyje numer.
            return wpis.Zaksieguj(0, kalendarz.Today(), new Dictionary<string, decimal>(), dozwolone.Value, time.GetUtcNow());
        }

        // Licznik jest blokadą: sumy czytane po nim obejmują wszystkie zapisy o niższej Lp.
        var lp = await ewidencja.NastepnaLpAsync(wpis.Rok, ct).ConfigureAwait(false);
        if (!_dotychczas.TryGetValue(wpis.Rok, out var suma))
        {
            suma = Sumy(await ewidencja.ZaksiegowaneAsync(wpis.Rok, ct).ConfigureAwait(false));
            if (await PoczatkoweAsync(wpis.Rok, ct).ConfigureAwait(false) is { Kwota: not 0m, Stawka: { } stawka } p)
            {
                suma[stawka] = suma.GetValueOrDefault(stawka) + p.Kwota;
            }

            _dotychczas[wpis.Rok] = suma;
        }

        var poZapisie = suma.Keys.Union(wpis.Kwoty.Keys).ToDictionary(k => k, k => suma.GetValueOrDefault(k) + wpis.Kwoty.GetValueOrDefault(k));
        if (StopyRyczaltu.NiejasnyProg(dozwolone.Value, poZapisie))
        {
            return EwidencjaSupport.WspolnyProg;
        }

        var wynik = wpis.Zaksieguj(lp, kalendarz.Today(), suma, dozwolone.Value, time.GetUtcNow());
        if (wynik.IsSuccess)
        {
            foreach (var (kod, kwota) in wpis.Kwoty)
            {
                suma[kod] = suma.GetValueOrDefault(kod) + kwota;
            }
        }

        return wynik;
    }

    /// <summary>
    /// Przychód z zatwierdzonego stanu początkowego i jego stawka. Stan początkowy nie zna stawek, więc przyjmuje się pierwszą stawkę domyślną firmy w tym roku; brak stawki = <c>null</c>.
    /// </summary>
    internal async Task<(decimal Kwota, string? Stawka)> PoczatkoweAsync(int rok, CancellationToken ct)
    {
        var kwota = await stany.GetAsync(rok, ct).ConfigureAwait(false) is { Status: Domain.Firmy.StatusStanuPoczatkowego.Zatwierdzony } stan ? stan.Wartosci.PrzychodNarastajaco : 0m;
        if (kwota == 0m)
        {
            return (0m, null);
        }

        for (var m = 1; m <= 12; m++)
        {
            if (await stawki.DomyslnaAsync(new DateOnly(rok, m, DateTime.DaysInMonth(rok, m)), ct).ConfigureAwait(false) is { } stawka)
            {
                return (kwota, stawka);
            }
        }

        return (kwota, null);
    }

    internal static Dictionary<string, decimal> Sumy(IEnumerable<WpisEwidencji> wpisy) =>
        wpisy.SelectMany(w => w.Kwoty).GroupBy(k => k.Key).ToDictionary(g => g.Key, g => g.Sum(k => k.Value));
}

/// <summary>Księguje wskazane szkice albo wszystkie szkice miesiąca (<paramref name="Okres"/> RRRR-MM).</summary>
[RequiresPermission("ryczalt.ksieguj")]
[AllowApiKey]
public sealed record ZaksiegujEwidencje(IReadOnlyList<Guid>? Ids, string? Okres) : ICommand<IReadOnlyList<WpisEwidencjiDto>>, ITenantScoped;

public sealed class ZaksiegujEwidencjeValidator : AbstractValidator<ZaksiegujEwidencje>
{
    public ZaksiegujEwidencjeValidator()
    {
        RuleFor(x => x).Must(x => (x.Ids is { Count: > 0 }) ^ !string.IsNullOrEmpty(x.Okres)).WithErrorCode("ryczalt.zakres").WithMessage("Podaj listę zapisów albo okres (RRRR-MM), nie oba naraz.");
        RuleFor(x => x.Ids).Must(i => i is null || (i.Count <= 1000 && i.Distinct().Count() == i.Count)).WithMessage("Najwyżej 1000 różnych zapisów.");
        RuleFor(x => x.Okres).Must(o => Kpir.KsiegaKpirSupport.ParsujOkres(o).IsSuccess).When(x => !string.IsNullOrEmpty(x.Okres)).WithMessage("Okres w formacie RRRR-MM.");
    }
}

internal sealed class ZaksiegujEwidencjeHandler(IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie)
    : IRequestHandler<ZaksiegujEwidencje, Result<IReadOnlyList<WpisEwidencjiDto>>>
{
    public async Task<Result<IReadOnlyList<WpisEwidencjiDto>>> Handle(ZaksiegujEwidencje request, CancellationToken cancellationToken)
    {
        IReadOnlyList<WpisEwidencji> wpisy;
        if (request.Ids is { Count: > 0 } ids)
        {
            wpisy = await ewidencja.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
            if (wpisy.Count != ids.Count)
            {
                return EwidencjaSupport.NieIstnieje;
            }
        }
        else
        {
            var (rok, miesiac) = Kpir.KsiegaKpirSupport.ParsujOkres(request.Okres).Value;
            wpisy = await ewidencja.RoboczeAsync(rok, miesiac, cancellationToken).ConfigureAwait(false);
        }

        var wynik = new List<WpisEwidencjiDto>(wpisy.Count);
        foreach (var wpis in wpisy.OrderBy(w => w.DataPrzychodu).ThenBy(w => w.UtworzonoO).ThenBy(w => w.Id.Value))
        {
            var r = await ksiegowanie.ZaksiegujAsync(wpis, cancellationToken).ConfigureAwait(false);
            if (r.IsFailure)
            {
                return r.Error;
            }

            wynik.Add(WpisEwidencjiDto.Z(wpis));
        }

        return wynik;
    }
}

[RequiresPermission("ryczalt.ksieguj")]
public sealed record StornujWpisEwidencji(Guid Id, DateOnly Data, string? Uzasadnienie) : ICommand<WpisEwidencjiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class StornujWpisEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<StornujWpisEwidencji, Result<WpisEwidencjiDto>>
{
    public async Task<Result<WpisEwidencjiDto>> Handle(StornujWpisEwidencji request, CancellationToken cancellationToken)
    {
        if (await ewidencja.GetAsync(new(request.Id), cancellationToken).ConfigureAwait(false) is not { } oryginal)
        {
            return EwidencjaSupport.NieIstnieje;
        }

        if (await ewidencja.StornoDlaAsync(request.Id, cancellationToken).ConfigureAwait(false) is { } istniejace)
        {
            return Error.Conflict("ryczalt.juz_stornowany", $"Zapis został już wystornowany (poz. {istniejace.Lp}/{istniejace.Rok}).").WithArgs(("lp", istniejace.Lp), ("rok", istniejace.Rok));
        }

        var storno = WpisEwidencji.Storno(new(ids.NewId()), oryginal, request.Data, request.Uzasadnienie, time.GetUtcNow());
        if (storno.IsFailure)
        {
            return storno.Error;
        }

        var wynik = await ksiegowanie.ZaksiegujAsync(storno.Value, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        ewidencja.Add(storno.Value);
        return WpisEwidencjiDto.Z(storno.Value);
    }
}

// ---------- Miesiące ----------

public sealed record OkresEwidencjiDto(int Rok, int Miesiac, bool Zamkniety, int Szkice, int Zaksiegowane, decimal Przychod, DateTimeOffset? ZmienionoO, string? Uzasadnienie);

[RequiresPermission("ryczalt.odczyt")]
[AllowApiKey]
public sealed record OkresyEwidencji(int? Rok) : IQuery<IReadOnlyList<OkresEwidencjiDto>>, ITenantScoped;

public sealed class OkresyEwidencjiValidator : AbstractValidator<OkresyEwidencji>
{
    public OkresyEwidencjiValidator() => RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).When(x => x.Rok is not null);
}

[RequiresPermission("ryczalt.okresy")]
public sealed record ZamknijOkresEwidencji(int Rok, int Miesiac) : ICommand<OkresEwidencjiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobuOkresu;

    string IAuditSubject.ResourceId => $"{Rok:D4}-{Miesiac:D2}";
}

public sealed class ZamknijOkresEwidencjiValidator : AbstractValidator<ZamknijOkresEwidencji>
{
    public ZamknijOkresEwidencjiValidator()
    {
        RuleFor(x => x.Rok).InclusiveBetween(2000, 2200);
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12);
    }
}

[RequiresPermission("ryczalt.okresy")]
public sealed record OtworzOkresEwidencji(int Rok, int Miesiac, string? Uzasadnienie) : ICommand<OkresEwidencjiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjaSupport.TypZasobuOkresu;

    string IAuditSubject.ResourceId => $"{Rok:D4}-{Miesiac:D2}";
}

public sealed class OtworzOkresEwidencjiValidator : AbstractValidator<OtworzOkresEwidencji>
{
    public OtworzOkresEwidencjiValidator()
    {
        RuleFor(x => x.Rok).InclusiveBetween(2000, 2200);
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12);
        RuleFor(x => x.Uzasadnienie).NotEmpty().MaximumLength(WpisEwidencji.MaksymalnaDlugoscUzasadnienia);
    }
}

internal sealed class OkresyEwidencjiHandler(IEwidencjaPrzychodowRepository ewidencja, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time) :
    IRequestHandler<OkresyEwidencji, Result<IReadOnlyList<OkresEwidencjiDto>>>,
    IRequestHandler<ZamknijOkresEwidencji, Result<OkresEwidencjiDto>>,
    IRequestHandler<OtworzOkresEwidencji, Result<OkresEwidencjiDto>>
{
    public async Task<Result<IReadOnlyList<OkresEwidencjiDto>>> Handle(OkresyEwidencji request, CancellationToken cancellationToken)
    {
        var rok = request.Rok ?? kalendarz.Today().Year;
        var okresy = (await ewidencja.OkresyAsync(rok, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.Miesiac);
        var zapisy = await ewidencja.ZaksiegowaneAsync(rok, cancellationToken).ConfigureAwait(false);
        var wynik = new List<OkresEwidencjiDto>(12);
        for (var m = 1; m <= 12; m++)
        {
            var szkice = await ewidencja.RoboczeAsync(rok, m, cancellationToken).ConfigureAwait(false);
            wynik.Add(Dto(rok, m, okresy.GetValueOrDefault(m), szkice.Count, zapisy));
        }

        return wynik;
    }

    public async Task<Result<OkresEwidencjiDto>> Handle(ZamknijOkresEwidencji request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if ((await ewidencja.RoboczeAsync(request.Rok, request.Miesiac, cancellationToken).ConfigureAwait(false)).Count is > 0 and var szkice)
        {
            return Error.BusinessRule("ryczalt.okres_szkice", $"W miesiącu są szkice ({szkice}) — zaksięguj je albo usuń przed zamknięciem.").WithArgs(("liczba", szkice));
        }

        if (new DateOnly(request.Rok, request.Miesiac, 1).AddMonths(1) > kalendarz.Today())
        {
            return Error.BusinessRule("ryczalt.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        var okres = await ewidencja.OkresAsync(request.Rok, request.Miesiac, cancellationToken).ConfigureAwait(false);
        if (okres is null)
        {
            okres = OkresEwidencji.Utworz(new(ids.NewId()), tenantId, request.Rok, request.Miesiac, time.GetUtcNow());
            ewidencja.Add(okres);
        }

        var wynik = okres.Zamknij(time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await DtoAsync(okres, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<OkresEwidencjiDto>> Handle(OtworzOkresEwidencji request, CancellationToken cancellationToken)
    {
        if (await ewidencja.OkresAsync(request.Rok, request.Miesiac, cancellationToken).ConfigureAwait(false) is not { } okres)
        {
            return Error.BusinessRule("ryczalt.okres_otwarty", "Miesiąc ewidencji jest otwarty.");
        }

        var wynik = okres.Otworz(request.Uzasadnienie, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await DtoAsync(okres, cancellationToken).ConfigureAwait(false);
    }

    private static OkresEwidencjiDto Dto(int rok, int miesiac, OkresEwidencji? okres, int szkice, IReadOnlyList<WpisEwidencji> zapisy)
    {
        var wMiesiacu = zapisy.Where(z => z.Miesiac == miesiac).ToList();
        return new(rok, miesiac, okres?.Zamkniety ?? false, szkice, wMiesiacu.Count, wMiesiacu.Sum(z => z.Razem), okres?.ZmienionoO, okres?.Uzasadnienie);
    }

    private async Task<OkresEwidencjiDto> DtoAsync(OkresEwidencji okres, CancellationToken ct) => Dto(
        okres.Rok, okres.Miesiac, okres, (await ewidencja.RoboczeAsync(okres.Rok, okres.Miesiac, ct).ConfigureAwait(false)).Count, await ewidencja.ZaksiegowaneAsync(okres.Rok, ct).ConfigureAwait(false));
}

// ---------- Akcje ----------

internal sealed class WpisEwidencjiActionProvider : IActionProvider<WpisEwidencjiDto>
{
    public IEnumerable<ActionDefinition> GetActions(WpisEwidencjiDto w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var baza = $"/api/v1/ewidencja-przychodow/{w.Id}";
        if (w.Status == nameof(StatusWpisuEwidencji.Roboczy))
        {
            yield return new ActionDefinition(new ResourceAction("edytuj", "ryczalt.akcja.edytuj", "PUT", baza), "ryczalt.edycja");
            yield return new ActionDefinition(new ResourceAction("usun", "ryczalt.akcja.usun", "DELETE", baza), "ryczalt.edycja");
            yield return new ActionDefinition(new ResourceAction("zaksieguj", "ryczalt.akcja.zaksieguj", "POST", "/api/v1/ewidencja-przychodow/zaksieguj"), "ryczalt.ksieguj");
            yield break;
        }

        yield return new ActionDefinition(
            new ResourceAction("storno", "ryczalt.akcja.storno", "POST", $"{baza}/storno"), "ryczalt.ksieguj",
            w.Rodzaj == nameof(RodzajWpisuEwidencji.Storno) ? "ryczalt.akcja.storna_nie_koryguje" : null);
    }
}

internal sealed class WpisEwidencjiActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        EwidencjaSupport.TypZasobu, "Zapis ewidencji przychodów", typeof(WpisEwidencjiDto), r => ((WpisEwidencjiDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "ryczalt.edycja"),
            new ActionDescriptor("usun", "Usuń szkic", "ryczalt.edycja"),
            new ActionDescriptor("zaksieguj", "Zaksięguj", "ryczalt.ksieguj"),
            new ActionDescriptor("storno", "Storno", "ryczalt.ksieguj"),
        ]);
}
