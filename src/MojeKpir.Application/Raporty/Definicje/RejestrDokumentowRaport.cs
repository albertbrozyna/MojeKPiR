using Microsoft.Extensions.Options;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Raporty.Zrodla;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Rejestr wystawionych faktur i zatwierdzonych zakupów w jednej tabeli; użytkownik widzi tylko dokumenty, do których ma uprawnienie.</summary>
internal sealed class RejestrDokumentowRaport(
    IFakturaRepository faktury, IDokumentZakupuRepository zakupy, IEnumerable<IDocumentTypeDefinition> typy, WykonawcaRaportu wykonawca, IOptions<RaportyOptions> options, ITranslator translator)
    : IReportDefinition
{
    private const string Sprzedaz = "sprzedaz";
    private const string Zakup = "zakup";

    public string Code => "dokumenty.rejestr";

    public string Name => translator.T($"raport.{Code}.nazwa");

    public string Description => translator.T($"raport.{Code}.opis");

    public string? RequiredPermission => null;

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        .. wykonawca.ParametryOkresu(OkresyRaportu.BiezacyMiesiac),
        new("zakres", translator.T("raport.parametr.zakres"), ReportParameterType.Choice, Options: [new(Sprzedaz, translator.T("raport.zakres.sprzedaz")), new(Zakup, translator.T("raport.zakres.zakup"))]),
    ];

    public bool IsAvailable(Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return hasPermission("faktury.odczyt") || hasPermission("zakupy.odczyt");
    }

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        if (OkresRaportu.Sprawdz(parameters, translator) is { } blad)
        {
            return blad;
        }

        var zakres = parameters.Choice("zakres");
        var (widziSprzedaz, widziZakupy) = (context.HasPermission("faktury.odczyt"), context.HasPermission("zakupy.odczyt"));
        if ((zakres == Sprzedaz && !widziSprzedaz) || (zakres == Zakup && !widziZakupy))
        {
            return Error.Forbidden("raporty.brak_uprawnienia_danych", "Nie masz uprawnień do danych wybranych w raporcie.");
        }

        var (od, @do, limit) = (parameters.Date("od"), parameters.Date("do"), options.Value.MaksRekordowZrodla);
        var sprzedaz = widziSprzedaz && zakres != Zakup ? await FakturyZrodlo.WystawioneAsync(faktury, od, @do, limit, cancellationToken).ConfigureAwait(false) : [];
        var koszty = widziZakupy && zakres != Sprzedaz ? await ZakupyZrodlo.ZatwierdzoneAsync(zakupy, od, @do, limit, cancellationToken).ConfigureAwait(false) : [];
        if (sprzedaz.Count > limit || koszty.Count > limit)
        {
            return RaportySupport.ZaDuzoDanych;
        }

        string Typ(string kod) => typy.FirstOrDefault(x => x.Kod == kod) is { } t ? translator.T(t.NazwaKlucz) : kod;
        var wiersze = sprzedaz.Select(f => (f.DataWystawienia, f.Numer, Wiersz: (IReadOnlyList<object?>)
            [
                f.DataWystawienia, translator.T("raport.zakres.sprzedaz"), Typ(f.TypDokumentu), f.Numer, f.Nabywca?.Nazwa, f.Nabywca?.Nip, f.Waluta, f.NettoRazem, f.VatRazem, f.BruttoRazem,
                f.PodsumowaniePln?.Sum(s => s.Brutto),
            ]))
            .Concat(koszty.Select(d => (d.DataWystawienia, Numer: (string?)d.NumerObcy, Wiersz: (IReadOnlyList<object?>)
            [
                d.DataWystawienia, translator.T("raport.zakres.zakup"), Typ(d.TypDokumentu), d.NumerObcy, d.Dostawca?.Nazwa, d.DostawcaNip, d.Waluta, d.NettoRazem, d.VatRazem, d.BruttoRazem,
                ZakupyZrodlo.Zl(d, d.BruttoRazem),
            ])))
            .OrderBy(w => w.DataWystawienia).ThenBy(w => w.Numer, StringComparer.CurrentCulture).Select(w => w.Wiersz).ToList();

        ReportColumn Kolumna(string klucz, ReportColumnType typ) => new(klucz, translator.T($"raport.pole.{klucz}"), typ);
        return new ReportResult(
            [
                Kolumna("dataWystawienia", ReportColumnType.Date), new("zakres", translator.T("raport.parametr.zakres"), ReportColumnType.Text), Kolumna("typ", ReportColumnType.Text),
                Kolumna("numer", ReportColumnType.Text), Kolumna("kontrahent", ReportColumnType.Text), Kolumna("nip", ReportColumnType.Text), Kolumna("waluta", ReportColumnType.Text),
                Kolumna("netto", ReportColumnType.Money), Kolumna("vat", ReportColumnType.Money), Kolumna("brutto", ReportColumnType.Money), Kolumna("bruttoPln", ReportColumnType.Money),
            ],
            wiersze);
    }
}
