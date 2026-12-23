using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>
/// Reguła księgowania faktury sprzedaży VAT (ADR-074): przychód w kwocie netto (u podatnika VAT — art. 14 ust. 1 ustawy o PIT) w polu przychodu ze sprzedaży
/// wskazanym w danych reguły dla wzoru obowiązującego w dniu zdarzenia; dowód = numer faktury (albo numer KSeF, gdy faktura go ma), kontrahent jako migawka
/// nabywcy (przy identyfikatorze podatkowym — bez nazwy i adresu, wg objaśnień wzoru 2026).
/// </summary>
public class FakturaSprzedazyPostingRule(ITranslator translator) : IPostingRule
{
    public const string KodReguly = "faktura.sprzedaz";

    public virtual string Kod => KodReguly;

    public virtual RuleKey<IReadOnlyList<RegulaKsiegowaniaKpir>> KluczDanych => KpirAutoksiegowanieRuleKeys.RegulyKsiegowania;

    public virtual bool Obsluguje(DokumentDoKsiegowania dokument) =>
        dokument.CzyKsiegowany && dokument.Kierunek == KierunekDokumentu.Sprzedaz
        && dokument.Agregat is AgregatyDokumentow.Faktura or AgregatyDokumentow.FakturaKoncowa;

    public virtual DateOnly DataZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) => dane.DataZdarzenia switch
    {
        DataPrzychoduKpir.NajwczesniejszaZDatSprzedazyIWystawienia =>
            dokument.DataSprzedazy is { } sprzedaz && sprzedaz < dokument.DataWystawienia ? sprzedaz : dokument.DataWystawienia,
        _ => dokument.DataWystawienia,
    };

    public Result<PropozycjaWpisuKpir> Zaproponuj(DokumentDoKsiegowania dokument, KontekstKsiegowania kontekst)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        ArgumentNullException.ThrowIfNull(kontekst);
        var d = kontekst.Dane;
        var wzor = kontekst.Wzor;
        if (!string.Equals(dokument.Waluta, Faktura.WalutaKrajowa, StringComparison.Ordinal))
        {
            return Error.BusinessRule("kpir.autoksiegowanie_waluta", "Księgowanie faktury w walucie obcej wymaga przeliczenia na PLN — nieobsługiwane.");
        }

        var kwoty = Kwoty(dokument, d);
        if (kwoty.Keys.FirstOrDefault(k => wzor.Pole(k) is not { Rodzaj: RodzajPolaKpir.Kwota }) is { } brak)
        {
            return Error.BusinessRule("kpir.autoksiegowanie_pole", "Wzór księgi nie ma pola wskazanego w regule księgowania.")
                .WithArgs(("pole", brak), ("wzor", wzor.Wersja));
        }

        var teksty = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(dokument.NumerKsef) && d.PoleNumeruKsef is { } poleKsef && wzor.Pole(poleKsef) is not null)
        {
            teksty[poleKsef] = dokument.NumerKsef;
        }
        else
        {
            teksty[d.PoleNumeruDowodu] = dokument.Numer;
        }

        teksty[Opis(wzor)] = OpisZdarzenia(dokument, d);

        string? kodKraju = null;
        var kontrahent = dokument.Kontrahent;
        if (kontrahent is not null)
        {
            var idPole = d.PolePodatkowegoIdentyfikatora is { } p && wzor.Pole(p) is not null ? p : null;
            if (idPole is not null && !string.IsNullOrWhiteSpace(kontrahent.Nip))
            {
                teksty[idPole] = kontrahent.Nip;
                kodKraju = string.IsNullOrWhiteSpace(kontrahent.KodKraju) ? "PL" : kontrahent.KodKraju;
            }
            else
            {
                Ustaw(teksty, wzor, d.PoleNazwyKontrahenta, kontrahent.Nazwa);
                Ustaw(teksty, wzor, d.PoleAdresuKontrahenta, string.Join(", ", new[] { kontrahent.AdresL1, kontrahent.AdresL2 }.Where(a => !string.IsNullOrWhiteSpace(a))));
            }
        }

        return new PropozycjaWpisuKpir(new DaneWpisuKpir(DataZdarzenia(dokument, d), false, teksty, kodKraju, kwoty,
            dokument.DowodWewnetrzny?.Podstawa, dokument.DowodWewnetrzny?.Dane.ToDictionary(x => x.Key, x => (string?)x.Value)));
    }

    /// <summary>Kwoty zapisu wg kodów pól wzoru.</summary>
    protected virtual IReadOnlyDictionary<string, decimal> Kwoty(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) =>
        new Dictionary<string, decimal> { [dane.PoleKwoty] = dane.KwotaZrodlowa == KwotaZrodlowaKpir.Brutto ? dokument.Brutto : dokument.Netto };

    protected virtual string OpisZdarzenia(DokumentDoKsiegowania dokument, RegulaKsiegowaniaKpir dane) => translator.T(dane.OpisKlucz, dokument.Numer);

    private static string Opis(WzorKpir wzor) =>
        wzor.Pola.First(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst).Kod;

    private static void Ustaw(Dictionary<string, string?> teksty, WzorKpir wzor, string? pole, string wartosc)
    {
        if (pole is not null && wzor.Pole(pole) is { Rodzaj: RodzajPolaKpir.Tekst } && !string.IsNullOrWhiteSpace(wartosc))
        {
            teksty[pole] = wartosc.Trim();
        }
    }
}
