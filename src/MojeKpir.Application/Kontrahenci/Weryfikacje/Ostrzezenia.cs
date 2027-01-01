using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

/// <summary>Ostrzeżenia z zapisanych sprawdzeń. Nie pyta usług zewnętrznych i nie wnioskuje z braku sprawdzenia.</summary>
public sealed class OstrzezeniaKontrahenta(IWeryfikacjaKontrahentaRepository weryfikacje, ITranslator translator)
{
    public const string RachunekSpozaWykazu = "zakup.ostrzezenie.rachunek_spoza_wykazu";
    public const string NabywcaNiepotwierdzony = "faktura.ostrzezenie.vies_niepotwierdzony";
    public const string DostawcaNieczynny = "zakup.ostrzezenie.dostawca_nieczynny_vat";

    /// <summary>Ostrzeżenia na karcie kontrahenta, w języku użytkownika.</summary>
    public async Task<IReadOnlyList<string>> KartyAsync(Kontrahent k, IReadOnlyList<RachunekKontrahentaDto> rachunki, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(k);
        ArgumentNullException.ThrowIfNull(rachunki);
        var wynik = rachunki.Where(r => r.StatusWeryfikacji == StatusRachunku.SpozaWykazu)
            .Select(r => translator.T("kontrahent.ostrzezenie.rachunek_spoza_wykazu", new Dictionary<string, object?> { ["rachunek"] = r.NumerMaskowany, ["dzien"] = Dzien(r.OstatniaWeryfikacja!.Value) }))
            .ToList();
        if (await weryfikacje.OstatniaRozstrzygnietaAsync(k.Id, RodzajWeryfikacji.Vies, ct).ConfigureAwait(false) is { Wynik: WynikWeryfikacji.Niepotwierdzony } vies)
        {
            wynik.Add(translator.T("kontrahent.ostrzezenie.vies", new Dictionary<string, object?> { ["numer"] = vies.Identyfikator, ["dzien"] = Dzien(vies.NaDzien) }));
        }

        return wynik;
    }

    /// <summary>Kody ostrzeżeń dokumentu zakupu.</summary>
    public async Task<IReadOnlyList<string>> ZakupuAsync(DokumentZakupu d, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.KontrahentId is not { } id)
        {
            return [];
        }

        var kontrahent = new KontrahentId(id);
        var wynik = new List<string>();
        if (await weryfikacje.MaRachunekSpozaWykazuAsync(kontrahent, ct).ConfigureAwait(false))
        {
            wynik.Add(RachunekSpozaWykazu);
        }

        if (d.VatRazem > 0m && d.RodzajZagraniczny is null
            && await weryfikacje.OstatniaRozstrzygnietaAsync(kontrahent, RodzajWeryfikacji.WykazStatus, ct).ConfigureAwait(false) is { Wynik: WynikWeryfikacji.Niepotwierdzony })
        {
            wynik.Add(DostawcaNieczynny);
        }

        return wynik;
    }

    /// <summary>Faktura dla nabywcy z UE, którego numeru VIES nie potwierdził: bez ważnego numeru nie ma stawki 0% (art. 42 ust. 1 pkt 1 ustawy o VAT).</summary>
    public async Task<FakturaDto> FakturyAsync(FakturaDto f, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(f);
        return f.KontrahentId is { } id && f.Ostrzezenia.Contains(FakturySupport.WymagaVatUe)
            && await weryfikacje.OstatniaRozstrzygnietaAsync(new KontrahentId(id), RodzajWeryfikacji.Vies, ct).ConfigureAwait(false) is { Wynik: WynikWeryfikacji.Niepotwierdzony }
                ? f with { Ostrzezenia = [.. f.Ostrzezenia, NabywcaNiepotwierdzony] }
                : f;
    }

    private string Dzien(DateOnly d) => d.ToString("d", translator.Culture);
}

/// <summary>
/// Zapłata przelewem za transakcję powyżej limitu z art. 19 Prawa przedsiębiorców, gdy kontrahent ma rachunek spoza wykazu (art. 117ba Ordynacji; dla faktur wystawionych do końca 2026 r. także art. 22p ust. 1 pkt 2 ustawy o PIT).
/// Program nie wie, na który rachunek poszedł przelew, więc tylko ostrzega.
/// </summary>
internal sealed class OstrzezenieRachunkuPlatnosci(IWeryfikacjaKontrahentaRepository weryfikacje, IRuleSetResolver reguly, IEnumerable<FormaPlatnosci> formy, WartoscTransakcji wartosc, ITranslator translator)
    : IOstrzezeniePlatnosci
{
    public async Task<IReadOnlyList<string>> OstrzezeniaAsync(Platnosc p, IReadOnlyCollection<Rozrachunek> rozrachunki, CancellationToken ct)
    {
        if (p.Anulowana || p.Kierunek != KierunekPlatnosci.Wyplyw || formy.Any(f => f.Kod == p.Forma && f.PozaRachunkiem)
            || await reguly.ForAsync(p.Data, ct).ConfigureAwait(false) is not { } zasady || zasady.Get(PlatnosciRuleKeys.LimitGotowki) is not { IsSuccess: true } limit)
        {
            return [];
        }

        var wynik = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rozrachunki.Where(r => r.KontrahentId is not null && r.Rodzaj == RodzajRozrachunku.Zobowiazanie && p.Alokacje.Any(a => a.RozrachunekId == r.Id)))
        {
            if (await wartosc.WZlotychAsync(r, ct).ConfigureAwait(false) > limit.Value && await weryfikacje.MaRachunekSpozaWykazuAsync(new KontrahentId(r.KontrahentId!.Value), ct).ConfigureAwait(false))
            {
                wynik.Add(zasady.Get(PlatnosciRuleKeys.WykazKosztDo) is { IsSuccess: true } kosztDo && r.DataDokumentu <= kosztDo.Value
                    ? "platnosc.ostrzezenie.rachunek_spoza_wykazu_koszt" : "platnosc.ostrzezenie.rachunek_spoza_wykazu");
            }
        }

        return [.. wynik.Select(k => translator.T(k))];
    }
}
