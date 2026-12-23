using MojeKpir.Application.KursyWalut;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Dzień, przed którym szuka się kursu — wartość z danych reguły.</summary>
public enum DzienKursu
{
    /// <summary>
    /// Wcześniejsza z dat sprzedaży i wystawienia: obowiązek podatkowy z chwilą dostawy/usługi, a gdy fakturę wystawiono wcześniej — dzień wystawienia
    /// (art. 31a ust. 1–2 ustawy o VAT); ta sama data wyznacza przychód (art. 14 ust. 1c i art. 11a ust. 1 ustawy o PIT).
    /// </summary>
    WczesniejszaZDatSprzedazyIWystawienia = 1,

    DataWystawienia = 2,
}

/// <summary>Zasady kursu faktury w walucie obcej (reguła <c>vat.kurs_faktury</c>, ADR-076).</summary>
public sealed record ZasadyKursuFaktury(DzienKursu Dzien);

public static class KursFakturyRuleKeys
{
    public static readonly RuleKey<ZasadyKursuFaktury> Zasady = new("vat.kurs_faktury");
}

internal sealed class KursFakturyRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(KursFakturyRuleKeys.Zasady.Name, typeof(ZasadyKursuFaktury), "Dzień kursu waluty faktury sprzedaży (średni kurs NBP z ostatniego dnia roboczego przed tym dniem)", "zasady")];
}

/// <summary>Kurs średni NBP dla faktury wg zasad z danych reguł; kurs dnia, którego tabeli jeszcze nie ma, jest odrzucany (późniejsza publikacja zmieniłaby wynik).</summary>
public sealed class KursFakturyService(IExchangeRateProvider kursy, IRuleSetResolver reguly, TimeProvider time)
{
    public async Task<Result<KursFaktury>> UstalAsync(string waluta, DateOnly dataWystawienia, DateOnly? dataSprzedazy, CancellationToken cancellationToken)
    {
        var zasady = (await reguly.ForAsync(FakturySupport.DzienRegul(dataWystawienia, dataSprzedazy), cancellationToken).ConfigureAwait(false)).Get(KursFakturyRuleKeys.Zasady);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var dzien = zasady.Value.Dzien == DzienKursu.WczesniejszaZDatSprzedazyIWystawienia && dataSprzedazy is { } s && s < dataWystawienia ? s : dataWystawienia;
        if (dzien > DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime))
        {
            return Error.BusinessRule("faktura.kurs_przyszly", "Kurs dla przyszłej daty nie jest jeszcze ogłoszony — wystaw fakturę w tym dniu albo podaj kurs ręcznie.");
        }

        var kurs = await kursy.OstatniPrzedDniemAsync(waluta, dzien, null, cancellationToken).ConfigureAwait(false);
        return kurs.IsFailure ? kurs.Error : new KursFaktury(kurs.Value.Kurs, kurs.Value.DataObowiazywania, kurs.Value.NumerTabeli, "NBP", null);
    }
}
