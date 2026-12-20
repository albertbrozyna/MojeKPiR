using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

// ---------- Kontrakty ----------

public sealed record KryteriaWpisowKpir(int Rok, int? Miesiac, StatusWpisuKpir? Status, string? Fraza, int Pominiecie, int Limit);

public interface IWpisKpirRepository
{
    void Add(WpisKpir wpis);

    void Remove(WpisKpir wpis);

    Task<WpisKpir?> GetAsync(WpisKpirId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WpisKpir>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy): zaksięgowane wg Lp, potem robocze wg daty zdarzenia.</summary>
    Task<IReadOnlyList<WpisKpir>> SearchAsync(KryteriaWpisowKpir kryteria, CancellationToken cancellationToken);

    /// <summary>Zapisy robocze (bufor) miesiąca w kolejności księgowania: data zdarzenia, utworzenie, id.</summary>
    Task<IReadOnlyList<WpisKpir>> RoboczeAsync(int rok, int miesiac, CancellationToken cancellationToken);

    /// <summary>Zaksięgowane zapisy roku od stycznia do <paramref name="miesiacDo"/> włącznie (sumy miesięczne i narastające).</summary>
    Task<IReadOnlyList<WpisKpir>> ZaksiegowaneAsync(int rok, int miesiacDo, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<(int Miesiac, StatusWpisuKpir Status), int>> LiczbyAsync(int rok, CancellationToken cancellationToken);

    Task<WpisKpir?> StornoDlaAsync(Guid wpisId, CancellationToken cancellationToken);

    void AddWersja(WersjaTresciWpisuKpir wersja);

    Task<IReadOnlyList<WersjaTresciWpisuKpir>> WersjeAsync(WpisKpirId wpisId, CancellationToken cancellationToken);
}

public interface IOkresKpirRepository
{
    void Add(OkresKpir okres);

    Task<OkresKpir?> GetAsync(int rok, int miesiac, CancellationToken cancellationToken);

    Task<IReadOnlyList<OkresKpir>> ListAsync(int rok, CancellationToken cancellationToken);

    /// <summary>Okresy nieotwarte (zamknięte lub zablokowane) kończące się w dniu <paramref name="od"/> lub później.</summary>
    Task<IReadOnlyList<OkresKpir>> NieotwarteOdAsync(DateOnly od, CancellationToken cancellationToken);
}

/// <summary>Liczniki Lp księgi (rocznej i miesięcznej) — atomowe w transakcji, bez luk (rollback wycofuje zwiększenie).</summary>
public interface ILicznikLpKpir
{
    Task<(int Lp, int LpMiesiac)> NastepnyAsync(int rok, int miesiac, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record DaneWpisuKpirDto(
    DateOnly DataZdarzenia,
    bool Zbiorczy,
    IReadOnlyDictionary<string, string?>? Teksty,
    string? KodKrajuIdentyfikatora,
    IReadOnlyDictionary<string, decimal>? Kwoty,
    string? PodstawaDowoduWewnetrznego = null,
    IReadOnlyDictionary<string, string?>? DaneDowoduWewnetrznego = null)
{
    internal DaneWpisuKpir DoDomeny() =>
        new(DataZdarzenia, Zbiorczy, Teksty, KodKrajuIdentyfikatora, Kwoty, PodstawaDowoduWewnetrznego, DaneDowoduWewnetrznego);
}

public sealed record TrescWpisuKpirDto(
    IReadOnlyDictionary<string, string?>? Teksty,
    string? KodKrajuIdentyfikatora,
    string? PodstawaDowoduWewnetrznego = null,
    IReadOnlyDictionary<string, string?>? DaneDowoduWewnetrznego = null)
{
    internal TrescWpisuKpir DoDomeny() => new(Teksty, KodKrajuIdentyfikatora, PodstawaDowoduWewnetrznego, DaneDowoduWewnetrznego);
}

public sealed record WpisKpirDto(
    Guid Id, string Status, string Rodzaj, string WersjaWzoru, DateOnly DataZdarzenia, int Rok, int Miesiac, int? Lp, int? LpMiesiac, bool Zbiorczy,
    IReadOnlyDictionary<string, string> Teksty, string? KodKrajuIdentyfikatora, IReadOnlyDictionary<string, decimal> Kwoty,
    string? PodstawaDowoduWewnetrznego, IReadOnlyDictionary<string, string> DaneDowoduWewnetrznego, Guid? PowiazanyWpisId, string? Uzasadnienie,
    int WersjaTresci, DateTimeOffset UtworzonoO, DateTimeOffset? ZaksiegowanoO, Guid? DokumentZrodlowyId = null, string? RegulaZrodlowa = null)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static WpisKpirDto Z(WpisKpir w) => new(
        w.Id.Value, w.Status.ToString(), w.Rodzaj.ToString(), w.WersjaWzoru, w.DataZdarzenia, w.Rok, w.Miesiac, w.Lp, w.LpMiesiac, w.Zbiorczy,
        w.Teksty, w.KodKrajuIdentyfikatora, w.Kwoty, w.PodstawaDowoduWewnetrznego, w.DaneDowoduWewnetrznego, w.PowiazanyWpisId, w.Uzasadnienie,
        w.WersjaTresci, w.UtworzonoO, w.ZaksiegowanoO, w.DokumentZrodlowyId, w.RegulaZrodlowa);
}

public sealed record WersjaTresciWpisuKpirDto(
    int Wersja, IReadOnlyDictionary<string, string> Teksty, string? KodKrajuIdentyfikatora, string? PodstawaDowoduWewnetrznego,
    IReadOnlyDictionary<string, string> DaneDowoduWewnetrznego, string Uzasadnienie, DateTimeOffset ZastapionoO, Guid? ZastapilUzytkownikId);

public sealed record ZaksiegowanyWpisKpirDto(Guid Id, int Lp, int LpMiesiac);

public sealed record OkresKpirDto(int Rok, int Miesiac, string Status, int Robocze, int Zaksiegowane, DateTimeOffset? ZmienionoO, string? Uzasadnienie);

public sealed record SumaKolumnyKpirDto(int Kolumna, string Kod, string Etykieta, string Sumowanie, decimal Miesiac, decimal Narastajaco);

public sealed record PodsumowanieKpirDto(int Rok, int Miesiac, string WersjaWzoru, int LiczbaZapisow, IReadOnlyList<SumaKolumnyKpirDto> Kolumny);

// ---------- Wsparcie ----------

public static class KsiegaKpirSupport
{
    public const string TypZasobu = "wpis-kpir";
    public const string TypZasobuOkresu = "okres-kpir";
    public static readonly Error NieIstnieje = Error.NotFound("kpir.wpis_nie_istnieje", "Zapis księgi nie istnieje.");

    public static Error OkresNieotwarty(int rok, int miesiac, StatusOkresuKpir status) => Error.BusinessRule(
        "kpir.okres_zamkniety", $"Okres {rok:D4}-{miesiac:D2} księgi jest zamknięty lub zablokowany — najpierw go odblokuj.")
        .WithArgs(("okres", $"{rok:D4}-{miesiac:D2}"), ("status", status.ToString()));

    public static async Task<Result> SprawdzOtwartyAsync(IOkresKpirRepository okresy, DateOnly data, CancellationToken ct)
    {
        var okres = await okresy.GetAsync(data.Year, data.Month, ct).ConfigureAwait(false);
        return okres is null || okres.Status == StatusOkresuKpir.Otwarty ? Result.Success() : OkresNieotwarty(data.Year, data.Month, okres.Status);
    }

    public static async Task<Result<WzorKpir>> WzorAsync(IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var wzor = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(KpirRuleKeys.Wzor);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var poprawny = wzor.Value.Waliduj();
        return poprawny.IsFailure ? poprawny.Error : wzor.Value;
    }

    /// <summary>Podstawa dowodu wewnętrznego ze słownika obowiązującego w dniu zdarzenia (<c>null</c> — nie podano kodu lub nieznany kod; domena zgłosi błąd).</summary>
    public static async Task<Result<PodstawaDowoduWewnetrznego?>> PodstawaAsync(IRuleSetResolver reguly, DateOnly data, string? kod, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(kod))
        {
            return Result<PodstawaDowoduWewnetrznego?>.Success(null);
        }

        var slownik = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(KpirRuleKeys.PodstawyDowoduWewnetrznego);
        return slownik.IsFailure
            ? slownik.Error
            : Result<PodstawaDowoduWewnetrznego?>.Success(slownik.Value.FirstOrDefault(p => p.Kod == kod.Trim()));
    }

    public static Result<(int Rok, int Miesiac)> ParsujOkres(string? okres) =>
        okres is { Length: 7 } && okres[4] == '-' && int.TryParse(okres.AsSpan(0, 4), out var rok) && int.TryParse(okres.AsSpan(5, 2), out var miesiac)
            && rok is >= 2000 and <= 2200 && miesiac is >= 1 and <= 12
            ? (rok, miesiac)
            : Error.Validation("kpir.okres", "Okres w formacie RRRR-MM.");
}

internal static class KpirWalidacja
{
    public static bool Rok(int rok) => rok is >= 2000 and <= 2200;

    public static bool Data(DateOnly data) => Rok(data.Year);
}

public sealed class DaneWpisuKpirDtoValidator : AbstractValidator<DaneWpisuKpirDto>
{
    public DaneWpisuKpirDtoValidator()
    {
        RuleFor(x => x.DataZdarzenia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data zdarzenia: rok 2000–2200.");
        RuleFor(x => x.Teksty).Must(t => t is null || t.Count <= 50).WithMessage("Najwyżej 50 pól tekstowych.");
        RuleFor(x => x.Kwoty).Must(k => k is null || k.Count <= 50).WithMessage("Najwyżej 50 kwot.");
        RuleFor(x => x.DaneDowoduWewnetrznego).Must(d => d is null || d.Count <= 50).WithMessage("Najwyżej 50 danych dowodu.");
    }
}

// ---------- Zapytania ----------

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record ListaWpisowKpir(int Rok, int? Miesiac, string? Status, string? Fraza, int? Limit, string? Kursor)
    : IQuery<CursorPage<WpisKpirDto>>, ITenantScoped;

public sealed class ListaWpisowKpirValidator : AbstractValidator<ListaWpisowKpir>
{
    public ListaWpisowKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.data").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12);
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusWpisuKpir>(s, true, out _) && !int.TryParse(s, out _))
            .When(x => !string.IsNullOrEmpty(x.Status)).WithMessage("Status: Roboczy lub Zaksiegowany.");
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
    }
}

internal sealed class ListaWpisowKpirHandler(IWpisKpirRepository wpisy, ICursorCodec cursors)
    : IRequestHandler<ListaWpisowKpir, Result<CursorPage<WpisKpirDto>>>
{
    public async Task<Result<CursorPage<WpisKpirDto>>> Handle(ListaWpisowKpir request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var klucz = $"{request.Rok}:{request.Miesiac}:{request.Status}:{request.Fraza}";
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != klucz || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        StatusWpisuKpir? status = Enum.TryParse<StatusWpisuKpir>(request.Status, true, out var s) ? s : null;
        var wiersze = await wpisy.SearchAsync(
            new KryteriaWpisowKpir(request.Rok, request.Miesiac, status, request.Fraza?.Trim(), przesuniecie, page.Limit), cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode($"{klucz}|{przesuniecie + page.Limit}") : null;
        return new CursorPage<WpisKpirDto>([.. wiersze.Take(page.Limit).Select(WpisKpirDto.Z)], next);
    }
}

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record PobierzWpisKpir(Guid Id) : IQuery<WpisKpirDto>, ITenantScoped;

internal sealed class PobierzWpisKpirHandler(IWpisKpirRepository wpisy) : IRequestHandler<PobierzWpisKpir, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(PobierzWpisKpir request, CancellationToken cancellationToken) =>
        await wpisy.GetAsync(new WpisKpirId(request.Id), cancellationToken).ConfigureAwait(false) is { } w ? WpisKpirDto.Z(w) : KsiegaKpirSupport.NieIstnieje;
}

/// <summary>Poprzednie wersje treści zapisu (korekty treści — § 6 ust. 2 pkt 1), od najnowszej.</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record WersjeWpisuKpir(Guid Id) : IQuery<IReadOnlyList<WersjaTresciWpisuKpirDto>>, ITenantScoped;

internal sealed class WersjeWpisuKpirHandler(IWpisKpirRepository wpisy) : IRequestHandler<WersjeWpisuKpir, Result<IReadOnlyList<WersjaTresciWpisuKpirDto>>>
{
    public async Task<Result<IReadOnlyList<WersjaTresciWpisuKpirDto>>> Handle(WersjeWpisuKpir request, CancellationToken cancellationToken)
    {
        var id = new WpisKpirId(request.Id);
        if (await wpisy.GetAsync(id, cancellationToken).ConfigureAwait(false) is null)
        {
            return KsiegaKpirSupport.NieIstnieje;
        }

        var wersje = await wpisy.WersjeAsync(id, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<WersjaTresciWpisuKpirDto>>.Success([.. wersje.OrderByDescending(w => w.Wersja).Select(w => new WersjaTresciWpisuKpirDto(
            w.Wersja, w.Teksty, w.KodKrajuIdentyfikatora, w.PodstawaDowoduWewnetrznego, w.DaneDowoduWewnetrznego, w.Uzasadnienie, w.ZastapionoO, w.ZastapilUzytkownikId))]);
    }
}

[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record OkresyKpir(int Rok) : IQuery<IReadOnlyList<OkresKpirDto>>, ITenantScoped;

public sealed class OkresyKpirValidator : AbstractValidator<OkresyKpir>
{
    public OkresyKpirValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.data").WithMessage("Rok 2000–2200.");
}

internal sealed class OkresyKpirHandler(IOkresKpirRepository okresy, IWpisKpirRepository wpisy) : IRequestHandler<OkresyKpir, Result<IReadOnlyList<OkresKpirDto>>>
{
    public async Task<Result<IReadOnlyList<OkresKpirDto>>> Handle(OkresyKpir request, CancellationToken cancellationToken)
    {
        var zapisane = (await okresy.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.Miesiac);
        var liczby = await wpisy.LiczbyAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<OkresKpirDto>>.Success([.. Enumerable.Range(1, 12).Select(m =>
        {
            var o = zapisane.GetValueOrDefault(m);
            return new OkresKpirDto(
                request.Rok, m, (o?.Status ?? StatusOkresuKpir.Otwarty).ToString(), liczby.GetValueOrDefault((m, StatusWpisuKpir.Roboczy)),
                liczby.GetValueOrDefault((m, StatusWpisuKpir.Zaksiegowany)), o?.ZmienionoO, o?.Uzasadnienie);
        })]);
    }
}

/// <summary>Sumy kolumn kwotowych wzoru za miesiąc i narastająco od początku roku (zapisy zaksięgowane; objaśnienie 19 wzoru).</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record PodsumowanieKpir(string Okres) : IQuery<PodsumowanieKpirDto>, ITenantScoped;

public sealed class PodsumowanieKpirValidator : AbstractValidator<PodsumowanieKpir>
{
    public PodsumowanieKpirValidator() =>
        RuleFor(x => x.Okres).Must(o => KsiegaKpirSupport.ParsujOkres(o).IsSuccess).WithErrorCode("kpir.okres").WithMessage("Okres w formacie RRRR-MM.");
}

internal sealed class PodsumowanieKpirHandler(IWpisKpirRepository wpisy, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<PodsumowanieKpir, Result<PodsumowanieKpirDto>>
{
    public async Task<Result<PodsumowanieKpirDto>> Handle(PodsumowanieKpir request, CancellationToken cancellationToken)
    {
        var (rok, miesiac) = KsiegaKpirSupport.ParsujOkres(request.Okres).Value;
        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, new DateOnly(rok, miesiac, 1).AddMonths(1).AddDays(-1), cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var zapisy = await wpisy.ZaksiegowaneAsync(rok, miesiac, cancellationToken).ConfigureAwait(false);
        var wMiesiacu = zapisy.Where(z => z.Miesiac == miesiac).ToList();
        var kolumny = wzor.Value.Pola
            .Where(p => p.Rodzaj == RodzajPolaKpir.Kwota)
            .OrderBy(p => p.Kolumna)
            .Select(p => new SumaKolumnyKpirDto(
                p.Kolumna, p.Kod, translator.T($"kpir.pole.{p.Kod}"), p.Sumowanie.ToString(),
                wMiesiacu.Sum(z => z.Kwoty.GetValueOrDefault(p.Kod)), zapisy.Sum(z => z.Kwoty.GetValueOrDefault(p.Kod))))
            .ToList();
        return new PodsumowanieKpirDto(rok, miesiac, wzor.Value.Wersja, wMiesiacu.Count, kolumny);
    }
}

// ---------- Komendy: bufor ----------

[RequiresPermission("kpir.edycja")]
[AllowApiKey]
public sealed record UtworzWpisKpir(DaneWpisuKpirDto Dane) : ICommand<WpisKpirDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzWpisKpirValidator : AbstractValidator<UtworzWpisKpir>
{
    public UtworzWpisKpirValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneWpisuKpirDtoValidator());
}

internal sealed class UtworzWpisKpirHandler(
    IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzWpisKpir, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(UtworzWpisKpir request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var data = request.Dane.DataZdarzenia;
        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, data, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, data, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var podstawa = await KsiegaKpirSupport.PodstawaAsync(reguly, data, request.Dane.PodstawaDowoduWewnetrznego, cancellationToken).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return podstawa.Error;
        }

        var wpis = WpisKpir.Utworz(new WpisKpirId(ids.NewId()), tenantId, wzor.Value, request.Dane.DoDomeny(), podstawa.Value, time.GetUtcNow());
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        wpisy.Add(wpis.Value);
        return WpisKpirDto.Z(wpis.Value);
    }
}

[RequiresPermission("kpir.edycja")]
[AllowApiKey]
public sealed record ZmienWpisKpir(Guid Id, DaneWpisuKpirDto Dane) : ICommand<WpisKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienWpisKpirValidator : AbstractValidator<ZmienWpisKpir>
{
    public ZmienWpisKpirValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneWpisuKpirDtoValidator());
}

internal sealed class ZmienWpisKpirHandler(IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly)
    : IRequestHandler<ZmienWpisKpir, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(ZmienWpisKpir request, CancellationToken cancellationToken)
    {
        if (await wpisy.GetAsync(new WpisKpirId(request.Id), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return KsiegaKpirSupport.NieIstnieje;
        }

        foreach (var data in new[] { wpis.DataZdarzenia, request.Dane.DataZdarzenia })
        {
            var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, data, cancellationToken).ConfigureAwait(false);
            if (otwarty.IsFailure)
            {
                return otwarty.Error;
            }
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, request.Dane.DataZdarzenia, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var podstawa = await KsiegaKpirSupport.PodstawaAsync(reguly, request.Dane.DataZdarzenia, request.Dane.PodstawaDowoduWewnetrznego, cancellationToken).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return podstawa.Error;
        }

        var wynik = wpis.Zmien(wzor.Value, request.Dane.DoDomeny(), podstawa.Value);
        return wynik.IsFailure ? wynik.Error : WpisKpirDto.Z(wpis);
    }
}

[RequiresPermission("kpir.edycja")]
[AllowApiKey]
public sealed record UsunWpisKpir(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunWpisKpirHandler(IWpisKpirRepository wpisy, IOkresKpirRepository okresy) : IRequestHandler<UsunWpisKpir, Result>
{
    public async Task<Result> Handle(UsunWpisKpir request, CancellationToken cancellationToken)
    {
        if (await wpisy.GetAsync(new WpisKpirId(request.Id), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return KsiegaKpirSupport.NieIstnieje;
        }

        var mozna = wpis.MoznaUsunac();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, wpis.DataZdarzenia, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty;
        }

        wpisy.Remove(wpis);
        return Result.Success();
    }
}

// ---------- Komendy: księgowanie i korekty ----------

/// <summary>Przeniesienie zapisów z bufora do księgi: wskazanych (<see cref="Ids"/>) albo wszystkich roboczych miesiąca (<see cref="Okres"/> RRRR-MM).</summary>
[RequiresPermission("kpir.ksieguj")]
[AllowApiKey]
public sealed record ZaksiegujWpisyKpir(IReadOnlyList<Guid>? Ids, string? Okres) : ICommand<IReadOnlyList<ZaksiegowanyWpisKpirDto>>, ITenantScoped;

public sealed class ZaksiegujWpisyKpirValidator : AbstractValidator<ZaksiegujWpisyKpir>
{
    public ZaksiegujWpisyKpirValidator()
    {
        RuleFor(x => x).Must(x => (x.Ids is { Count: > 0 }) ^ !string.IsNullOrEmpty(x.Okres))
            .WithErrorCode("kpir.ksiegowanie_zakres").WithMessage("Podaj listę zapisów albo okres (RRRR-MM), nie oba naraz.");
        RuleFor(x => x.Ids).Must(i => i is null || (i.Count <= 1000 && i.Distinct().Count() == i.Count)).WithMessage("Najwyżej 1000 różnych zapisów.");
        RuleFor(x => x.Okres).Must(o => KsiegaKpirSupport.ParsujOkres(o).IsSuccess).When(x => !string.IsNullOrEmpty(x.Okres))
            .WithErrorCode("kpir.okres").WithMessage("Okres w formacie RRRR-MM.");
    }
}

internal sealed class ZaksiegujWpisyKpirHandler(IWpisKpirRepository wpisy, IOkresKpirRepository okresy, ILicznikLpKpir liczniki, TimeProvider time)
    : IRequestHandler<ZaksiegujWpisyKpir, Result<IReadOnlyList<ZaksiegowanyWpisKpirDto>>>
{
    public async Task<Result<IReadOnlyList<ZaksiegowanyWpisKpirDto>>> Handle(ZaksiegujWpisyKpir request, CancellationToken cancellationToken)
    {
        IReadOnlyList<WpisKpir> doZaksiegowania;
        if (request.Ids is { Count: > 0 } ids)
        {
            var znalezione = await wpisy.GetManyAsync(ids, cancellationToken).ConfigureAwait(false);
            if (znalezione.Count != ids.Count)
            {
                return KsiegaKpirSupport.NieIstnieje;
            }

            doZaksiegowania = znalezione;
        }
        else
        {
            var (rok, miesiac) = KsiegaKpirSupport.ParsujOkres(request.Okres).Value;
            doZaksiegowania = await wpisy.RoboczeAsync(rok, miesiac, cancellationToken).ConfigureAwait(false);
        }

        var teraz = time.GetUtcNow();
        var wynik = new List<ZaksiegowanyWpisKpirDto>(doZaksiegowania.Count);

        // Kolejność Lp = chronologia zdarzeń w obrębie partii (księga prowadzona w porządku chronologicznym).
        foreach (var wpis in doZaksiegowania.OrderBy(w => w.DataZdarzenia).ThenBy(w => w.UtworzonoO).ThenBy(w => w.Id.Value))
        {
            if (wpis.Status != StatusWpisuKpir.Roboczy)
            {
                return Error.BusinessRule("kpir.wpis_zaksiegowany", "Zapis jest zaksięgowany — nie można go zmienić ani usunąć (użyj korekty treści albo storna).");
            }

            var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, wpis.DataZdarzenia, cancellationToken).ConfigureAwait(false);
            if (otwarty.IsFailure)
            {
                return otwarty.Error;
            }

            var (lp, lpMiesiac) = await liczniki.NastepnyAsync(wpis.Rok, wpis.Miesiac, cancellationToken).ConfigureAwait(false);
            var zaksieguj = wpis.Zaksieguj(lp, lpMiesiac, teraz);
            if (zaksieguj.IsFailure)
            {
                return zaksieguj.Error;
            }

            wynik.Add(new ZaksiegowanyWpisKpirDto(wpis.Id.Value, lp, lpMiesiac));
        }

        return wynik;
    }
}

/// <summary>Korekta treści zaksięgowanego zapisu (§ 6 ust. 2 pkt 1): nowa wersja treści, poprzednia zachowana w historii; kwot i daty nie zmienia.</summary>
[RequiresPermission("kpir.korekty")]
public sealed record KorygujTrescWpisuKpir(Guid Id, TrescWpisuKpirDto Tresc, string? Uzasadnienie) : ICommand<WpisKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class KorygujTrescWpisuKpirValidator : AbstractValidator<KorygujTrescWpisuKpir>
{
    public KorygujTrescWpisuKpirValidator()
    {
        RuleFor(x => x.Tresc).NotNull();
        RuleFor(x => x.Uzasadnienie).NotEmpty().MaximumLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
    }
}

internal sealed class KorygujTrescWpisuKpirHandler(
    IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, IIdGenerator ids, TimeProvider time, ICurrentUser user)
    : IRequestHandler<KorygujTrescWpisuKpir, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(KorygujTrescWpisuKpir request, CancellationToken cancellationToken)
    {
        if (await wpisy.GetAsync(new WpisKpirId(request.Id), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return KsiegaKpirSupport.NieIstnieje;
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, wpis.DataZdarzenia, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, wpis.DataZdarzenia, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var podstawa = await KsiegaKpirSupport.PodstawaAsync(reguly, wpis.DataZdarzenia, request.Tresc.PodstawaDowoduWewnetrznego, cancellationToken).ConfigureAwait(false);
        if (podstawa.IsFailure)
        {
            return podstawa.Error;
        }

        var migawka = wpis.KorygujTresc(wzor.Value, request.Tresc.DoDomeny(), podstawa.Value, request.Uzasadnienie);
        if (migawka.IsFailure)
        {
            return migawka.Error;
        }

        wpisy.AddWersja(WersjaTresciWpisuKpir.Z(
            new WersjaTresciWpisuKpirId(ids.NewId()), wpis, migawka.Value, request.Uzasadnienie!, time.GetUtcNow(), user.UserId?.Value));
        return WpisKpirDto.Z(wpis);
    }
}

[RequiresPermission("kpir.korekty")]
public sealed record StornujWpisKpir(Guid Id, DateOnly Data, string? Uzasadnienie) : ICommand<WpisKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class StornujWpisKpirValidator : AbstractValidator<StornujWpisKpir>
{
    public StornujWpisKpirValidator()
    {
        RuleFor(x => x.Data).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data storna: rok 2000–2200.");
        RuleFor(x => x.Uzasadnienie).NotEmpty().MaximumLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
    }
}

internal sealed class StornujWpisKpirHandler(
    IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, ILicznikLpKpir liczniki, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<StornujWpisKpir, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(StornujWpisKpir request, CancellationToken cancellationToken)
    {
        if (await wpisy.GetAsync(new WpisKpirId(request.Id), cancellationToken).ConfigureAwait(false) is not { } oryginal)
        {
            return KsiegaKpirSupport.NieIstnieje;
        }

        if (await wpisy.StornoDlaAsync(request.Id, cancellationToken).ConfigureAwait(false) is { } istniejace)
        {
            return Error.Conflict("kpir.juz_stornowany", $"Zapis został już wystornowany (storno Lp {istniejace.Lp}/{istniejace.Rok}).")
                .WithArgs(("lp", istniejace.Lp), ("rok", istniejace.Rok));
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, request.Data, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, request.Data, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        // Kontrola domeny przed pobraniem Lp, żeby odrzucone storno nie zużywało numeru (licznik i tak wycofuje rollback).
        var id = new WpisKpirId(ids.NewId());
        var proba = WpisKpir.Storno(id, oryginal, wzor.Value, request.Data, request.Uzasadnienie, int.MaxValue, 1, time.GetUtcNow());
        if (proba.IsFailure)
        {
            return proba.Error;
        }

        var (lp, lpMiesiac) = await liczniki.NastepnyAsync(request.Data.Year, request.Data.Month, cancellationToken).ConfigureAwait(false);
        var storno = WpisKpir.Storno(id, oryginal, wzor.Value, request.Data, request.Uzasadnienie, lp, lpMiesiac, time.GetUtcNow());
        if (storno.IsFailure)
        {
            return storno.Error;
        }

        wpisy.Add(storno.Value);
        return WpisKpirDto.Z(storno.Value);
    }
}

// ---------- Komendy: okresy ----------

[RequiresPermission("kpir.okresy")]
public sealed record ZamknijOkresKpir(int Rok, int Miesiac) : ICommand<OkresKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobuOkresu;

    string IAuditSubject.ResourceId => $"{Rok:D4}-{Miesiac:D2}";
}

[RequiresPermission("kpir.okresy")]
public sealed record ZablokujOkresKpir(int Rok, int Miesiac) : ICommand<OkresKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobuOkresu;

    string IAuditSubject.ResourceId => $"{Rok:D4}-{Miesiac:D2}";
}

/// <summary>Odblokowanie zamkniętego lub zablokowanego okresu — tylko właściciel, z ponownym potwierdzeniem tożsamości i uzasadnieniem (audyt).</summary>
[RequiresPermission("kpir.odblokuj")]
[RequiresStepUp]
public sealed record OdblokujOkresKpir(int Rok, int Miesiac, string? Uzasadnienie) : ICommand<OkresKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsiegaKpirSupport.TypZasobuOkresu;

    string IAuditSubject.ResourceId => $"{Rok:D4}-{Miesiac:D2}";
}

public sealed class ZamknijOkresKpirValidator : AbstractValidator<ZamknijOkresKpir>
{
    public ZamknijOkresKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres");
    }
}

public sealed class ZablokujOkresKpirValidator : AbstractValidator<ZablokujOkresKpir>
{
    public ZablokujOkresKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres");
    }
}

public sealed class OdblokujOkresKpirValidator : AbstractValidator<OdblokujOkresKpir>
{
    public OdblokujOkresKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres");
        RuleFor(x => x.Uzasadnienie).NotEmpty().MaximumLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
    }
}

internal sealed class ZamknijOkresKpirHandler(IOkresKpirRepository okresy, IWpisKpirRepository wpisy, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZamknijOkresKpir, Result<OkresKpirDto>>
{
    public async Task<Result<OkresKpirDto>> Handle(ZamknijOkresKpir request, CancellationToken cancellationToken)
    {
        if ((await wpisy.LiczbyAsync(request.Rok, cancellationToken).ConfigureAwait(false)).GetValueOrDefault((request.Miesiac, StatusWpisuKpir.Roboczy)) is > 0 and var robocze)
        {
            return Error.BusinessRule("kpir.okres_bufor", $"W okresie są zapisy w buforze ({robocze}) — zaksięguj je albo usuń przed zamknięciem.")
                .WithArgs(("liczba", robocze));
        }

        return await OkresyKpirOperacje.ZmienAsync(okresy, wpisy, tenant, ids, time, request.Rok, request.Miesiac, o => o.Zamknij(time.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
    }
}

internal sealed class ZablokujOkresKpirHandler(IOkresKpirRepository okresy, IWpisKpirRepository wpisy, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZablokujOkresKpir, Result<OkresKpirDto>>
{
    public Task<Result<OkresKpirDto>> Handle(ZablokujOkresKpir request, CancellationToken cancellationToken) =>
        OkresyKpirOperacje.ZmienAsync(okresy, wpisy, tenant, ids, time, request.Rok, request.Miesiac, o => o.Zablokuj(time.GetUtcNow()), cancellationToken);
}

internal sealed class OdblokujOkresKpirHandler(IOkresKpirRepository okresy, IWpisKpirRepository wpisy, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<OdblokujOkresKpir, Result<OkresKpirDto>>
{
    public Task<Result<OkresKpirDto>> Handle(OdblokujOkresKpir request, CancellationToken cancellationToken) =>
        OkresyKpirOperacje.ZmienAsync(
            okresy, wpisy, tenant, ids, time, request.Rok, request.Miesiac, o => o.Odblokuj(request.Uzasadnienie, time.GetUtcNow()), cancellationToken);
}

internal static class OkresyKpirOperacje
{
    public static async Task<Result<OkresKpirDto>> ZmienAsync(
        IOkresKpirRepository okresy, IWpisKpirRepository wpisy, ITenantContext tenant, IIdGenerator ids, TimeProvider time,
        int rok, int miesiac, Func<OkresKpir, Result> zmiana, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var okres = await okresy.GetAsync(rok, miesiac, ct).ConfigureAwait(false);
        if (okres is null)
        {
            var nowy = OkresKpir.Utworz(new OkresKpirId(ids.NewId()), tenantId, rok, miesiac, time.GetUtcNow());
            if (nowy.IsFailure)
            {
                return nowy.Error;
            }

            okres = nowy.Value;
            okresy.Add(okres);
        }

        var wynik = zmiana(okres);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var liczby = await wpisy.LiczbyAsync(rok, ct).ConfigureAwait(false);
        return new OkresKpirDto(
            rok, miesiac, okres.Status.ToString(), liczby.GetValueOrDefault((miesiac, StatusWpisuKpir.Roboczy)), liczby.GetValueOrDefault((miesiac, StatusWpisuKpir.Zaksiegowany)),
            okres.ZmienionoO, okres.Uzasadnienie);
    }
}

/// <summary>Strażnik ustawień firmy (03b): zmiana ustawienia podatkowego obowiązująca od dnia w zamkniętym okresie księgi jest odrzucana.</summary>
internal sealed class KpirOkresZamknietyGuard(IOkresKpirRepository okresy) : IUstawienieFirmyGuard
{
    public async Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken)
    {
        var zamkniete = await okresy.NieotwarteOdAsync(obowiazujeOd, cancellationToken).ConfigureAwait(false);
        return zamkniete.Count == 0
            ? Result.Success()
            : Error.BusinessRule(
                "kpir.ustawienie_okres_zamkniety",
                $"Zmiana obowiązująca od {obowiazujeOd:yyyy-MM-dd} dotyczy zamkniętych okresów księgi ({Okresy(zamkniete)}) — najpierw je odblokuj.")
                .WithArgs(("od", obowiazujeOd.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)), ("okresy", Okresy(zamkniete)));
    }

    private static string Okresy(IReadOnlyList<OkresKpir> okresy) => string.Join(", ", okresy.Select(o => $"{o.Rok:D4}-{o.Miesiac:D2}"));
}

// ---------- Akcje i uprawnienia ----------

internal sealed class WpisKpirActionProvider : IActionProvider<WpisKpirDto>
{
    public IEnumerable<ActionDefinition> GetActions(WpisKpirDto w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var baza = $"/api/v1/kpir/wpisy/{w.Id}";
        if (w.Status == nameof(StatusWpisuKpir.Roboczy))
        {
            yield return new ActionDefinition(new ResourceAction("edytuj", "kpir.akcja.edytuj", "PUT", baza), "kpir.edycja");
            yield return new ActionDefinition(new ResourceAction("usun", "kpir.akcja.usun", "DELETE", baza), "kpir.edycja");
            yield return new ActionDefinition(new ResourceAction("zaksieguj", "kpir.akcja.zaksieguj", "POST", "/api/v1/kpir/wpisy/zaksieguj"), "kpir.ksieguj");
            yield break;
        }

        var storno = w.Rodzaj == nameof(RodzajWpisuKpir.Storno) ? "kpir.akcja.storna_nie_koryguje" : null;
        yield return new ActionDefinition(new ResourceAction("koryguj-tresc", "kpir.akcja.koryguj_tresc", "POST", $"{baza}/korekta-tresci"), "kpir.korekty", storno);
        yield return new ActionDefinition(new ResourceAction("storno", "kpir.akcja.storno", "POST", $"{baza}/storno"), "kpir.korekty", storno);
    }
}

internal sealed class WpisKpirActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        KsiegaKpirSupport.TypZasobu, "Zapis KPiR", typeof(WpisKpirDto), r => ((WpisKpirDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "kpir.edycja"),
            new ActionDescriptor("usun", "Usuń z bufora", "kpir.edycja"),
            new ActionDescriptor("zaksieguj", "Zaksięguj", "kpir.ksieguj"),
            new ActionDescriptor("koryguj-tresc", "Koryguj treść", "kpir.korekty"),
            new ActionDescriptor("storno", "Storno", "kpir.korekty"),
        ]);
}

internal sealed class KsiegaKpirPermissionProvider : IPermissionProvider
{
    public string Modul => "Kpir";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kpir", "edycja", "Tworzenie, zmiana i usuwanie zapisów w buforze księgi"),
        new("kpir", "ksieguj", "Księgowanie zapisów z bufora (nadanie liczby porządkowej)"),
        new("kpir", "korekty", "Storno i korekta treści zaksięgowanych zapisów"),
        new("kpir", "okresy", "Zamykanie i blokowanie miesięcy księgi"),
        new("kpir", "odblokuj", "Odblokowanie zamkniętego lub zablokowanego miesiąca księgi", PermissionTags.TylkoWlasciciel),
    ];
}
