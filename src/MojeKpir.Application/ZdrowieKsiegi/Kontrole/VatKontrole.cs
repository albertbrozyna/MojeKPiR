using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>Dokumenty czynnego podatnika, których nie ma w ewidencji VAT, choć powinny tam być (faktury sprzedaży, zakupy z podatkiem do odliczenia i zakupy zagraniczne).</summary>
internal sealed class EwidencjaVatKontrola(IVatRepository vat, VatKontekst kontekstVat, ITranslator translator) : IKontrolaSpojnosci
{
    private const int Limit = 1000;

    public string Kod => "vat";

    public int Kolejnosc => 50;

    public string WymaganeUprawnienie => "vat.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var (faktury, zakupy) = await vat.BezZapisuAsync(kontekst.Od, kontekst.Do, Limit, cancellationToken).ConfigureAwait(false);
        var ustalenia = new List<Ustalenie>();
        foreach (var f in faktury)
        {
            if (await kontekstVat.CzynnyAsync(f.DataSprzedazy ?? f.DataWystawienia, cancellationToken).ConfigureAwait(false) == true)
            {
                ustalenia.Add(Sprawa(nameof(Faktura), f.Id.Value, "zdrowie.vat.brak_sprzedazy", f.Numer, f.DataWystawienia));
            }
        }

        foreach (var d in zakupy)
        {
            if (await kontekstVat.CzynnyAsync(d.DzienObowiazkuVat ?? d.DataSprzedazy ?? d.DataWystawienia, cancellationToken).ConfigureAwait(false) == true)
            {
                ustalenia.Add(Sprawa(ZakupySupport.Agregat, d.Id.Value, "zdrowie.vat.brak_zakupu", d.NumerObcy, d.DataWystawienia));
            }
        }

        return new WynikKontroli(ustalenia, faktury.Count == Limit || zakupy.Count == Limit ? translator.T("zdrowie.niepelna_lista", Limit) : null);

        Ustalenie Sprawa(string agregat, Guid id, string klucz, string? numer, DateOnly data) =>
            new($"{id:N}", PoziomUstalenia.Blad, translator.T(klucz, numer), data, LinkiDokumentow.Dla(agregat, id, kontekst.MaUprawnienie));
    }
}

/// <summary>Zbliżanie się do limitu zwolnienia z VAT i jego przekroczenie — tylko dla firm, które nie są czynnym podatnikiem. Progi jak na ekranie rozliczeń VAT.</summary>
internal sealed class LimitVatKontrola(IServiceProvider services, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "limit_vat";

    public int Kolejnosc => 60;

    public string WymaganeUprawnienie => "vat.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        if (kontekst.Od > kontekst.Dzis)
        {
            return WynikKontroli.BezUwag;
        }

        var stan = await services.GetRequiredService<IRequestHandler<StanLimituZwolnienia, Result<LimitZwolnieniaVatDto>>>()
            .Handle(new StanLimituZwolnienia(kontekst.Do.Year), cancellationToken).ConfigureAwait(false);
        if (stan.IsFailure)
        {
            return WynikKontroli.Niesprawdzona(translator.Translate(stan.Error));
        }

        var s = stan.Value;
        return s switch
        {
            { CzynnyPodatnik: null } => WynikKontroli.Niesprawdzona(translator.T("zdrowie.limit_vat.brak_statusu")),
            { CzynnyPodatnik: true } or { Poziom: "ok" } => WynikKontroli.BezUwag,
            { Poziom: "przekroczony" } => new WynikKontroli(
                [new Ustalenie($"{s.Rok}:{s.Poziom}", PoziomUstalenia.Blad, translator.T("zdrowie.limit_vat.przekroczony", Kwota(s.Limit)), s.DataPrzekroczenia, "/vat/rozliczenia")]),
            _ => new WynikKontroli(
                [new Ustalenie($"{s.Rok}:{s.Poziom}", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.limit_vat.blisko", Kwota(s.Sprzedaz), Kwota(s.Limit), s.Rok.ToString(translator.Culture)), Link: "/vat/rozliczenia")]),
        };

        string Kwota(decimal k) => translator.FormatMoney(k, Faktura.WalutaKrajowa);
    }
}
