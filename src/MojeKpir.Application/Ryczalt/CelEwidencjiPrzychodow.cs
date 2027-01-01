using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

/// <summary>
/// Księgowanie dokumentów ryczałtowca: sprzedaż trafia do szkiców ewidencji przychodów z podziałem na stawki pozycji, koszty są pomijane (art. 12 ust. 2 — podatek bez
/// pomniejszania o koszty), a różnica kursowa od należności powiększa albo zmniejsza przychód w stawkach faktury (art. 6 ust. 1c).
/// </summary>
internal sealed class CelEwidencjiPrzychodow(
    IEwidencjaPrzychodowRepository ewidencja, KsiegowanieEwidencji ksiegowanie, StawkiRyczaltu stawki, IFakturaRepository faktury, IRozniceKursoweRepository roznice, ITenantContext tenant,
    IIdGenerator ids, ITranslator translator, TimeProvider time) : ICelKsiegowania
{
    public Task<bool> ObslugujeAsync(DateOnly data, CancellationToken cancellationToken) => stawki.CzyRyczaltAsync(data, cancellationToken);

    public async Task<WynikCeluKsiegowania> KsiegujAsync(DokumentDoKsiegowania dokument, string regula, DateOnly data, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return WynikCeluKsiegowania.Odrzucony(TenancyErrors.NoTenant);
        }

        RoznicaKursowa? roznica = null;
        if (dokument.Agregat == RoznicaKursowaPostingRule.Agregat)
        {
            roznica = await roznice.GetAsync(new RoznicaKursowaId(dokument.Id), cancellationToken).ConfigureAwait(false);
        }
        else if (dokument.Kierunek == KierunekDokumentu.Zakup)
        {
            return WynikCeluKsiegowania.Pomijany("ryczalt.zakup_pominiety");
        }

        if (await faktury.GetAsync(new FakturaId(roznica?.DokumentId ?? dokument.CzescDokumentuId ?? dokument.Id), cancellationToken).ConfigureAwait(false) is not { } faktura)
        {
            return WynikCeluKsiegowania.Pomijany("ryczalt.roznica_zakupu");
        }

        var dozwolone = await ksiegowanie.StawkiAsync(data, cancellationToken).ConfigureAwait(false);
        if (dozwolone.IsFailure)
        {
            return WynikCeluKsiegowania.Odrzucony(dozwolone.Error);
        }

        if (PodzialPrzychodu.Faktury(faktura, await stawki.DomyslnaAsync(data, cancellationToken).ConfigureAwait(false)) is not { } kwoty)
        {
            return WynikCeluKsiegowania.Odrzucony(Error.BusinessRule("ryczalt.brak_stawki", "Pozycja faktury nie ma stawki ryczałtu, a firma nie ma stawki domyślnej."));
        }

        string? uwagi = dokument.Korekta is { } k ? translator.T("ryczalt.uwagi.korekta", k.KorygowanyNumer) : null;
        if (roznica is not null)
        {
            kwoty = PodzialPrzychodu.Proporcjonalnie(roznica.Rodzaj == RodzajRoznicyKursowej.Ujemna ? -roznica.Kwota : roznica.Kwota, kwoty);
            uwagi = translator.T("ryczalt.uwagi.roznica_kursowa");
        }

        if (dokument.CzescDokumentuId is not null)
        {
            kwoty = PodzialPrzychodu.Proporcjonalnie(dokument.Netto, kwoty);
        }

        if (kwoty.Count == 0)
        {
            return WynikCeluKsiegowania.Pomijany("ryczalt.bez_przychodu");
        }

        var nip = faktura.Nabywca?.Nip;
        var dane = new DaneWpisuEwidencji(data, dokument.Numer, kwoty, NumerKsef: dokument.NumerKsef, KodKraju: nip is null ? null : faktura.Nabywca!.KodKraju, IdentyfikatorKontrahenta: nip, Uwagi: uwagi);
        var wpis = WpisEwidencji.Utworz(new(ids.NewId()), tenantId, dane, dozwolone.Value, time.GetUtcNow(), dokument.Id, regula);
        if (wpis.IsFailure)
        {
            return WynikCeluKsiegowania.Odrzucony(wpis.Error);
        }

        ewidencja.Add(wpis.Value);
        return WynikCeluKsiegowania.Zapisany(wpis.Value.Id.Value);
    }

    public async Task<bool?> WycofajAsync(Guid wpisId, CancellationToken cancellationToken)
    {
        if (await ewidencja.GetAsync(new(wpisId), cancellationToken).ConfigureAwait(false) is not { } wpis)
        {
            return null;
        }

        if (wpis.MoznaZmienic().IsFailure)
        {
            return await ewidencja.StornoDlaAsync(wpisId, cancellationToken).ConfigureAwait(false) is null;
        }

        ewidencja.Remove(wpis);
        return false;
    }

    public async Task<IReadOnlyDictionary<Guid, string>> LinkiAsync(IReadOnlyCollection<Guid> wpisy, CancellationToken cancellationToken) =>
        (await ewidencja.GetManyAsync(wpisy, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id.Value, w => $"/ewidencja-przychodow/{w.Id.Value}");
}

/// <summary>Przychody z zaksięgowanych zapisów jako podstawa składki zdrowotnej.</summary>
internal sealed class PrzychodyZEwidencji(IEwidencjaPrzychodowRepository ewidencja) : IPrzychodyEwidencji
{
    private readonly Dictionary<int, PrzychodyEwidencjiRoku> _lata = [];

    public async Task<PrzychodyEwidencjiRoku> RokAsync(int rok, CancellationToken cancellationToken)
    {
        if (_lata.TryGetValue(rok, out var gotowe))
        {
            return gotowe;
        }

        var wpisy = await ewidencja.ZaksiegowaneAsync(rok, cancellationToken).ConfigureAwait(false);
        var zamkniete = (await ewidencja.OkresyAsync(rok, cancellationToken).ConfigureAwait(false)).Where(o => o.Zamkniety).Select(o => o.Miesiac).ToHashSet();
        return _lata[rok] = new([.. Enumerable.Range(1, 12).Select(m => wpisy.Where(w => w.Miesiac == m).Sum(w => w.Razem))], zamkniete)
        {
            Dni = [.. wpisy.Select(w => new PrzychodDnia(w.Miesiac, w.DataPrzychodu, w.Razem))],
        };
    }
}
