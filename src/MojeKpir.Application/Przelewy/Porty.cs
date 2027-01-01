using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

public sealed record KryteriaPaczek(string? Stan, DateOnly? Od, DateOnly? Do, string? Fraza, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

/// <summary>Przelew z innej niezakończonej paczki tej firmy.</summary>
public sealed record PrzelewInnejPaczki(Guid PaczkaId, string? Nazwa, DateOnly DataRealizacji, StanPaczki Stan, string Rodzaj, Guid? RozrachunekId, string? Symbol, string? Okres, decimal Kwota);

public interface IPaczkiPrzelewowRepository
{
    void Add(PaczkaPrzelewow paczka);

    void Add(PlikPaczki plik);

    void Add(UstawieniaPrzelewow ustawienia);

    Task<PaczkaPrzelewow?> GetAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken);

    /// <summary>Paczka z blokadą wiersza do końca transakcji — równoległe zmiany czekają.</summary>
    Task<PaczkaPrzelewow?> DoZmianyAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy).</summary>
    Task<IReadOnlyList<PaczkaPrzelewow>> SzukajAsync(KryteriaPaczek kryteria, CancellationToken cancellationToken);

    Task<PlikPaczki?> PlikAsync(PaczkaPrzelewowId id, CancellationToken cancellationToken);

    /// <summary>Przelewy z innych paczek, które nie są zrealizowane ani anulowane.</summary>
    Task<IReadOnlyList<PrzelewInnejPaczki>> InneOtwarteAsync(PaczkaPrzelewowId pomin, CancellationToken cancellationToken);

    /// <summary>Blokuje rozrachunki do końca transakcji (w stałej kolejności), żeby dwie paczki nie zapłaciły tego samego jednocześnie.</summary>
    Task ZablokujRozrachunkiAsync(IReadOnlyCollection<Guid> rozrachunki, CancellationToken cancellationToken);

    /// <summary>Które z zapisów zapłat są już powiązane z pozycjami paczek.</summary>
    Task<IReadOnlySet<Guid>> ZajeteZapisyAsync(IReadOnlyCollection<Guid> zapisy, CancellationToken cancellationToken);

    Task<UstawieniaPrzelewow?> UstawieniaAsync(CancellationToken cancellationToken);
}

/// <summary>Zobowiązanie podatkowe płacone na mikrorachunek: symbol do przelewu, dozwolone okresy (M — miesiąc, K — kwartał) i ewidencja wpłat, która je przyjmuje.</summary>
public sealed record ZobowiazaniePodatkowe(string Kod, string Symbol, IReadOnlyList<string> Okresy, string Ewidencja);

/// <summary>Rachunki publiczne i symbole przelewów podatkowych.</summary>
public sealed record ZasadyPrzelewowPublicznych(
    string PoczatekMikrorachunku, string OdbiorcaPodatkow, string PoczatekRachunkuZus, string OdbiorcaZus, IReadOnlyList<ZobowiazaniePodatkowe> Zobowiazania);

public static class PrzelewyRuleKeys
{
    public static readonly RuleKey<ZasadyPrzelewowPublicznych> Publiczne = new("przelewy.publiczne");

    /// <summary>Ewidencje wpłat dodane po zweryfikowaniu <see cref="Publiczne"/>: kod zobowiązania → kod ewidencji; ma pierwszeństwo przed <see cref="ZobowiazaniePodatkowe.Ewidencja"/>.</summary>
    public static readonly RuleKey<IReadOnlyDictionary<string, string>> EwidencjeWplat = new("przelewy.ewidencje_wplat");

    public static readonly RuleKey<bool> NumerKsefWymagany = new("przelewy.numer_ksef_wymagany");
}

internal sealed class PrzelewyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(PrzelewyRuleKeys.Publiczne.Name, typeof(ZasadyPrzelewowPublicznych), "Przelewy podatkowe i do ZUS: początki numerów rachunków, symbole zobowiązań i okresy", "zasady"),
        new(PrzelewyRuleKeys.EwidencjeWplat.Name, typeof(IReadOnlyDictionary<string, string>), "Ewidencja, do której trafia wpłata podatku z paczki przelewów", "kod"),
        new(PrzelewyRuleKeys.NumerKsefWymagany.Name, typeof(bool), "Czy przelew za fakturę ustrukturyzowaną między podatnikami VAT czynnymi musi mieć numer KSeF", "tak/nie"),
    ];
}

public static class PrzelewySupport
{
    public const string TypZasobu = "paczka-przelewow";
    public const string PurposeRachunek = "przelew-rachunek";
    public const string PurposePlik = "przelew-plik";
    public const string PurposeZus = "przelew-rachunek-zus";

    public static readonly Error NieIstnieje = Error.NotFound("przelewy.nie_istnieje", "Paczka przelewów nie istnieje.");

    public static EncryptionContext Rachunek(TenantId tenant, Guid pozycja) => new(tenant, PurposeRachunek, pozycja.ToString());

    public static EncryptionContext Plik(TenantId tenant, Guid plik) => new(tenant, PurposePlik, plik.ToString());

    public static EncryptionContext Zus(TenantId tenant, Guid ustawienia) => new(tenant, PurposeZus, ustawienia.ToString());

    internal static Error Pole(string pole, string opis) =>
        Error.Validation("przelewy.pozycja_nieprawidlowa", "Dane przelewu są nieprawidłowe.", new Dictionary<string, string[]> { [pole] = [opis] });
}
