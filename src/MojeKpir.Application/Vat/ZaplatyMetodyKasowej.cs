using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public static class MetodaKasowaVatRuleKeys
{
    public static readonly RuleKey<ZasadyMetodyKasowejVat> Zasady = new("vat.metoda_kasowa");
}

internal sealed class MetodaKasowaVatRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions => [new(MetodaKasowaVatRuleKeys.Zasady.Name, typeof(ZasadyMetodyKasowejVat), "VAT — metoda kasowa: obowiązek bez zapłaty", "dni")];
}

/// <summary>
/// Pełna zapłata dokumentu ustala okres zapisów czekających na zapłatę (art. 21 ust. 1, art. 86 ust. 10e). Zapłaty z różnych miesięcy zostawiają zapis do decyzji użytkownika,
/// bo podatek powstaje wtedy częściami; tak samo sprzedaż zapłacona po 180 dniach, gdzie okres zależy od statusu nabywcy.
/// </summary>
internal sealed class ZaplataDokumentuVatHandler(ITenantContext tenant, IRozrachunkiRepository rozrachunki, IVatRepository vat, EwidencjonowanieVat ewidencja, IRuleSetResolver reguly)
    : IEventHandler<RozrachunekRozliczony>
{
    /// <summary>Znacznik okresu ustalonego z zapłaty — tylko taki zapis wraca do oczekujących po cofnięciu płatności.</summary>
    internal const string ZZaplaty = "Data zapłaty z rozrachunków";

    public async Task Handle(RozrachunekRozliczony domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (domainEvent.DokumentId is not { } dokument
            || await rozrachunki.RozrachunekAsync(new RozrachunekId(domainEvent.RozrachunekId), cancellationToken).ConfigureAwait(false) is not { Saldo: 0m, Zmiany.Count: 0 } r)
        {
            return;
        }

        var dni = (await rozrachunki.PlatnosciRozrachunkuAsync(r.Id, cancellationToken).ConfigureAwait(false)).Select(p => p.Data).ToList();
        if (dni.Count == 0 || dni.Select(OkresyVat.PoczatekMiesiaca).Distinct().Count() != 1)
        {
            return;
        }

        var zaplata = dni.Max();
        foreach (var z in (await vat.ZapisyDokumentuAsync(dokument, cancellationToken).ConfigureAwait(false)).Where(z => z.PowodOczekiwania == PowodyOczekiwaniaVat.Zaplata))
        {
            if (z.Rejestr == RejestrVat.Zakup)
            {
                // Prawo do odliczenia powstaje z zapłatą, ale nie wcześniej niż z otrzymaniem faktury.
                var prawo = zaplata > z.DataVat ? zaplata : z.DataVat;
                z.Ujmij(prawo, await ewidencja.MiesiacOdliczeniaAsync(prawo, cancellationToken).ConfigureAwait(false), ZZaplaty);
                continue;
            }

            var zasady = (await reguly.ForAsync(z.DataVat, cancellationToken).ConfigureAwait(false)).Get(MetodaKasowaVatRuleKeys.Zasady);
            if (zasady.IsSuccess && zaplata < z.DataVat.AddDays(zasady.Value.DniBezZaplaty - 1))
            {
                z.Ujmij(zaplata, zaplata, ZZaplaty);
            }
        }
    }
}

internal sealed class CofnietaZaplataDokumentuVatHandler(ITenantContext tenant, IVatRepository vat) : IEventHandler<RozrachunekOtwartyPonownie>
{
    public async Task Handle(RozrachunekOtwartyPonownie domainEvent, CancellationToken cancellationToken)
    {
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        if (domainEvent.DokumentId is not { } dokument)
        {
            return;
        }

        // Okres już rozliczony zostaje — zmienia go dopiero korekta rozliczenia.
        foreach (var z in (await vat.ZapisyDokumentuAsync(dokument, cancellationToken).ConfigureAwait(false))
            .Where(z => z.RozliczenieId is null && z.Uzasadnienie == ZaplataDokumentuVatHandler.ZZaplaty))
        {
            z.CzekajNa(PowodyOczekiwaniaVat.Zaplata);
        }
    }
}
