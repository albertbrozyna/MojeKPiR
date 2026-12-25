using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Raporty.Zrodla;

/// <summary>Zatwierdzone dokumenty zakupu wg daty wystawienia.</summary>
internal sealed class ZakupyZrodlo(IDokumentZakupuRepository zakupy, IEnumerable<IDocumentTypeDefinition> typy, ITranslator translator) : ReportSource<DokumentZakupu>(translator)
{
    public override string Code => "zakupy";

    public override string RequiredPermission => "zakupy.odczyt";

    public override string? PeriodField => "dataWystawienia";

    internal static Task<IReadOnlyList<DokumentZakupu>> ZatwierdzoneAsync(IDokumentZakupuRepository zakupy, DateOnly? od, DateOnly? @do, int limit, CancellationToken ct) =>
        zakupy.SearchAsync(new KryteriaZakupow(null, StatusDokumentuZakupu.Zatwierdzony, null, od, @do, null, "dataWystawienia", false, 0, limit), ct);

    /// <summary>Kwota dokumentu w złotych po jego kursie; <c>null</c> — brak kursu.</summary>
    internal static decimal? Zl(DokumentZakupu d, decimal kwota) => d.Waluta == Faktura.WalutaKrajowa ? kwota : d.Kurs?.NaZlote(kwota);

    protected override Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Pole>>(
    [
        Data("dataWystawienia", d => d.DataWystawienia),
        Data("dataKosztu", d => d.DataKosztu),
        Data("dataWplywu", d => d.DataWplywu),
        Tekst("numer", d => d.NumerObcy),
        Tekst("typ", d => d.TypDokumentu, FakturyZrodlo.OpcjeTypow(typy, KierunekDokumentu.Zakup, Translator)),
        Tekst("kontrahent", d => d.Dostawca?.Nazwa),
        Tekst("nip", d => d.DostawcaNip),
        Data("terminPlatnosci", d => d.TerminPlatnosci),
        Tekst("waluta", d => d.Waluta),
        Kwota("netto", d => d.NettoRazem),
        Kwota("vat", d => d.VatRazem),
        Kwota("brutto", d => d.BruttoRazem),
        Zlote("nettoPln", d => Zl(d, d.NettoRazem), pusteToBrakDanych: true),
        Zlote("bruttoPln", d => Zl(d, d.BruttoRazem), pusteToBrakDanych: true),
        Zlote("vatOdliczony", d => d.VatOdliczony),
        Zlote("koszt", d => d.KosztRazem),
    ]);

    protected override Task<IReadOnlyList<DokumentZakupu>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        ZatwierdzoneAsync(zakupy, query.From, query.To, query.MaxRows, cancellationToken);
}

/// <summary>Pozycje zatwierdzonych zakupów z kategorią kosztu.</summary>
internal sealed class PozycjeZakupowZrodlo(IDokumentZakupuRepository zakupy, IServiceProvider services, ITranslator translator)
    : ReportSource<PozycjeZakupowZrodlo.Rekord>(translator)
{
    internal sealed record Rekord(DokumentZakupu Dokument, PozycjaZakupu Pozycja);

    public override string Code => "zakupy.pozycje";

    public override string RequiredPermission => "zakupy.odczyt";

    public override string? PeriodField => "dataWystawienia";

    protected override async Task<IReadOnlyList<Pole>> PolaAsync(CancellationToken cancellationToken)
    {
        // Bez reguł kategorii (rok spoza danych) zostają kody.
        var kategorie = services.GetRequiredService<KategorieKosztowRejestr>();
        var rejestr = await kategorie.WszystkieAsync(kategorie.Dzis, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ReportParameterOption>? opcje = rejestr.IsSuccess ? [.. rejestr.Value.Select(k => new ReportParameterOption(k.Kod, k.Nazwa))] : null;
        return
        [
            Data("dataWystawienia", r => r.Dokument.DataWystawienia),
            Data("dataKosztu", r => r.Dokument.DataKosztu),
            Tekst("numer", r => r.Dokument.NumerObcy),
            Tekst("kontrahent", r => r.Dokument.Dostawca?.Nazwa),
            Tekst("nip", r => r.Dokument.DostawcaNip),
            Tekst("kategoria", r => r.Pozycja.KategoriaKod, opcje),
            Tekst("pozycja", r => r.Pozycja.Opis),
            Tekst("stawkaVat", r => r.Pozycja.StawkaVat),
            Tekst("waluta", r => r.Dokument.Waluta),
            Kwota("netto", r => r.Pozycja.Netto),
            Kwota("brutto", r => r.Pozycja.Brutto),
            Zlote("nettoPln", r => ZakupyZrodlo.Zl(r.Dokument, r.Pozycja.Netto), pusteToBrakDanych: true),
            Zlote("vatOdliczony", r => r.Pozycja.VatOdliczony),
            Zlote("koszt", r => r.Pozycja.KwotaKosztu),
        ];
    }

    protected override async Task<IReadOnlyList<Rekord>> RekordyAsync(ReportSourceQuery query, CancellationToken cancellationToken) =>
        [.. (await ZakupyZrodlo.ZatwierdzoneAsync(zakupy, query.From, query.To, query.MaxRows, cancellationToken).ConfigureAwait(false))
            .SelectMany(d => d.Pozycje.Select(p => new Rekord(d, p)))];
}
