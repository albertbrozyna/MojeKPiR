using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct UstawieniaWydrukowId(Guid Value) : IStronglyTypedId;

[EventContract("faktura.print_settings_changed", 1)]
public sealed record UstawieniaWydrukowZmienione(Guid TenantId, Guid UstawieniaId, int Wersja) : IDomainEvent;

/// <summary>
/// Wygląd wydruku faktury i treść wiadomości z fakturą. Teksty mogą być wielojęzyczne (zapis <c>LocalizedText</c>), a <c>null</c> oznacza wartość domyślną programu.
/// Sekcje i kolumny to kody w kolejności na wydruku — pominięte się nie drukują, chyba że wymagają ich przepisy; pola własne to klucze pól faktury.
/// </summary>
public sealed record WygladWydruku(
    string? Jezyk, string? Kolor, Guid? LogoZalacznikId, string? Stopka, IReadOnlyList<string>? Sekcje, IReadOnlyList<string>? Kolumny, IReadOnlyList<string>? PolaWlasne,
    string? EmailTemat, string? EmailTresc)
{
    public static readonly WygladWydruku Domyslny = new(null, null, null, null, null, null, null, null, null);
}

/// <summary>Ustawienia wydruków firmy: każda zmiana to nowa, niezmienna wersja (obowiązuje ostatnia), więc poprzednie można przywrócić.</summary>
public sealed partial class UstawieniaWydrukow : AggregateRoot<UstawieniaWydrukowId>, ITenantOwned
{
    public const int MaksymalnaDlugoscStopki = 1000;
    public const int MaksymalnaDlugoscTematu = 500;
    public const int MaksymalnaDlugoscTresci = 8000;

    private WygladWydruku _wyglad = WygladWydruku.Domyslny;

    private UstawieniaWydrukow()
        : base(new UstawieniaWydrukowId(Guid.AllBitsSet))
    {
    }

    private UstawieniaWydrukow(UstawieniaWydrukowId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public int Wersja { get; private set; }

    /// <summary>Logo osobno od reszty wyglądu — jako odwołanie jest przemapowywane przy odtwarzaniu kopii zapasowej.</summary>
    public Guid? LogoZalacznikId { get; private set; }

    public WygladWydruku Wyglad => _wyglad with { LogoZalacznikId = LogoZalacznikId };

    public DateTimeOffset UtworzonoO { get; private set; }

    public static Result<UstawieniaWydrukow> Utworz(UstawieniaWydrukowId id, TenantId tenantId, int poprzedniaWersja, WygladWydruku wyglad, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(wyglad);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (wyglad.Kolor is { } kolor && !Kolor().IsMatch(kolor))
        {
            bledy["kolor"] = ["Kolor w postaci #RRGGBB."];
        }

        ZaDlugi("stopka", wyglad.Stopka, MaksymalnaDlugoscStopki);
        ZaDlugi("emailTemat", wyglad.EmailTemat, MaksymalnaDlugoscTematu);
        ZaDlugi("emailTresc", wyglad.EmailTresc, MaksymalnaDlugoscTresci);
        if (bledy.Count > 0)
        {
            return Error.Validation("wydruki.nieprawidlowe", "Ustawienia wydruku są nieprawidłowe.", bledy);
        }

        var u = new UstawieniaWydrukow(id)
        {
            TenantId = tenantId, Wersja = poprzedniaWersja + 1, _wyglad = wyglad with { LogoZalacznikId = null }, LogoZalacznikId = wyglad.LogoZalacznikId, UtworzonoO = teraz,
        };
        u.Raise(new UstawieniaWydrukowZmienione(tenantId.Value, id.Value, u.Wersja));
        return u;

        void ZaDlugi(string pole, string? wartosc, int maks)
        {
            if (wartosc?.Length > maks)
            {
                bledy[pole] = [$"Najwyżej {maks} znaków."];
            }
        }
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex Kolor();
}
