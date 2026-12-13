using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.PolaWlasne;

public readonly record struct DefinicjaPolaId(Guid Value) : IStronglyTypedId;

[EventContract("pola-wlasne.definition-created", 1)]
public sealed record DefinicjaPolaUtworzona(Guid TenantId, Guid DefinicjaId, string TypEncji, string Klucz) : IDomainEvent;

[EventContract("pola-wlasne.definition-changed", 1)]
public sealed record DefinicjaPolaZmieniona(Guid TenantId, Guid DefinicjaId, string TypEncji, string Klucz) : IDomainEvent;

[EventContract("pola-wlasne.definition-archived", 1)]
public sealed record DefinicjaPolaZarchiwizowana(Guid TenantId, Guid DefinicjaId, string TypEncji, string Klucz) : IDomainEvent;

/// <summary>
/// Dane definicji pola własnego (cechy). <see cref="Typ"/> to klucz typu z rejestru typów (Application); opcje i wartość domyślna
/// to JSON, którego poprawność względem typu sprawdza warstwa aplikacji.
/// </summary>
public sealed record DaneDefinicjiPola(
    string TypEncji, string Klucz, string Etykieta, string Typ, bool Wymagane, string? DomyslnaJson, int Kolejnosc, string? Grupa,
    string? OpcjeJson, bool Wrazliwe, bool Przeszukiwalne);

/// <summary>
/// Definicja pola własnego tenanta dla rozszerzalnej encji (<see cref="TypEncji"/>). Klucz, typ, typ encji i flaga wrażliwości są
/// niezmienne po utworzeniu (wartości już zapisane wiązałyby się z nimi). Definicji nigdy się nie usuwa — tylko archiwizuje:
/// wartości zostają w danych, a pole znika z formularzy i API. Historia zmian = dziennik audytu.
/// </summary>
public sealed partial class DefinicjaPola : AggregateRoot<DefinicjaPolaId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKlucza = 40;
    public const int MaksymalnaDlugoscEtykiety = 100;

    /// <summary>Etykieta może być słownikiem języków (JSON <c>{"pl":"…","en":"…"}</c>, ADR-064) — limit dotyczy zapisu, a każdy tekst języka mieści się w <see cref="MaksymalnaDlugoscEtykiety"/>.</summary>
    public const int MaksymalnaDlugoscEtykietyZapisu = 1000;
    public const int MaksymalnaDlugoscGrupy = 60;
    public const int MaksymalnaDlugoscJson = 4000;

    private DefinicjaPola()
        : base(new DefinicjaPolaId(Guid.AllBitsSet))
    {
    }

    private DefinicjaPola(DefinicjaPolaId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string TypEncji { get; private set; } = string.Empty;

    public string Klucz { get; private set; } = string.Empty;

    public string Etykieta { get; private set; } = string.Empty;

    public string Typ { get; private set; } = string.Empty;

    public bool Wymagane { get; private set; }

    public string? DomyslnaJson { get; private set; }

    public int Kolejnosc { get; private set; }

    public string? Grupa { get; private set; }

    public string? OpcjeJson { get; private set; }

    public bool Wrazliwe { get; private set; }

    public bool Przeszukiwalne { get; private set; }

    public bool Zarchiwizowana { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<DefinicjaPola> Utworz(DefinicjaPolaId id, TenantId tenantId, DaneDefinicjiPola dane, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        var typEncji = dane.TypEncji?.Trim() ?? string.Empty;
        if (!SlugEncji().IsMatch(typEncji))
        {
            bledy["typEncji"] = ["Typ encji: małe litery, cyfry i myślnik (do 40 znaków)."];
        }

        var klucz = dane.Klucz?.Trim() ?? string.Empty;
        if (!KluczPola().IsMatch(klucz))
        {
            bledy["klucz"] = [$"Klucz: mała litera, potem małe litery, cyfry lub podkreślenie (do {MaksymalnaDlugoscKlucza} znaków)."];
        }

        var typ = dane.Typ?.Trim() ?? string.Empty;
        if (typ.Length is 0 or > 32)
        {
            bledy["typ"] = ["Typ pola jest wymagany."];
        }

        var pola = new DefinicjaPola(id)
        {
            TenantId = tenantId,
            TypEncji = typEncji,
            Klucz = klucz,
            Typ = typ,
            Wrazliwe = dane.Wrazliwe,
            UtworzonoO = teraz,
        };
        var ustawienie = pola.UstawZmienne(dane, bledy);
        if (ustawienie.IsFailure)
        {
            return ustawienie.Error;
        }

        pola.Raise(new DefinicjaPolaUtworzona(tenantId.Value, id.Value, typEncji, klucz));
        return pola;
    }

    /// <summary>Zmienia etykietę, wymagalność, domyślną, grupę, kolejność, opcje i przeszukiwalność. Klucz, typ i wrażliwość są niezmienne.</summary>
    public Result Zmien(DaneDefinicjiPola dane)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (Zarchiwizowana)
        {
            return Error.BusinessRule("pole_wlasne.zarchiwizowane", "Pole jest zarchiwizowane — najpierw je przywróć.").WithKey("pole_wlasne.zarchiwizowane.edycja");
        }

        var bledy = new Dictionary<string, string[]>();
        if (!string.Equals(dane.Typ, Typ, StringComparison.Ordinal))
        {
            bledy["typ"] = ["Typu pola nie można zmienić — zarchiwizuj pole i utwórz nowe pod innym kluczem."];
        }

        if (!string.Equals(dane.Klucz, Klucz, StringComparison.Ordinal))
        {
            bledy["klucz"] = ["Klucza pola nie można zmienić."];
        }

        if (dane.Wrazliwe != Wrazliwe)
        {
            bledy["wrazliwe"] = ["Flagi wrażliwości nie można zmienić (wartości są zaszyfrowane lub jawne)."];
        }

        var wynik = UstawZmienne(dane, bledy);
        if (wynik.IsSuccess)
        {
            Raise(new DefinicjaPolaZmieniona(TenantId.Value, Id.Value, TypEncji, Klucz));
        }

        return wynik;
    }

    public Result UstawKolejnosc(int kolejnosc)
    {
        if (kolejnosc is < 0 or > 100_000)
        {
            return Error.Validation("pole_wlasne.kolejnosc", "Kolejność: 0–100000.");
        }

        if (Kolejnosc != kolejnosc)
        {
            Kolejnosc = kolejnosc;
            Raise(new DefinicjaPolaZmieniona(TenantId.Value, Id.Value, TypEncji, Klucz));
        }

        return Result.Success();
    }

    public Result Archiwizuj()
    {
        if (Zarchiwizowana)
        {
            return Error.BusinessRule("pole_wlasne.zarchiwizowane", "Pole jest już zarchiwizowane.");
        }

        Zarchiwizowana = true;
        Raise(new DefinicjaPolaZarchiwizowana(TenantId.Value, Id.Value, TypEncji, Klucz));
        return Result.Success();
    }

    public Result Przywroc()
    {
        if (!Zarchiwizowana)
        {
            return Error.BusinessRule("pole_wlasne.aktywne", "Pole nie jest zarchiwizowane.");
        }

        Zarchiwizowana = false;
        Raise(new DefinicjaPolaZmieniona(TenantId.Value, Id.Value, TypEncji, Klucz));
        return Result.Success();
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}$")]
    private static partial Regex SlugEncji();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$")]
    private static partial Regex KluczPola();

    private static bool PoprawnaEtykieta(string etykieta)
    {
        if (etykieta.Length is 0 or > MaksymalnaDlugoscEtykietyZapisu)
        {
            return false;
        }

        var tekst = MojeKpir.Domain.SharedKernel.Tlumaczenia.LocalizedText.Parse(etykieta);
        return !tekst.IsEmpty && tekst.Values.Values.All(v => v.Length <= MaksymalnaDlugoscEtykiety);
    }

    private Result UstawZmienne(DaneDefinicjiPola dane, Dictionary<string, string[]> bledy)
    {
        var etykieta = dane.Etykieta?.Trim() ?? string.Empty;
        if (!PoprawnaEtykieta(etykieta))
        {
            bledy["etykieta"] = [$"Etykieta jest wymagana (do {MaksymalnaDlugoscEtykiety} znaków)."];
        }

        var grupa = string.IsNullOrWhiteSpace(dane.Grupa) ? null : dane.Grupa.Trim();
        if (grupa is { Length: > MaksymalnaDlugoscGrupy })
        {
            bledy["grupa"] = [$"Grupa: do {MaksymalnaDlugoscGrupy} znaków."];
        }

        if (dane.Kolejnosc is < 0 or > 100_000)
        {
            bledy["kolejnosc"] = ["Kolejność: 0–100000."];
        }

        if (dane.OpcjeJson is { Length: > MaksymalnaDlugoscJson } || dane.DomyslnaJson is { Length: > MaksymalnaDlugoscJson })
        {
            bledy["opcje"] = [$"Opcje i wartość domyślna: do {MaksymalnaDlugoscJson} znaków JSON."];
        }

        if (dane.Wrazliwe && dane.Przeszukiwalne)
        {
            bledy["przeszukiwalne"] = ["Pole wrażliwe (szyfrowane) nie może być przeszukiwalne."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", bledy);
        }

        Etykieta = etykieta;
        Wymagane = dane.Wymagane;
        DomyslnaJson = string.IsNullOrWhiteSpace(dane.DomyslnaJson) ? null : dane.DomyslnaJson;
        Kolejnosc = dane.Kolejnosc;
        Grupa = grupa;
        OpcjeJson = string.IsNullOrWhiteSpace(dane.OpcjeJson) ? null : dane.OpcjeJson;
        Przeszukiwalne = dane.Przeszukiwalne;
        return Result.Success();
    }
}
