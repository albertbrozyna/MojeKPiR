using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Raporty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Raporty;

public interface IRaportWlasnyRepository
{
    void Add(RaportWlasny raport, RaportWlasnyWersja wersja);

    /// <summary>Dopisuje migawkę i usuwa z historii wersje ponad <see cref="RaportWlasny.MaksWersjiHistorii"/>.</summary>
    Task AddWersjaAsync(RaportWlasnyWersja wersja, CancellationToken cancellationToken);

    Task RemoveAsync(RaportWlasny raport, CancellationToken cancellationToken);

    Task<RaportWlasny?> GetAsync(RaportWlasnyId id, CancellationToken cancellationToken);

    /// <summary>Raporty firmy i podanego użytkownika.</summary>
    Task<IReadOnlyList<RaportWlasny>> ListAsync(Guid? uzytkownikId, CancellationToken cancellationToken);

    /// <summary>Liczba raportów dokładnie jednego zakresu (<c>null</c> = firma).</summary>
    Task<int> CountAsync(Guid? uzytkownikId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RaportWlasnyWersja>> WersjeAsync(RaportWlasnyId id, CancellationToken cancellationToken);
}

/// <summary>Port zapisu definicji jako JSON.</summary>
public interface IDefinicjaRaportuSerializer
{
    string Serialize(DefinicjaRaportu definicja);

    /// <summary><c>null</c> dla uszkodzonego zapisu; nie rzuca.</summary>
    DefinicjaRaportu? Deserialize(string json);
}

public static class ZakresyRaportow
{
    public const string Firma = "firma";
    public const string Osobisty = "ja";
}

/// <summary>Dane raportu do zapisu; nazwa i opis: język → tekst.</summary>
public sealed record RaportWlasnyDane(IReadOnlyDictionary<string, string> Nazwa, IReadOnlyDictionary<string, string>? Opis, DefinicjaRaportu Definicja);

public sealed record RaportWlasnyDto(
    Guid Id, string Kod, string Zakres, IReadOnlyDictionary<string, string> Nazwa, IReadOnlyDictionary<string, string> Opis, DefinicjaRaportu Definicja, int Wersja, bool MoznaZmieniac,
    DateTimeOffset UtworzonoO, DateTimeOffset ZmienionoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => RaportyWlasneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed record RaportWersjaDto(int Numer, IReadOnlyDictionary<string, string> Nazwa, DefinicjaRaportu Definicja, Guid? Autor, int? PrzywroconaWersja, DateTimeOffset UtworzonoO);

/// <summary>Dostęp do zapisanych raportów wspólny dla komend, zapytań i katalogu.</summary>
public sealed class RaportyWlasneSupport(
    IRaportWlasnyRepository repo, IDefinicjaRaportuSerializer serializer, WykonawcaRaportu wykonawca, ICurrentPermissions permissions, ITenantContext tenant)
{
    public const string TypZasobu = "raport-wlasny";
    public const string UprawnienieWlasne = "raporty.wlasne";
    public const string UprawnienieFirmowe = "raporty.firmowe";

    public static readonly Error BrakUprawnieniaFirmy = Error.Forbidden("raporty.brak_uprawnienia_firmy", "Raporty firmowe może zmieniać tylko osoba z uprawnieniem do raportów firmy.");

    public static readonly Error BrakUzytkownika = Error.Forbidden("raporty.brak_uzytkownika", "Raporty osobiste wymagają zalogowanego użytkownika.");

    public Guid? Uzytkownik => tenant.User?.Value;

    public async Task<Func<string, bool>> UprawnieniaAsync(CancellationToken ct) => await permissions.GetAsync(ct).ConfigureAwait(false) is { } p ? p.Has : _ => false;

    /// <summary>Uszkodzony zapis staje się pustą definicją, którą odrzuci walidacja.</summary>
    public DefinicjaRaportu Definicja(string json) => serializer.Deserialize(json) is { } d ? d with { Zrodlo = d.Zrodlo ?? string.Empty, Kolumny = d.Kolumny ?? [] } : new DefinicjaRaportu(string.Empty, []);

    /// <summary>
    /// Raport widać z uprawnieniami do jego źródła i wszystkich użytych pól — definicja może zawierać wartości filtrów. Raport ze źródła, którego już nie ma
    /// (np. usunięty dodatek), widzi tylko osoba, która może go poprawić lub usunąć.
    /// </summary>
    public async Task<bool> WidocznyAsync(RaportWlasny r, DefinicjaRaportu definicja, Func<string, bool> has, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(definicja);
        ArgumentNullException.ThrowIfNull(has);
        if (r.UzytkownikId is { } wlasciciel && wlasciciel != Uzytkownik)
        {
            return false;
        }

        return wykonawca.Zrodlo(definicja.Zrodlo) is not { } zrodlo
            ? r.UzytkownikId is not null || has(UprawnienieFirmowe)
            : has(zrodlo.RequiredPermission) && WykonawcaRaportu.WymaganePola(definicja, await wykonawca.PolaAsync(zrodlo, ct).ConfigureAwait(false)).All(has);
    }

    public async Task<Result<RaportWlasny>> ZaladujAsync(Guid id, bool doZmiany, CancellationToken ct)
    {
        var has = await UprawnieniaAsync(ct).ConfigureAwait(false);
        var r = await repo.GetAsync(new RaportWlasnyId(id), ct).ConfigureAwait(false);
        if (r is null || !await WidocznyAsync(r, Definicja(r.Definicja), has, ct).ConfigureAwait(false))
        {
            return RaportySupport.NieIstnieje;
        }

        return doZmiany && !MoznaZmieniac(r, has) ? BrakUprawnieniaFirmy : r;
    }

    public async Task<Result<TrescRaportu>> TrescAsync(IReadOnlyDictionary<string, string>? nazwa, IReadOnlyDictionary<string, string>? opis, DefinicjaRaportu definicja, CancellationToken ct)
    {
        var poprawna = await wykonawca.SprawdzAsync(definicja, await UprawnieniaAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return poprawna.IsFailure ? poprawna.Error : new TrescRaportu(LocalizedText.Of(nazwa ?? new Dictionary<string, string>()), LocalizedText.Of(opis ?? new Dictionary<string, string>()), serializer.Serialize(definicja));
    }

    /// <summary>Właściciel nowego raportu po sprawdzeniu uprawnień i limitu zakresu.</summary>
    public async Task<Result<Guid?>> WlascicielAsync(string zakres, CancellationToken ct)
    {
        if (zakres == ZakresyRaportow.Firma && !(await UprawnieniaAsync(ct).ConfigureAwait(false))(UprawnienieFirmowe))
        {
            return BrakUprawnieniaFirmy;
        }

        if (zakres != ZakresyRaportow.Firma && Uzytkownik is null)
        {
            return BrakUzytkownika;
        }

        var wlasciciel = zakres == ZakresyRaportow.Firma ? null : Uzytkownik;
        return await repo.CountAsync(wlasciciel, ct).ConfigureAwait(false) >= RaportWlasny.MaksRaportowWZakresie
            ? Error.BusinessRule("raporty.limit", $"Można zapisać najwyżej {RaportWlasny.MaksRaportowWZakresie} raportów.").WithArgs(("limit", RaportWlasny.MaksRaportowWZakresie))
            : Result<Guid?>.Success(wlasciciel);
    }

    public async Task<RaportWlasnyDto> DtoAsync(RaportWlasny r, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(
            r.Id.Value, RaportyWlasneProvider.Kod(r.Id.Value), r.UzytkownikId is null ? ZakresyRaportow.Firma : ZakresyRaportow.Osobisty, LocalizedText.Parse(r.Nazwa).Values, LocalizedText.Parse(r.Opis).Values,
            Definicja(r.Definicja), r.Wersja, MoznaZmieniac(r, await UprawnieniaAsync(ct).ConfigureAwait(false)), r.UtworzonoO, r.ZmienionoO);
    }

    private static bool MoznaZmieniac(RaportWlasny r, Func<string, bool> has) => has(r.UzytkownikId is null ? UprawnienieFirmowe : UprawnienieWlasne);
}

/// <summary>Raport z zapisanej definicji w katalogu raportów: wykonanie, eksport i audyt idą tą samą drogą co raporty wbudowane.</summary>
internal sealed class RaportZDefinicji(
    string kod, string nazwa, string opis, DefinicjaRaportu definicja, IReportSource zrodlo, IReadOnlyList<ReportSourceField> pola, WykonawcaRaportu wykonawca) : IDynamicReportDefinition
{
    public string Code => kod;

    public string Name => nazwa;

    public string Description => opis;

    public string? RequiredPermission => zrodlo.RequiredPermission;

    public IReadOnlyList<ReportParameterDefinition> Parameters => wykonawca.Parametry(definicja, zrodlo, pola);

    public Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken) =>
        wykonawca.WykonajAsync(definicja, parameters, context, cancellationToken);
}

/// <summary>Udostępnia raporty firmy i bieżącego użytkownika pod kodami <c>wlasny.{id}</c>.</summary>
internal sealed class RaportyWlasneProvider(IRaportWlasnyRepository repo, RaportyWlasneSupport support, WykonawcaRaportu wykonawca, ITranslator translator) : IReportProvider
{
    private const string Przedrostek = "wlasny.";

    public static string Kod(Guid id) => Przedrostek + id.ToString("N");

    public async Task<IReadOnlyList<IReportDefinition>> ListAsync(CancellationToken cancellationToken)
    {
        var wynik = new List<IReportDefinition>();
        foreach (var r in await repo.ListAsync(support.Uzytkownik, cancellationToken).ConfigureAwait(false))
        {
            if (await RaportAsync(r, cancellationToken).ConfigureAwait(false) is { } raport)
            {
                wynik.Add(raport);
            }
        }

        return wynik;
    }

    public async Task<IReportDefinition?> FindAsync(string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.StartsWith(Przedrostek, StringComparison.Ordinal) && Guid.TryParseExact(code[Przedrostek.Length..], "N", out var id)
            && await repo.GetAsync(new RaportWlasnyId(id), cancellationToken).ConfigureAwait(false) is { } r
            ? await RaportAsync(r, cancellationToken).ConfigureAwait(false)
            : null;
    }

    private async Task<RaportZDefinicji?> RaportAsync(RaportWlasny r, CancellationToken ct)
    {
        var definicja = support.Definicja(r.Definicja);
        return wykonawca.Zrodlo(definicja.Zrodlo) is { } zrodlo && await support.WidocznyAsync(r, definicja, await support.UprawnieniaAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            ? new RaportZDefinicji(
                Kod(r.Id.Value), Tekst(r.Nazwa), Tekst(r.Opis), definicja, zrodlo, await wykonawca.PolaAsync(zrodlo, ct).ConfigureAwait(false), wykonawca)
            : null;
    }

    private string Tekst(string zapis) => LocalizedText.Parse(zapis) is var t && translator.Label(t) is { Length: > 0 } tekst ? tekst : t.Values.Values.FirstOrDefault() ?? string.Empty;
}
