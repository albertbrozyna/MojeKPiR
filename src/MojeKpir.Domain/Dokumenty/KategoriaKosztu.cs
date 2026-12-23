using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct KategoriaKosztuId(Guid Value) : IStronglyTypedId;

[EventContract("kategoria_kosztu.changed", 1)]
public sealed record KategoriaKosztuZmieniona(Guid TenantId, Guid KategoriaId, string Kod) : IDomainEvent;

/// <summary>
/// Kategoria kosztu firmy (05c, ADR-078): pole kosztowe wzoru księgi i domyślne procenty (VAT do odliczenia, koszt podatkowy) podpowiadane na dokumencie zakupu.
/// Kategoria o kodzie kategorii wbudowanej (dane reguł) zastępuje ją w tej firmie. Kategorii się nie usuwa — dezaktywuje (kod jest zapisany na dokumentach).
/// </summary>
public sealed partial class KategoriaKosztu : AggregateRoot<KategoriaKosztuId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKodu = 40;
    public const int MaksymalnaDlugoscNazwy = 120;
    public const int MaksymalnaDlugoscPola = 40;

    private KategoriaKosztu()
        : base(new KategoriaKosztuId(Guid.AllBitsSet))
    {
    }

    private KategoriaKosztu(KategoriaKosztuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Kod { get; private set; } = string.Empty;

    public LocalizedText Nazwa { get; private set; } = LocalizedText.Empty;

    /// <summary>Kod pola kwotowego wzoru księgi; istnienie w obowiązującym wzorze sprawdza warstwa aplikacji.</summary>
    public string PoleKpir { get; private set; } = string.Empty;

    /// <summary>Domyślna część podatku naliczonego do odliczenia (0–100).</summary>
    public decimal ProcentVat { get; private set; }

    /// <summary>Domyślna część wydatku będąca kosztem uzyskania przychodów (0–100).</summary>
    public decimal ProcentKup { get; private set; }

    public bool Aktywna { get; private set; }

    public static Result<KategoriaKosztu> Utworz(
        KategoriaKosztuId id, TenantId tenantId, string? kod, LocalizedText nazwa, string? poleKpir, decimal procentVat, decimal procentKup, bool aktywna)
    {
        var k = kod?.Trim().ToLowerInvariant() ?? string.Empty;
        if (k.Length > MaksymalnaDlugoscKodu || !FormatKodu().IsMatch(k))
        {
            return Error.Validation(
                "kategoria_kosztu.niepoprawna", "Dane kategorii kosztu są niepoprawne.",
                new Dictionary<string, string[]> { ["kod"] = ["Kod: małe litery, cyfry i „_”, do 40 znaków."] });
        }

        var kategoria = new KategoriaKosztu(id) { TenantId = tenantId, Kod = k };
        var wynik = kategoria.Zmien(nazwa, poleKpir, procentVat, procentKup, aktywna);
        return wynik.IsFailure ? wynik.Error : kategoria;
    }

    public Result Zmien(LocalizedText nazwa, string? poleKpir, decimal procentVat, decimal procentKup, bool aktywna)
    {
        ArgumentNullException.ThrowIfNull(nazwa);
        var bledy = new Dictionary<string, string[]>();
        if (nazwa.IsEmpty || nazwa.Values.Values.Any(v => v.Length > MaksymalnaDlugoscNazwy))
        {
            bledy["nazwa"] = [$"Nazwa jest wymagana (do {MaksymalnaDlugoscNazwy} znaków)."];
        }

        if (string.IsNullOrWhiteSpace(poleKpir) || poleKpir.Trim().Length > MaksymalnaDlugoscPola)
        {
            bledy["poleKpir"] = ["Wskaż pole kosztowe księgi."];
        }

        if (!DokumentZakupu.PoprawnyProcent(procentVat))
        {
            bledy["procentVat"] = [DokumentZakupu.OpisProcentu];
        }

        if (!DokumentZakupu.PoprawnyProcent(procentKup))
        {
            bledy["procentKup"] = [DokumentZakupu.OpisProcentu];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kategoria_kosztu.niepoprawna", "Dane kategorii kosztu są niepoprawne.", bledy);
        }

        Nazwa = nazwa;
        PoleKpir = poleKpir!.Trim();
        ProcentVat = procentVat;
        ProcentKup = procentKup;
        Aktywna = aktywna;
        Raise(new KategoriaKosztuZmieniona(TenantId.Value, Id.Value, Kod));
        return Result.Success();
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex FormatKodu();
}
