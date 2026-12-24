using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pojazdy;

public sealed record PrzejazdDane(
    DateOnly Data, string? Cel, string? Trasa, int? Km, string? Kierowca, bool Udostepnienie = false, int? LicznikWydania = null, int? LicznikZwrotu = null)
{
    internal DanePrzejazdu DoDomeny() => new(Data, Cel, Trasa, Km, Kierowca, Udostepnienie, LicznikWydania, LicznikZwrotu);
}

/// <summary>Wpis ewidencji; <paramref name="Numer"/> liczy się od początku ewidencji, w kolejności dat.</summary>
public sealed record PrzejazdDto(
    Guid Id, int? Numer, DateOnly Data, string Cel, string? Trasa, int Km, string Kierowca, bool Udostepnienie, int? LicznikWydania, int? LicznikZwrotu, bool Zamkniety)
{
    internal static PrzejazdDto Z(Przejazd x, int? numer, Pojazd p) => new(
        x.Id.Value, numer, x.Data, x.Cel, x.Trasa, x.Km, x.Kierowca, x.Udostepnienie, x.LicznikWydania, x.LicznikZwrotu, p.MoznaZmienicWpis(x.Data).IsFailure);
}

public sealed record PrzebiegDto(IReadOnlyList<PrzejazdDto> Wpisy, int Km);

[RequiresPermission("pojazdy.odczyt")]
[AllowApiKey]
public sealed record EwidencjaPrzebiegu(Guid PojazdId, DateOnly Od, DateOnly Do) : IQuery<PrzebiegDto>, ITenantScoped;

public sealed class EwidencjaPrzebieguValidator : AbstractValidator<EwidencjaPrzebiegu>
{
    public EwidencjaPrzebieguValidator() =>
        RuleFor(x => x.Do).Must((x, d) => d >= x.Od && d.DayNumber - x.Od.DayNumber <= 366).WithErrorCode("pojazd.zakres").WithMessage("Okres: od początku do końca, najwyżej rok.");
}

internal sealed class EwidencjaPrzebieguHandler(IPojazdRepository pojazdy) : IRequestHandler<EwidencjaPrzebiegu, Result<PrzebiegDto>>
{
    public async Task<Result<PrzebiegDto>> Handle(EwidencjaPrzebiegu request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.PojazdId), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var wpisy = await NumerujAsync(pojazdy, p, request.Od, request.Do, cancellationToken).ConfigureAwait(false);
        return new PrzebiegDto([.. wpisy.Select(w => PrzejazdDto.Z(w.Wpis, w.Numer, p))], wpisy.Sum(w => w.Wpis.Km));
    }

    /// <summary>Wpisy okresu z numerami liczonymi od początku ewidencji, do której należą.</summary>
    internal static async Task<IReadOnlyList<(int Numer, Przejazd Wpis)>> NumerujAsync(IPojazdRepository pojazdy, Pojazd p, DateOnly od, DateOnly @do, CancellationToken ct)
    {
        var poczatek = p.Okresy.LastOrDefault(o => o.Ewidencja && o.Od <= od)?.Od ?? od;
        var wynik = new List<(int, Przejazd)>();
        var (numer, okres) = (0, (OkresUzytkowania?)null);
        foreach (var w in await pojazdy.PrzejazdyAsync(p.Id, poczatek, @do, ct).ConfigureAwait(false))
        {
            var biezacy = p.NaDzien(w.Data);
            numer = biezacy == okres ? numer + 1 : 1;
            okres = biezacy;
            if (w.Data >= od)
            {
                wynik.Add((numer, w));
            }
        }

        return wynik;
    }
}

[RequiresPermission("pojazdy.przebieg")]
[AllowApiKey]
public sealed record DodajPrzejazd(Guid PojazdId, PrzejazdDane Dane) : ICommand<PrzejazdDto>, ITenantScoped, IIdempotentCommand, IAuditSubject
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => PojazdId.ToString();
}

public sealed class DodajPrzejazdValidator : AbstractValidator<DodajPrzejazd>
{
    public DodajPrzejazdValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Data).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.").When(x => x.Dane is not null);
    }
}

[RequiresPermission("pojazdy.przebieg")]
[AllowApiKey]
public sealed record ZmienPrzejazd(Guid PojazdId, Guid Id, PrzejazdDane Dane) : ICommand<PrzejazdDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => PojazdId.ToString();
}

public sealed class ZmienPrzejazdValidator : AbstractValidator<ZmienPrzejazd>
{
    public ZmienPrzejazdValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Data).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data: rok 2000–2200.").When(x => x.Dane is not null);
    }
}

[RequiresPermission("pojazdy.przebieg")]
public sealed record UsunPrzejazd(Guid PojazdId, Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PojazdySupport.TypZasobu;

    string IAuditSubject.ResourceId => PojazdId.ToString();
}

internal sealed class PrzejazdyHandler(IPojazdRepository pojazdy, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<DodajPrzejazd, Result<PrzejazdDto>>, IRequestHandler<ZmienPrzejazd, Result<PrzejazdDto>>, IRequestHandler<UsunPrzejazd, Result>
{
    private static readonly Error NieIstnieje = Error.NotFound("przejazd.nie_istnieje", "Wpis ewidencji nie istnieje.");

    public async Task<Result<PrzejazdDto>> Handle(DodajPrzejazd request, CancellationToken cancellationToken)
    {
        if (await pojazdy.GetAsync(new PojazdId(request.PojazdId), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PojazdySupport.NieIstnieje;
        }

        var data = Data(request.Dane);
        var wpis = data.IsFailure ? data.Error : Przejazd.Utworz(new PrzejazdId(ids.NewId()), p, request.Dane.DoDomeny(), time.GetUtcNow());
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        pojazdy.Add(wpis.Value);
        p.OdnotujZmianeWpisow();
        return PrzejazdDto.Z(wpis.Value, null, p);
    }

    public async Task<Result<PrzejazdDto>> Handle(ZmienPrzejazd request, CancellationToken cancellationToken)
    {
        if (await ZnajdzAsync(request.PojazdId, request.Id, cancellationToken).ConfigureAwait(false) is not var (p, wpis))
        {
            return NieIstnieje;
        }

        var data = Data(request.Dane);
        var wynik = data.IsFailure ? data : wpis.Zmien(p, request.Dane.DoDomeny());
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        p.OdnotujZmianeWpisow();
        return PrzejazdDto.Z(wpis, null, p);
    }

    public async Task<Result> Handle(UsunPrzejazd request, CancellationToken cancellationToken)
    {
        if (await ZnajdzAsync(request.PojazdId, request.Id, cancellationToken).ConfigureAwait(false) is not var (p, wpis))
        {
            return NieIstnieje;
        }

        var mozna = p.MoznaZmienicWpis(wpis.Data);
        if (mozna.IsSuccess)
        {
            pojazdy.Remove(wpis);
            p.OdnotujZmianeWpisow();
        }

        return mozna;
    }

    private Result Data(PrzejazdDane d) => d.Data > kalendarz.Today()
        ? Error.Validation("przejazd.niepoprawny", "Wpis ewidencji przebiegu jest niepoprawny.", new Dictionary<string, string[]> { ["data"] = ["Wpis dotyczy odbytego wyjazdu — data nie może być przyszła."] })
        : Result.Success();

    private async Task<(Pojazd Pojazd, Przejazd Wpis)?> ZnajdzAsync(Guid pojazdId, Guid id, CancellationToken ct) =>
        await pojazdy.GetAsync(new PojazdId(pojazdId), ct).ConfigureAwait(false) is { } p && await pojazdy.PrzejazdAsync(p.Id, new PrzejazdId(id), ct).ConfigureAwait(false) is { } w ? (p, w) : null;
}

/// <summary>Wydruk ewidencji przebiegu z danymi wymaganymi przez art. 86a ust. 7 ustawy o VAT (PDF, CSV i XLSX z mechanizmu raportów).</summary>
internal sealed class EwidencjaPrzebieguRaport(IPojazdRepository pojazdy, ITranslator translator) : IReportDefinition
{
    public const string Kod = "pojazdy.przebieg";

    public string Code => Kod;

    public string Name => translator.T("pojazd.raport.nazwa");

    public string Description => translator.T("pojazd.raport.opis");

    public string? RequiredPermission => "pojazdy.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("pojazd", translator.T("pojazd.pole.numer_rejestracyjny"), ReportParameterType.Text, Required: true, MaxLength: 40),
        new("od", translator.T("pojazd.raport.od"), ReportParameterType.Date, Required: true),
        new("do", translator.T("pojazd.raport.do"), ReportParameterType.Date, Required: true),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var (szukany, od, @do) = (parameters.Text("pojazd") ?? string.Empty, parameters.Date("od") ?? default, parameters.Date("do") ?? default);
        var numer = Pojazd.NormalizujNumer(szukany);
        var p = (await pojazdy.ListAsync(null, cancellationToken).ConfigureAwait(false)).OrderBy(x => !x.Uzywany)
            .FirstOrDefault(x => x.NumerRejestracyjny == numer || (Guid.TryParse(szukany, out var id) && x.Id.Value == id));
        if (p is null || @do < od)
        {
            return Error.Validation(
                "raporty.parametry", "Parametry raportu są niepoprawne.",
                new Dictionary<string, string[]> { [p is null ? "parametry.pojazd" : "parametry.do"] = [translator.T(p is null ? "pojazd.nie_istnieje" : "pojazd.zakres")] });
        }

        IReadOnlyList<ReportColumn> kolumny =
        [
            new("numer", translator.T("przejazd.pole.numer"), ReportColumnType.Whole), new("data", translator.T("przejazd.pole.data"), ReportColumnType.Date),
            new("cel", translator.T("przejazd.pole.cel"), ReportColumnType.Text), new("trasa", translator.T("przejazd.pole.trasa"), ReportColumnType.Text),
            new("km", translator.T("przejazd.pole.km"), ReportColumnType.Whole), new("kierowca", translator.T("przejazd.pole.kierowca"), ReportColumnType.Text),
        ];
        var wiersze = new List<IReadOnlyList<object?>>();
        void Opis(string klucz, params (string Nazwa, object? Wartosc)[] args) =>
            wiersze.Add([null, null, translator.T(klucz, args.ToDictionary(a => a.Nazwa, a => a.Wartosc, StringComparer.Ordinal)), null, null, null]);
        static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        Opis("pojazd.raport.pojazd", ("numer", p.NumerRejestracyjny), ("nazwa", p.Nazwa));
        foreach (var o in p.Okresy.Where((o, i) => o.Ewidencja && o.Od <= @do && (i + 1 == p.Okresy.Count || p.Okresy[i + 1].Od > od)))
        {
            Opis("pojazd.raport.start", ("data", D(o.Od)), ("licznik", o.LicznikOd));
        }

        var wpisy = await EwidencjaPrzebieguHandler.NumerujAsync(pojazdy, p, od, @do, cancellationToken).ConfigureAwait(false);
        foreach (var (lp, w) in wpisy)
        {
            if (wiersze.Count >= context.MaxRows)
            {
                return new ReportResult(kolumny, wiersze, Truncated: true);
            }

            var trasa = w.Udostepnienie
                ? translator.T("pojazd.raport.udostepnienie", new Dictionary<string, object?> { ["od"] = w.LicznikWydania, ["do"] = w.LicznikZwrotu, ["trasa"] = w.Trasa ?? string.Empty })
                : w.Trasa;
            wiersze.Add([lp, w.Data, w.Cel, trasa, w.Km, w.Kierowca]);
        }

        wiersze.Add([null, null, translator.T("pojazd.raport.razem"), null, wpisy.Sum(w => w.Wpis.Km), null]);
        foreach (var z in p.Zamkniecia.Where(z => z.Do >= od && z.Od <= @do))
        {
            Opis("pojazd.raport.zamkniecie", ("od", D(z.Od)), ("do", D(z.Do)), ("licznikOd", z.LicznikOd), ("licznikDo", z.LicznikDo), ("km", z.Km));
        }

        return new ReportResult(kolumny, wiersze);
    }
}
