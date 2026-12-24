using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Przelewy;

public readonly record struct PlikPaczkiId(Guid Value) : IStronglyTypedId;

public readonly record struct UstawieniaPrzelewowId(Guid Value) : IStronglyTypedId;

/// <summary>Plik paczki: dokładnie te bajty, które trafiają do banku. Zaszyfrowany, bo zawiera numery rachunków; niezmienny (także w bazie, poza zmianą klucza).</summary>
public sealed class PlikPaczki : Entity<PlikPaczkiId>, ITenantOwned
{
    private PlikPaczki()
        : base(new PlikPaczkiId(Guid.AllBitsSet))
    {
    }

    public PlikPaczki(PlikPaczkiId id, TenantId tenantId, PaczkaPrzelewowId paczkaId, string trescZaszyfrowana)
        : base(id)
    {
        (TenantId, PaczkaId, TrescZaszyfrowana) = (tenantId, paczkaId, trescZaszyfrowana);
    }

    public TenantId TenantId { get; private set; }

    public PaczkaPrzelewowId PaczkaId { get; private set; }

    /// <summary>Base64 treści, zaszyfrowany kluczem firmy.</summary>
    [Wrazliwe]
    public string TrescZaszyfrowana { get; private set; } = string.Empty;

    public void PodmienSzyfrogram(string tresc) => TrescZaszyfrowana = tresc;
}

/// <summary>Ustawienia przelewów firmy. <see cref="Poziomy"/> — zmieniona waga wyników, które na to pozwalają (<c>Ostrzezenie</c> albo <c>Blad</c>).</summary>
public sealed record DaneUstawienPrzelewow
{
    /// <summary>Błąd sprawdzenia blokuje utworzenie pliku, chyba że osoba uprawniona zaakceptuje ryzyko.</summary>
    public bool WeryfikacjaObowiazkowa { get; init; } = true;

    /// <summary>Przez tyle dni od dodania rachunek kontrahenta uchodzi za niedawno zmieniony.</summary>
    public int DniNowegoRachunku { get; init; } = 30;

    /// <summary>Oznaczenie paczki jako zrealizowanej zapisuje płatności; bez tego płatności powstaną dopiero z wyciągu.</summary>
    public bool RejestrujPlatnosci { get; init; } = true;

    public string DomyslnyFormat { get; init; } = "elixir-o";

    public IReadOnlyDictionary<string, string> Poziomy { get; init; } = new Dictionary<string, string>();
}

public sealed class UstawieniaPrzelewow : AggregateRoot<UstawieniaPrzelewowId>, ITenantOwned
{
    public const int MaksymalnieDniNowegoRachunku = 365;

    private UstawieniaPrzelewow()
        : base(new UstawieniaPrzelewowId(Guid.AllBitsSet))
    {
    }

    private UstawieniaPrzelewow(UstawieniaPrzelewowId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DaneUstawienPrzelewow Dane { get; private set; } = new();

    /// <summary>Numer rachunku składkowego ZUS (NRS) firmy.</summary>
    [Wrazliwe]
    public string? RachunekZusZaszyfrowany { get; private set; }

    public string? RachunekZusMaskowany { get; private set; }

    public static UstawieniaPrzelewow Utworz(UstawieniaPrzelewowId id, TenantId tenantId) => new(id) { TenantId = tenantId };

    public Result Zmien(DaneUstawienPrzelewow dane, string? rachunekZusZaszyfrowany, string? rachunekZusMaskowany)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var bledy = new Dictionary<string, string[]>();
        if (dane.DniNowegoRachunku is < 1 or > MaksymalnieDniNowegoRachunku)
        {
            bledy["dniNowegoRachunku"] = [$"Podaj liczbę dni od 1 do {MaksymalnieDniNowegoRachunku}."];
        }

        foreach (var (kod, poziom) in dane.Poziomy)
        {
            if (poziom is not (nameof(PoziomSprawdzenia.Ostrzezenie) or nameof(PoziomSprawdzenia.Blad)))
            {
                bledy[$"poziomy.{kod}"] = ["Wybierz ostrzeżenie albo błąd."];
            }
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("przelewy.ustawienia_niepoprawne", "Ustawienia przelewów są nieprawidłowe.", bledy);
        }

        Dane = dane;
        RachunekZusZaszyfrowany = rachunekZusZaszyfrowany;
        RachunekZusMaskowany = rachunekZusMaskowany;
        return Result.Success();
    }

    public void PodmienSzyfrogram(string rachunekZus) => RachunekZusZaszyfrowany = rachunekZus;
}
