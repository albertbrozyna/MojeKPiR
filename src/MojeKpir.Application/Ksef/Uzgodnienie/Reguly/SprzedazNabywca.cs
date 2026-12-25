using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Inny identyfikator nabywcy. Nazwy nie porównujemy, bo jej pisownia bywa różna.</summary>
internal sealed class SprzedazNabywca : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_nabywca";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p is { Faktura: { } f, Ksef: { } k } && !TenSam(f.Nabywca?.Nip, k.NabywcaId))
            .Select(p => RoznicaKsef.Z(
                p, WagaRoznicy.Blad, WartoscRoznicy.Tekst("nabywca_nip", p.Faktura!.Nabywca?.Nip, p.Ksef!.NabywcaId), WartoscRoznicy.Tekst("nabywca", p.Faktura.Nabywca?.Nazwa, p.Ksef.NabywcaNazwa)));
    }

    /// <summary>Numer VAT UE bywa podany z kodem kraju albo bez niego.</summary>
    private static bool TenSam(string? program, string? ksef)
    {
        var (a, b) = (DokumentZakupu.NormalizujNip(program), DokumentZakupu.NormalizujNip(ksef));
        return a == b || (a is not null && b is not null && Math.Abs(a.Length - b.Length) == 2 && (a.EndsWith(b, StringComparison.Ordinal) || b.EndsWith(a, StringComparison.Ordinal)));
    }
}
