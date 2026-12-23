using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Vat;

public readonly record struct InformacjaVatUeId(Guid Value) : IStronglyTypedId;

[EventContract("vat.eu_summary_approved", 1)]
public sealed record InformacjaVatUeZatwierdzona(Guid TenantId, Guid InformacjaId, string Miesiac, int Wersja) : IDomainEvent;

/// <summary>Część informacji: kody stawek ewidencji, które do niej wchodzą, i jej pola w strukturze XML; <paramref name="KrajeWylaczone"/> — prefiksy, których część nie dopuszcza.</summary>
public sealed record SekcjaVatUe(string Kod, IReadOnlyList<string> Stawki, string Grupa, string Symbol, bool Trojstronne, IReadOnlyList<string> KrajeWylaczone);

public sealed record StrukturaVatUe(string KodFormularza, string KodSystemowy, string WersjaSchemy, int Wariant, string PrzestrzenNazw);

/// <summary>Informacja podsumowująca VAT-UE i jej korekta VAT-UEK w danych reguł (<c>vat.informacja_ue</c>, ADR-087).</summary>
public sealed record ZasadyInformacjiUe(
    int DzienTerminu, int MiejscaZaokraglenia, IReadOnlyList<SekcjaVatUe> Sekcje, StrukturaVatUe Informacja, StrukturaVatUe Korekta, string PrzestrzenTypow)
{
    /// <summary>Termin złożenia bez przesunięcia na dzień roboczy (art. 100 ust. 3 ustawy o VAT).</summary>
    public DateOnly Termin(DateOnly miesiac) => new DateOnly(miesiac.Year, miesiac.Month, 1).AddMonths(1).AddDays(DzienTerminu - 1);
}

/// <summary>Łączna wartość transakcji z jednym kontrahentem w części informacji, w pełnych złotych.</summary>
public sealed record PozycjaVatUe(string Sekcja, string Kraj, string Numer, decimal Kwota)
{
    public bool TenSamKontrahent(PozycjaVatUe inna)
    {
        ArgumentNullException.ThrowIfNull(inna);
        return (Sekcja, Kraj, Numer) == (inna.Sekcja, inna.Kraj, inna.Numer);
    }
}

/// <summary>Pozycja korekty: <paramref name="Bylo"/> — wartość z poprzedniej wersji (<c>null</c> dla dopisanej), <paramref name="Jest"/> — obecna (<c>null</c> dla usuniętej).</summary>
public sealed record ZmianaVatUe(PozycjaVatUe? Bylo, PozycjaVatUe? Jest);

/// <summary>Pozycje miesiąca i numery dokumentów, których nie da się wykazać, bo kontrahent nie ma właściwego numeru VAT-UE.</summary>
public sealed record ZestawienieVatUe(IReadOnlyList<PozycjaVatUe> Pozycje, IReadOnlyList<string> BezNumeru)
{
    public static ZestawienieVatUe Oblicz(IEnumerable<ZapisVat> zapisy, ZasadyInformacjiUe zasady)
    {
        ArgumentNullException.ThrowIfNull(zapisy);
        ArgumentNullException.ThrowIfNull(zasady);
        var sprzedaz = zapisy.Where(z => z.Status == StatusZapisuVat.Ujety && z.Rejestr == RejestrVat.Sprzedaz).ToList();
        var pozycje = new List<PozycjaVatUe>();
        var bezNumeru = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var sekcja in zasady.Sekcje)
        {
            // Dokument i jego storno mają tę samą stronę, więc odwrócony dokument znosi się także wtedy, gdy nie ma numeru.
            var dokumenty = sprzedaz.GroupBy(z => z.DokumentId)
                .Select(g => (g.First().Numer, Strona: Numer(g.First().Kontrahent?.Nip, sekcja), Kwota: g.SelectMany(z => z.Stawki).Where(s => sekcja.Stawki.Contains(s.Stawka)).Sum(s => s.Netto)))
                .Where(d => d.Kwota != 0m).ToList();
            bezNumeru.UnionWith(dokumenty.Where(d => d.Strona is null).Select(d => d.Numer));
            pozycje.AddRange(dokumenty.Where(d => d.Strona is not null).GroupBy(d => d.Strona!.Value)
                .Select(g => new PozycjaVatUe(
                    sekcja.Kod, g.Key.Prefiks, g.Key.Value[2..], decimal.Round(g.Sum(d => d.Kwota), zasady.MiejscaZaokraglenia, MidpointRounding.AwayFromZero)))
                .Where(p => p.Kwota != 0m).OrderBy(p => p.Kraj, StringComparer.Ordinal).ThenBy(p => p.Numer, StringComparer.Ordinal));
        }

        return new ZestawienieVatUe(pozycje, [.. bezNumeru]);
    }

    /// <summary>Różnice do korekty: tylko pozycje zmienione, dopisane i usunięte.</summary>
    public static IReadOnlyList<ZmianaVatUe> Porownaj(IReadOnlyList<PozycjaVatUe> bylo, IReadOnlyList<PozycjaVatUe> jest)
    {
        ArgumentNullException.ThrowIfNull(bylo);
        ArgumentNullException.ThrowIfNull(jest);
        return
        [
            .. bylo.Select(b => new ZmianaVatUe(b, jest.FirstOrDefault(b.TenSamKontrahent))).Where(z => z.Bylo != z.Jest),
            .. jest.Where(j => !bylo.Any(j.TenSamKontrahent)).Select(j => new ZmianaVatUe(null, j)),
        ];
    }

    private static NumerVatUe? Numer(string? nip, SekcjaVatUe sekcja) =>
        NumerVatUe.Create(nip) is { IsSuccess: true, Value: var n } && n.Prefiks != "PL" && !sekcja.KrajeWylaczone.Contains(n.Prefiks) ? n : null;
}

/// <summary>
/// Zatwierdzona wersja informacji podsumowującej za miesiąc (ADR-087). Rekord jest tylko dopisywany: wersja 1 to VAT-UE, każda następna — korekta VAT-UEK
/// względem poprzedniej. Informacja robocza liczy się na bieżąco z ewidencji.
/// </summary>
public sealed class InformacjaVatUe : AggregateRoot<InformacjaVatUeId>, ITenantOwned
{
    private List<PozycjaVatUe> _pozycje = [];

    private InformacjaVatUe()
        : base(new InformacjaVatUeId(Guid.AllBitsSet))
    {
    }

    private InformacjaVatUe(InformacjaVatUeId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Pierwszy dzień miesiąca powstania obowiązku podatkowego.</summary>
    public DateOnly Miesiac { get; private set; }

    public int Wersja { get; private set; }

    public IReadOnlyList<PozycjaVatUe> Pozycje => _pozycje;

    public string? Uzasadnienie { get; private set; }

    public DateTimeOffset ZatwierdzonoO { get; private set; }

    public static Result<InformacjaVatUe> Zatwierdz(
        InformacjaVatUeId id, TenantId tenantId, DateOnly miesiac, InformacjaVatUe? poprzednia, ZestawienieVatUe zestawienie, string? uzasadnienie, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(zestawienie);
        if (zestawienie.BezNumeru.Count > 0)
        {
            var numery = string.Join(", ", zestawienie.BezNumeru);
            return Error.BusinessRule("vat.ue_brak_numeru", $"Kontrahent nie ma właściwego numeru VAT-UE w dokumentach: {numery}.").WithArgs(("dokumenty", numery));
        }

        if (poprzednia is null ? zestawienie.Pozycje.Count == 0 : ZestawienieVatUe.Porownaj(poprzednia.Pozycje, zestawienie.Pozycje).Count == 0)
        {
            return poprzednia is null
                ? Error.BusinessRule("vat.ue_brak_transakcji", "W tym miesiącu nie ma transakcji do wykazania — informacji się nie składa.")
                : Error.BusinessRule("vat.ue_bez_zmian", "Informacja jest zatwierdzona i nic się w niej nie zmieniło.");
        }

        var i = new InformacjaVatUe(id)
        {
            TenantId = tenantId, Miesiac = OkresyVat.PoczatekMiesiaca(miesiac), Wersja = (poprzednia?.Wersja ?? 0) + 1, ZatwierdzonoO = teraz,
            Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim(), _pozycje = [.. zestawienie.Pozycje],
        };
        i.Raise(new InformacjaVatUeZatwierdzona(tenantId.Value, id.Value, i.Miesiac.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), i.Wersja));
        return i;
    }
}
