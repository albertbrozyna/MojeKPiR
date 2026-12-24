using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Problem z danymi faktury przed wysłaniem do KSeF: <paramref name="Kod"/> to klucz tłumaczenia <c>ksef.problem.*</c>, <paramref name="Blokuje"/> — pliku nie da się
/// przygotować, w pozostałych przypadkach to informacja.
/// </summary>
public sealed record ProblemKsef(string Kod, bool Blokuje, IReadOnlyDictionary<string, object?>? Argumenty = null);

/// <summary>Sprawdzenie danych faktury pod kątem KSeF; nowa reguła = nowa klasa zarejestrowana w kontenerze.</summary>
public interface ISprawdzenieFa
{
    IEnumerable<ProblemKsef> Sprawdz(KontekstFa k);
}

internal sealed class SprawdzenieRodzajuFa : ISprawdzenieFa
{
    public IEnumerable<ProblemKsef> Sprawdz(KontekstFa k)
    {
        if (k.Faktura.Rodzaj == RodzajFaktury.Proforma)
        {
            yield return new("proforma", true);
        }

        if (k.Faktura.Status == StatusFaktury.Szkic)
        {
            yield return new("szkic", false);
        }

        // Schemat dopuszcza przyszłą datę, KSeF odrzuca datę późniejszą niż dzień przyjęcia faktury.
        if (k.Faktura.DataWystawienia > k.Dzis)
        {
            yield return new("data_przyszla", false);
        }
    }
}

internal sealed class SprawdzenieStronFa : ISprawdzenieFa
{
    public IEnumerable<ProblemKsef> Sprawdz(KontekstFa k)
    {
        var f = k.Faktura;
        if (f.Sprzedawca is not { } s || IdentyfikatorFa.Nip(s) is null)
        {
            yield return new("sprzedawca_nip", true);
        }

        if (f.Nabywca is not { } n)
        {
            yield return new("nabywca_brak", true);
            yield break;
        }

        if (IdentyfikatorFa.Nierozpoznany(n))
        {
            yield return new("nabywca_identyfikator", true);
        }
        else if (IdentyfikatorFa.Nip(n) is null)
        {
            // Art. 106gb ust. 4: fakturę udostępnia się w sposób uzgodniony z nabywcą, z kodem QR (ust. 5).
            yield return new("nabywca_poza_ksef", false);
        }

        // Podmiot2K: błędnego numeru nabywcy nie koryguje się danymi — wymagana jest korekta do zera i nowa faktura.
        if (f.Korekta?.NabywcaPrzed is { } przed && Domain.SharedKernel.Identyfikatory.Nip.Normalize(przed.Nip) != Domain.SharedKernel.Identyfikatory.Nip.Normalize(n.Nip))
        {
            yield return new("korekta_numeru_nabywcy", true);
        }
    }
}

internal sealed class SprawdzenieKwotFa : ISprawdzenieFa
{
    public IEnumerable<ProblemKsef> Sprawdz(KontekstFa k)
    {
        var f = k.Faktura;
        foreach (var stawka in k.StawkiKody.Where(s => k.Regula.Stawka(s) is null))
        {
            yield return new("stawka", true, new Dictionary<string, object?> { ["stawka"] = stawka });
        }

        if (f.Waluta != Faktura.WalutaKrajowa && f.Kurs is null)
        {
            yield return new("kurs", true);
        }

        if (f.Pozycje.Any(p => k.Regula.Stawka(p.StawkaVat) is { Zwolnienie: true })
            && (string.IsNullOrWhiteSpace(f.PodstawaZwolnienia) || f.PodstawaZwolnieniaKod is not { } kod || !k.Regula.PodstawyZwolnien.ContainsKey(kod)))
        {
            yield return new("podstawa_zwolnienia", true);
        }
    }
}
