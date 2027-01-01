using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>Wpłata VAT — zapisuje i usuwa ją istniejąca komenda modułu VAT. Dopasowania sprzed etapu 08d nie mają zapisu i tylko opisują transakcję.</summary>
internal sealed class VatCel(
    IWplatyVatRepository vat, VatKontekst kontekstVat, IFirmaRepository firmy, IParowanieRepository parowanie, IRequestHandler<ZarejestrujWplateVat, Result<WplataVatDto>> zapis,
    IRequestHandler<UsunWplateVat, Result> usuniecie, IValidator<ZarejestrujWplateVat> walidator) : ICelDopasowania
{
    public string Kod => "vat";

    public int Kolejnosc => 50;

    public string? Uprawnienie => "vat.edycja";

    public string? DomyslneRozpoznawanie => PrzelewPodatkowy.PoczatekMikrorachunku;

    public IReadOnlyList<WagaDomyslna> Wagi => PrzelewPodatkowy.Wagi;

    public async Task<IReadOnlyList<PropozycjaCelu>> ProponujAsync(KontekstParowania kontekst, CancellationToken cancellationToken)
    {
        var tytul = PrzelewPodatkowy.Z(kontekst.Tytul);
        if (!WplatyPubliczne.Rozpoznany(kontekst, this) || tytul.Pasuje("VAT", "JPK") is not { } sila)
        {
            return [];
        }

        var data = kontekst.Transakcja.DataKsiegowania;
        var wplaty = await vat.WszystkieAsync(cancellationToken).ConfigureAwait(false);
        var powody = new List<UzasadnienieDopasowania> { new(PowodyParowania.RozpoznanyPrzelew, sila, tytul.Symbol ?? kontekst.Transakcja.KontrahentIbanMaskowany) };
        if (await WplatyPubliczne.WolnyAsync(parowanie, kontekst, wplaty.Select(w => (w.Id.Value, w.Data, w.Kwota)), cancellationToken).ConfigureAwait(false) is { } id)
        {
            var w = wplaty.First(x => x.Id.Value == id);
            return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: w.Okres, ZapisId: id), [.. powody, new(PowodyParowania.IstniejacyZapis, 1m, WplatyPubliczne.Data(w.Data))], [])];
        }

        var okres = tytul.Okres;
        if (okres is not null)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.OkresWTytule, 1m, okres));
        }

        var nalezny = (await kontekstVat.RozliczeniaAsync(cancellationToken).ConfigureAwait(false)).GroupBy(r => r.OkresOd).Select(g => g.MaxBy(r => r.Wersja)!)
            .Where(r => r.Kwoty.DoWplaty == kontekst.Kwota && r.OkresOd < data).Select(r => (r.OkresOd, Okres: r.Okres.ToString()))
            .Where(r => (okres is null || r.Okres == okres) && !wplaty.Any(w => w.Okres == r.Okres)).OrderByDescending(r => r.OkresOd).Select(r => r.Okres).FirstOrDefault();
        if (nalezny is not null)
        {
            powody.Add(new UzasadnienieDopasowania(PowodyParowania.KwotaDokladna, 1m));
        }

        var kwartalny = (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.OkresVat, data)?.Wartosc == "Kwartalny";
        return [new PropozycjaCelu(new DopasowanieDane(Kod, Okres: okres ?? nalezny ?? PrzelewPodatkowy.PoprzedniOkres(data, kwartalny)), powody, [])];
    }

    public async Task<Result<ZapisCelu>> ZapiszAsync(TransakcjaBankowa transakcja, DopasowanieDane dane, CancellationToken cancellationToken)
    {
        if (WplatyPubliczne.Blad(transakcja) is { } blad)
        {
            return blad;
        }

        if (dane.ZapisId is { } id)
        {
            return await vat.GetAsync(new WplataVatId(id), cancellationToken).ConfigureAwait(false) is { } w && w.Kwota == -transakcja.Kwota
                ? new ZapisCelu(id, Utworzony: false, w.Okres)
                : BledyCelu.InnyZapis;
        }

        var komenda = new ZarejestrujWplateVat(new WplataVatDane(
            transakcja.DataKsiegowania, dane.Okres ?? string.Empty, -transakcja.Kwota, ReguliWyciagow.Przytnij(dane.Opis ?? transakcja.Tytul, WplataVat.MaksymalnaDlugoscOpisu)));
        if (WplatyPubliczne.Bledy(await walidator.ValidateAsync(komenda, cancellationToken).ConfigureAwait(false)) is { } niepoprawne)
        {
            return niepoprawne;
        }

        var wynik = await zapis.Handle(komenda, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : new ZapisCelu(wynik.Value.Id, Utworzony: true, wynik.Value.Okres);
    }

    public async Task<Result> CofnijAsync(Guid zapisId, string powod, CancellationToken cancellationToken) =>
        WplatyPubliczne.BrakToNieBlad(await usuniecie.Handle(new UsunWplateVat(zapisId), cancellationToken).ConfigureAwait(false));
}
