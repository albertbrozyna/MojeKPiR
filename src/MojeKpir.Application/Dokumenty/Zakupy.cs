using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Typ dokumentu zakupu (ADR-078): nowy typ = nowa klasa zarejestrowana jako <see cref="IDocumentTypeDefinition"/>, także w pluginie.</summary>
public interface ITypDokumentuZakupu : IDocumentTypeDefinition
{
    /// <summary>Czy dokument może wykazywać podatek VAT (rachunek — nie).</summary>
    bool CzyZVat => true;

    /// <summary>Czy dokument jest fakturą uproszczoną — obowiązuje próg kwoty (art. 106e ust. 5 pkt 3 ustawy o VAT).</summary>
    bool CzyFakturaUproszczona => false;

    /// <summary>Czy dokument koryguje inny dokument zakupu (pozycje to różnice ze znakiem).</summary>
    bool CzyKorekta => false;

    /// <summary>Czy to dowód wewnętrzny — sporządzany przez firmę, z własną numeracją i podstawą z § 8 rozporządzenia KPiR.</summary>
    bool CzyDowodWewnetrzny => false;

    /// <summary>Czy dokument może być zakupem zagranicznym, od którego podatek rozlicza nabywca.</summary>
    bool CzyZagraniczny => CzyZVat && !CzyFakturaUproszczona && !CzyDowodWewnetrzny;
}

internal abstract class TypZakupu : ITypDokumentuZakupu
{
    public abstract string Kod { get; }

    public string NazwaKlucz => $"dokument.typ.{Kod}";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Zakup;

    public string Agregat => ZakupySupport.Agregat;

    public bool CzyKsef => false;

    public bool CzyKsiegowany => true;

    public virtual bool CzyZVat => true;

    public virtual bool CzyFakturaUproszczona => false;

    public virtual bool CzyKorekta => false;

    public virtual bool CzyDowodWewnetrzny => false;
}

internal sealed class FakturaZakupuTypDokumentu : TypZakupu
{
    public const string KodTypu = "FZ";

    public override string Kod => KodTypu;
}

internal sealed class RachunekZakupuTypDokumentu : TypZakupu
{
    public override string Kod => "RACH";

    public override bool CzyZVat => false;
}

internal sealed class ParagonZNipTypDokumentu : TypZakupu
{
    public override string Kod => "PAR";

    public override bool CzyFakturaUproszczona => true;
}

/// <summary>Pozycja wejściowa. Bez <paramref name="Vat"/> kwota podatku jest liczona ze stawki; bez procentów — obowiązują domyślne z kategorii.</summary>
public sealed record PozycjaZakupuDane(
    string? Opis, string? Kategoria, decimal Netto, string? StawkaVat = null, decimal? Vat = null, decimal? ProcentVat = null, decimal? ProcentKup = null,
    decimal? Ilosc = null, string? Jednostka = null, decimal? CenaJednostkowa = null, PrzypisanieKosztuDane? Przypisanie = null);

/// <summary>Dane szkicu dokumentu zakupu. Dostawca: <see cref="KontrahentId"/> (migawka) albo jawne <see cref="Dostawca"/>.</summary>
public sealed record DokumentZakupuDane(
    string? NumerObcy,
    DateOnly DataWystawienia,
    DateOnly? DataSprzedazy,
    DateOnly? DataWplywu,
    DateOnly? TerminPlatnosci,
    Guid? KontrahentId,
    StronaFakturyDto? Dostawca,
    IReadOnlyList<PozycjaZakupuDane>? Pozycje,
    string? NumerKsef = null,
    string? Waluta = null,
    decimal? KursReczny = null,
    string? KursUzasadnienie = null,
    string? Uwagi = null,
    IReadOnlyDictionary<string, FieldNode>? PolaWlasne = null,
    KorektaZakupuDane? Korekta = null,
    DowodWewnetrznyDane? DowodWewnetrzny = null,
    string? RodzajZagraniczny = null,
    bool MechanizmPodzielonejPlatnosci = false,
    bool SprzedawcaKasowy = false,
    DateOnly? ZaplaconoDnia = null,
    string? FormaZaplaty = null);

public sealed record PozycjaZakupuDto(
    int Lp, string Opis, string Kategoria, string PoleKpir, string? StawkaVat, decimal Netto, decimal Vat, decimal Brutto, decimal ProcentVat, decimal ProcentKup,
    decimal? VatOdliczony, decimal? KwotaKosztu, decimal? Ilosc, string? Jednostka, decimal? CenaJednostkowa)
{
    /// <summary>Podatek należny w złotych obliczony przez nabywcę (tylko zakup zagraniczny).</summary>
    public decimal? VatNalezny { get; init; }

    /// <summary>Obiekt kosztu (np. pojazd) i proporcja ograniczająca koszt podatkowy.</summary>
    public PrzypisanieKosztu? Przypisanie { get; init; }

    internal static PozycjaZakupuDto Z(PozycjaZakupu p) => new(
        p.Lp, p.Opis, p.KategoriaKod, p.PoleKpir, p.StawkaVat, p.Netto, p.Vat, p.Brutto, p.ProcentVat, p.ProcentKup, p.VatOdliczony, p.KwotaKosztu,
        p.Ilosc, p.Jednostka, p.CenaJednostkowa)
    {
        VatNalezny = p.VatNalezny,
        Przypisanie = p.Przypisanie,
    };
}

/// <summary>Podobny dokument: twardy duplikat blokuje zatwierdzenie, miękki wymaga potwierdzenia.</summary>
public sealed record DuplikatZakupuDto(Guid Id, string NumerObcy, DateOnly DataWystawienia, decimal BruttoRazem, string Status, string Kryterium, bool Twardy);

public sealed record DokumentZakupuDto(
    Guid Id, string TypDokumentu, string Status, string NumerObcy, string? NumerKsef, DateOnly DataWystawienia, DateOnly? DataSprzedazy, DateOnly? DataWplywu,
    DateOnly? TerminPlatnosci, StronaFakturyDto? Dostawca, Guid? KontrahentId, string Waluta, string? Uwagi, IReadOnlyList<PozycjaZakupuDto> Pozycje,
    decimal NettoRazem, decimal VatRazem, decimal BruttoRazem, decimal? VatOdliczony, decimal? KosztRazem, bool NieDuplikat, DateTimeOffset UtworzonoO,
    DateTimeOffset? ZatwierdzonoO, DateTimeOffset? AnulowanoO, string? PowodAnulowania)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    public bool Szkic => Status == nameof(StatusDokumentuZakupu.Szkic);

    public bool MechanizmPodzielonejPlatnosci { get; init; }

    public bool SprzedawcaKasowy { get; init; }

    /// <summary>Dzień zapłaty całości; zatwierdzenie tworzy wtedy także płatność.</summary>
    public DateOnly? ZaplaconoDnia { get; init; }

    public string? FormaZaplaty { get; init; }

    public KursFakturyDto? Kurs { get; init; }

    /// <summary>Zakup zagraniczny: rodzaj z reguły <c>vat.zakupy_zagraniczne</c>, dzień obowiązku, kurs podstawy opodatkowania i podatek należny w złotych.</summary>
    public string? RodzajZagraniczny { get; init; }

    public DateOnly? DzienObowiazkuVat { get; init; }

    public KursFakturyDto? KursVat { get; init; }

    public decimal? VatNalezny { get; init; }

    /// <summary>Koszt w złotych wg pól wzoru księgi.</summary>
    public IReadOnlyDictionary<string, decimal> Koszty { get; init; } = new Dictionary<string, decimal>();

    /// <summary>Dzień ujęcia w kosztach (dla korekty zależy od przyczyny).</summary>
    public DateOnly DataKosztu { get; init; }

    public KorektaZakupuDto? Korekta { get; init; }

    public DowodWewnetrznyDto? DowodWewnetrzny { get; init; }

    /// <summary>Korekty tego dokumentu (bez anulowanych).</summary>
    public IReadOnlyList<KorektaZakupuSkrotDto> Korekty { get; init; } = [];

    public IReadOnlyList<string> Ostrzezenia { get; init; } = [];

    public IReadOnlyList<DuplikatZakupuDto> Duplikaty { get; init; } = [];

    public IReadOnlyDictionary<string, FieldNode>? PolaWlasne { get; init; }

    internal static DokumentZakupuDto Z(DokumentZakupu d) => new(
        d.Id.Value, d.TypDokumentu, d.Status.ToString(), d.NumerObcy, d.NumerKsef, d.DataWystawienia, d.DataSprzedazy, d.DataWplywu, d.TerminPlatnosci,
        StronaFakturyDto.Z(d.Dostawca), d.KontrahentId, d.Waluta, d.Uwagi, [.. d.Pozycje.Select(PozycjaZakupuDto.Z)], d.NettoRazem, d.VatRazem, d.BruttoRazem,
        d.VatOdliczony, d.KosztRazem, d.NieDuplikat, d.UtworzonoO, d.ZatwierdzonoO, d.AnulowanoO, d.PowodAnulowania)
    {
        MechanizmPodzielonejPlatnosci = d.MechanizmPodzielonejPlatnosci,
        SprzedawcaKasowy = d.SprzedawcaKasowy,
        ZaplaconoDnia = d.ZaplaconoDnia,
        FormaZaplaty = d.FormaZaplaty,
        Koszty = d.Koszty,
        DataKosztu = d.DataKosztu,
        Korekta = KorektaZakupuDto.Z(d),
        DowodWewnetrzny = d.DowodWewnetrzny is { } dw ? new(dw.Podstawa, dw.Dane) : null,
        Kurs = KursDto(d.Kurs),
        RodzajZagraniczny = d.RodzajZagraniczny,
        DzienObowiazkuVat = d.DzienObowiazkuVat,
        KursVat = KursDto(d.KursVat),
        VatNalezny = d.VatNalezny,
    };

    private static KursFakturyDto? KursDto(KursFaktury? k) => k is null ? null : new(k.Kurs, k.DataTabeli, k.NumerTabeli, k.Zrodlo, k.Uzasadnienie);
}

public sealed record KryteriaZakupow(
    string? Fraza, StatusDokumentuZakupu? Status, string? TypDokumentu, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit,
    CustomFieldQuery? PolaWlasne = null);

public interface IDokumentZakupuRepository
{
    void Add(DokumentZakupu dokument);

    void Remove(DokumentZakupu dokument);

    Task<DokumentZakupu?> GetAsync(DokumentZakupuId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DokumentZakupu>> SearchAsync(KryteriaZakupow kryteria, CancellationToken cancellationToken);

    /// <summary>Nieanulowane korekty wskazanego dokumentu, od najstarszej.</summary>
    Task<IReadOnlyList<DokumentZakupu>> KorektyAsync(Guid korygowanyId, CancellationToken cancellationToken);

    /// <summary>Nieanulowane dokumenty o tym samym numerze, numerze KSeF albo kwocie brutto — wstępny wybór dla kryteriów duplikatu.</summary>
    Task<IReadOnlyList<DokumentZakupu>> PodobneAsync(DokumentZakupu dokument, CancellationToken cancellationToken);
}

public static class ZakupySupport
{
    public const string TypZasobu = "dokument-zakupu";
    public const string Agregat = "DokumentZakupu";
    public const string KodAnulowany = "kpir.autoksiegowanie_anulowany";
    public static readonly Error NieIstnieje = Error.NotFound("zakup.nie_istnieje", "Dokument zakupu nie istnieje.");

    internal static readonly Error NieznanyTyp = Error.Validation(
        "zakup.typ", "Nieznany typ dokumentu zakupu.", new Dictionary<string, string[]> { ["typ"] = ["Typ spoza rejestru typów dokumentów zakupu."] });

    internal static ITypDokumentuZakupu? Typ(RejestrTypowDokumentow typy, string? kod) =>
        typy.Znajdz(string.IsNullOrWhiteSpace(kod) ? FakturaZakupuTypDokumentu.KodTypu : kod) as ITypDokumentuZakupu;
}

/// <summary>Duplikaty dokumentu wg zarejestrowanych kryteriów (tylko w bieżącej firmie — filtr EF i RLS); twarde przed miękkimi.</summary>
public sealed class WykrywaczDuplikatow(IDokumentZakupuRepository zakupy, IEnumerable<IKryteriumDuplikatu> kryteria)
{
    public async Task<IReadOnlyList<DuplikatZakupuDto>> ZnajdzAsync(DokumentZakupu dokument, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        if (dokument.Status == StatusDokumentuZakupu.Anulowany)
        {
            return [];
        }

        var uporzadkowane = kryteria.OrderByDescending(k => k.Twarde).ToList();
        return [.. (await zakupy.PodobneAsync(dokument, cancellationToken).ConfigureAwait(false))
            .Select(inny => (Inny: inny, Kryterium: uporzadkowane.Find(k => k.Pasuje(dokument, inny))))
            .Where(x => x.Kryterium is not null)
            .Select(x => new DuplikatZakupuDto(
                x.Inny.Id.Value, x.Inny.NumerObcy, x.Inny.DataWystawienia, x.Inny.BruttoRazem, x.Inny.Status.ToString(), x.Kryterium!.Kod, x.Kryterium.Twarde))
            .OrderByDescending(x => x.Twardy).ThenBy(x => x.DataWystawienia).ThenBy(x => x.Id)];
    }
}

/// <summary>Buduje dane domenowe: dostawca z kontrahenta, kategorie z rejestru, prawo do odliczenia ze statusu VAT firmy, kurs z dnia poprzedzającego poniesienie kosztu.</summary>
public sealed class ZakupBudowniczy(
    IFirmaRepository firmy, IKontrahenciQueries kontrahenci, IRuleSetResolver reguly, KursFakturyService kursy, KategorieKosztowRejestr kategorie,
    KorektyZakupow korekty, DowodyWewnetrzne dowodyWewnetrzne, ZakupyZagraniczne zagraniczne, PrzypisaniaKosztow przypisania, IEnumerable<Rozrachunki.FormaPlatnosci> formyZaplaty)
{
    /// <summary>Czy firma w danym dniu jest czynnym podatnikiem VAT; <c>null</c> — brak ustawienia.</summary>
    public async Task<bool?> PrawoDoOdliczeniaAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        (await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.NaDzien(RodzajUstawienia.StatusVat, dzien) is { } u ? u.Wartosc == "CzynnyPodatnik" : null;

    /// <summary>Kurs dnia poprzedzającego poniesienie kosztu, czyli dzień wystawienia dokumentu (art. 11a ust. 2 i art. 22 ust. 6b ustawy o PIT).</summary>
    public Task<Result<KursFaktury>> KursAsync(string waluta, DateOnly dataWystawienia, CancellationToken cancellationToken) =>
        kursy.UstalAsync(waluta, dataWystawienia, null, cancellationToken);

    /// <summary>Kurs podstawy opodatkowania zakupu zagranicznego.</summary>
    internal Task<Result<KursFaktury>> KursVatAsync(string waluta, DateOnly dataWystawienia, DateOnly obowiazek, CancellationToken cancellationToken) =>
        kursy.UstalAsync(waluta, dataWystawienia, obowiazek, cancellationToken);

    /// <summary>Prawo do odliczenia dla dokumentu: korekta podąża za statusem z dnia dokumentu korygowanego.</summary>
    public async Task<bool?> PrawoDoOdliczeniaAsync(DokumentZakupu d, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(d);
        return await PrawoAsync(d.Korekta?.KorygowanaData, FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Procent z obiektu kosztu jest domyślny i zarazem najwyższy dozwolony; niższy wolno wpisać.</summary>
    private static decimal Procent(decimal? podany, decimal? maksymalny, decimal domyslny, string pole, Dictionary<string, string[]> bledy)
    {
        if (maksymalny is { } maks && podany > maks)
        {
            bledy[pole] = [$"Dla tego wydatku najwyżej {maks:0.##}%. Wyczyść pole, żeby program wstawił właściwy procent."];
        }

        return podany ?? maksymalny ?? domyslny;
    }

    private async Task<bool?> PrawoAsync(DateOnly? dzienPierwotny, DateOnly dzien, CancellationToken ct) =>
        (dzienPierwotny is { } p ? await PrawoDoOdliczeniaAsync(p, ct).ConfigureAwait(false) : null) ?? await PrawoDoOdliczeniaAsync(dzien, ct).ConfigureAwait(false);

    public async Task<Result<DaneDokumentuZakupu>> ZbudujAsync(DokumentZakupuDane d, ITypDokumentuZakupu typ, DokumentZakupu? istniejacy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(typ);
        var dzien = FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        var stawki = zestaw.Get(RuleKeys.VatStawki);
        if (stawki.IsFailure)
        {
            return stawki.Error;
        }

        var wszystkie = await kategorie.WszystkieAsync(dzien, ct).ConfigureAwait(false);
        if (wszystkie.IsFailure)
        {
            return wszystkie.Error;
        }

        var bledy = new Dictionary<string, string[]>();
        var (korekta, pierwotny) = await korekty.ZbudujAsync(d.Korekta, typ, d.DataWystawienia, bledy, ct).ConfigureAwait(false);
        var dowod = await dowodyWewnetrzne.ZbudujAsync(d, typ, bledy, ct).ConfigureAwait(false);
        var zagraniczny = ZakupyZagraniczne.Znajdz(zestaw, d.RodzajZagraniczny ?? pierwotny?.RodzajZagraniczny, typ, bledy);
        var odliczenie = await PrawoAsync(korekta?.KorygowanaData, dzien, ct).ConfigureAwait(false);
        var pozycje = new List<DanePozycjiZakupu>();
        var wejsciowe = d.Pozycje ?? [];
        for (var i = 0; i < wejsciowe.Count; i++)
        {
            var p = wejsciowe[i];
            var kategoria = wszystkie.Value.FirstOrDefault(k => string.Equals(k.Kod, p.Kategoria?.Trim(), StringComparison.OrdinalIgnoreCase));
            if (kategoria is null || !(kategoria.Aktywna || istniejacy?.Pozycje.Any(x => x.KategoriaKod == kategoria.Kod) == true))
            {
                bledy[$"pozycje[{i}].kategoria"] = ["Wybierz aktywną kategorię kosztu."];
                continue;
            }

            // Korekta bez podanych procentów dziedziczy je z dokumentu pierwotnego, żeby odwrócić dokładnie to, co było odliczone.
            var (wzorcowa, przypisanie) = await przypisania.ZbudujAsync(p.Przypisanie, kategoria.Kod, pierwotny, korekta?.KorygowanaData ?? dzien, i, bledy, ct).ConfigureAwait(false);
            var stawka = Faktura.NormalizujStawke(p.StawkaVat) ?? (zagraniczny is null ? null : wzorcowa?.StawkaVat);
            if (stawka is not null && !stawki.Value.Any(s => string.Equals(s, stawka, StringComparison.OrdinalIgnoreCase)))
            {
                bledy[$"pozycje[{i}].stawkaVat"] = [$"Dozwolone klucze: {string.Join(", ", stawki.Value)}."];
                continue;
            }

            var vat = p.Vat ?? (zagraniczny is null && stawka is not null && Faktura.ProcentStawki(stawka) is { } procent
                ? decimal.Round(p.Netto * procent / 100m, 2, MidpointRounding.AwayFromZero) : 0m);
            if (vat != 0m && !typ.CzyZVat)
            {
                bledy[$"pozycje[{i}].vat"] = ["Ten rodzaj dokumentu nie wykazuje podatku VAT."];
            }

            pozycje.Add(new DanePozycjiZakupu(
                p.Opis, kategoria.Kod, wzorcowa?.PoleKpir ?? kategoria.PoleKpir, stawka, p.Netto, vat,
                odliczenie == false ? 0m : Procent(p.ProcentVat, przypisanie?.ProcentVat, wzorcowa?.ProcentVat ?? kategoria.ProcentVat, $"pozycje[{i}].procentVat", bledy),
                Procent(p.ProcentKup, przypisanie?.ProcentKup, wzorcowa?.ProcentKup ?? kategoria.ProcentKup, $"pozycje[{i}].procentKup", bledy),
                p.Ilosc, p.Jednostka, p.CenaJednostkowa, przypisanie?.Przypisanie));
        }

        var dostawca = pierwotny?.Dostawca ?? d.Dostawca?.DoDomeny();
        var kontrahentId = pierwotny is null ? d.KontrahentId : pierwotny.KontrahentId;
        if (pierwotny is null && d.KontrahentId is { } kid)
        {
            if (await kontrahenci.MigawkaAsync(kid, ct).ConfigureAwait(false) is not { } k)
            {
                bledy["kontrahentId"] = ["Kontrahent nie istnieje."];
            }
            else if (FakturySupport.Nabywca(k) is not { } migawka)
            {
                // Karta bez adresu: wystarczą dane tego samego dostawcy z faktury (np. z pliku KSeF) albo już zapisane w szkicu.
                dostawca ??= istniejacy?.KontrahentId == kid ? istniejacy.Dostawca : null;
                if (dostawca is null || DokumentZakupu.NormalizujNip(dostawca.Nip) is not { } nip || nip != DokumentZakupu.NormalizujNip(k.Identyfikator))
                {
                    bledy["kontrahentId"] = ["Kontrahent nie ma adresu — uzupełnij dane kontrahenta."];
                }
            }
            else
            {
                dostawca = migawka;
            }
        }

        var waluta = pierwotny?.Waluta ?? (string.IsNullOrWhiteSpace(d.Waluta) ? Faktura.WalutaKrajowa : d.Waluta.Trim().ToUpperInvariant());
        var kurs = pierwotny?.Kurs;
        if (d.KursReczny is { } reczny)
        {
            kurs = new KursFaktury(reczny, null, null, KursFaktury.ZrodloReczne, d.KursUzasadnienie?.Trim());
        }
        else if (waluta != Faktura.WalutaKrajowa && kurs is null)
        {
            var ustalony = await KursAsync(waluta, korekta?.KorygowanaData ?? d.DataWystawienia, ct).ConfigureAwait(false);
            if (ustalony.IsFailure && ustalony.Error.Type == ErrorType.Validation)
            {
                bledy["waluta"] = ["Kod waluty to 3 litery (ISO 4217)."];
            }

            kurs = ustalony.IsSuccess ? ustalony.Value : null;
        }

        var zaplacono = Zaplacono(d, typ, bledy);
        SamoobliczenieVat? samoobliczenie = null;
        if (zagraniczny is not null)
        {
            samoobliczenie = await zagraniczne.SamoobliczenieAsync(zagraniczny, d, korekta, waluta, kurs, pierwotny, ct).ConfigureAwait(false);
        }

        return bledy.Count > 0
            ? Error.Validation("zakup.niepoprawny", "Dane dokumentu zakupu są niepoprawne.", bledy)
            : new DaneDokumentuZakupu(
                d.NumerObcy, d.DataWystawienia, d.DataSprzedazy, d.DataWplywu, d.TerminPlatnosci, dostawca, kontrahentId, pozycje, waluta, kurs, d.NumerKsef, d.Uwagi,
                korekta, dowod, pierwotny?.Id.Value, samoobliczenie, d.MechanizmPodzielonejPlatnosci,
                d.SprzedawcaKasowy && samoobliczenie is null, zaplacono, d.FormaZaplaty);
    }

    /// <summary>Dzień zapłaty z formularza; korekta i dowód wewnętrzny nie tworzą własnego zobowiązania, więc nie mają czego opłacić.</summary>
    private DateOnly? Zaplacono(DokumentZakupuDane d, ITypDokumentuZakupu typ, Dictionary<string, string[]> bledy)
    {
        if (typ.CzyKorekta || typ.CzyDowodWewnetrzny || d.ZaplaconoDnia is not { } dzien)
        {
            return null;
        }

        if (dzien > kategorie.Dzis)
        {
            bledy["zaplaconoDnia"] = ["Dzień zapłaty nie może być w przyszłości."];
        }

        if (!string.IsNullOrWhiteSpace(d.FormaZaplaty) && !formyZaplaty.Any(f => f.DoWyboru && f.Kod == d.FormaZaplaty))
        {
            bledy["formaZaplaty"] = ["Nieznana forma płatności."];
        }

        return dzien;
    }
}

/// <summary>Odczyt dokumentu z duplikatami, ostrzeżeniami i polami własnymi.</summary>
public sealed class ZakupOdczyt(
    ICustomFieldsService poleWlasne, WykrywaczDuplikatow duplikaty, ZakupBudowniczy budowniczy, IRuleSetResolver reguly, RejestrTypowDokumentow typy,
    KategorieKosztowRejestr kategorie, IDokumentZakupuRepository zakupy, PrzypisaniaKosztow przypisania,
    Kontrahenci.Weryfikacje.OstrzezeniaKontrahenta weryfikacje, Vat.Ue.OstrzezeniaRejestracjiUe rejestracja)
{
    /// <summary>Dopuszczalna różnica groszowa między podatkiem z dokumentu a wyliczonym ze stawki.</summary>
    private const decimal TolerancjaVat = 0.02m;

    public async Task<DokumentZakupuDto> DtoAsync(DokumentZakupu d, bool zPolamiWlasnymi, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(d);
        var ostrzezenia = new List<string>();
        if (d.Status == StatusDokumentuZakupu.Szkic)
        {
            var dzien = FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
            var prawo = await budowniczy.PrawoDoOdliczeniaAsync(d, cancellationToken).ConfigureAwait(false);
            var zagraniczny = d.RodzajZagraniczny is not null;
            if (zagraniczny && prawo == false)
            {
                ostrzezenia.Add("zakup.ostrzezenie.vat_9m");
            }

            if (zagraniczny && ZakupyZagraniczne.Rodzaje(await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.Kod == d.RodzajZagraniczny)
                is { WymagaNumeruVatUe: true } rodzaj)
            {
                if (d.Dostawca is not null && !rodzaj.NumerWlasciwy(d.Dostawca.Nip))
                {
                    ostrzezenia.Add("zakup.ostrzezenie.vat_ue_dostawcy");
                }

                if (await rejestracja.NiezarejestrowanaAsync(dzien, cancellationToken).ConfigureAwait(false))
                {
                    ostrzezenia.Add(Vat.Ue.OstrzezeniaRejestracjiUe.Zakup);
                }
            }

            if (d.VatRazem != 0m || zagraniczny)
            {
                switch (prawo)
                {
                    case null:
                        ostrzezenia.Add("zakup.ostrzezenie.brak_statusu_vat");
                        break;
                    case false when zagraniczny:
                        break;
                    case false:
                        ostrzezenia.Add("zakup.ostrzezenie.brak_prawa_do_odliczenia");
                        break;
                }
            }

            // Zapisane kwoty i procenty nie zmieniają się same po zmianie kategorii, stawki albo netto — wskazujemy rozbieżność.
            var wgKodu = (await kategorie.WszystkieAsync(dzien, cancellationToken).ConfigureAwait(false)) is { IsSuccess: true } w
                ? w.Value.ToDictionary(k => k.Kod, StringComparer.Ordinal) : [];
            if (d.Korekta is null && d.Pozycje.Any(p => p.Przypisanie is null && wgKodu.TryGetValue(p.KategoriaKod, out var k)
                && (p.ProcentKup != k.ProcentKup || (p.Vat > 0m && prawo != false && p.ProcentVat != k.ProcentVat))))
            {
                ostrzezenia.Add("zakup.ostrzezenie.procent_inny_niz_kategoria");
            }

            if (!zagraniczny && d.Waluta == Faktura.WalutaKrajowa && d.Pozycje.Any(p => p.StawkaVat is not null && Faktura.ProcentStawki(p.StawkaVat) is { } stawka
                && Math.Abs(p.Vat - (p.Netto * stawka / 100m)) > TolerancjaVat))
            {
                ostrzezenia.Add("zakup.ostrzezenie.vat_inny_niz_stawka");
            }

            ostrzezenia.AddRange((await przypisania.SprawdzAsync(d, dzien, cancellationToken).ConfigureAwait(false)).Ostrzezenia);
            if (d.KosztRazem is null)
            {
                ostrzezenia.Add("faktura.ostrzezenie.brak_kursu");
            }

            if (ZakupySupport.Typ(typy, d.TypDokumentu) is { CzyFakturaUproszczona: true }
                && (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(ZakupRuleKeys.Zasady) is { IsSuccess: true } zasady)
            {
                if (d.BruttoRazem > zasady.Value.ProgFakturyUproszczonej)
                {
                    ostrzezenia.Add("zakup.ostrzezenie.paragon_powyzej_progu");
                }

                if (d.DataWystawienia > zasady.Value.ParagonJakoFakturaDo)
                {
                    ostrzezenia.Add("zakup.ostrzezenie.paragon_po_terminie");
                }
            }
        }

        if (d.Korekta is null)
        {
            ostrzezenia.AddRange(await weryfikacje.ZakupuAsync(d, cancellationToken).ConfigureAwait(false));
        }

        IReadOnlyList<DokumentZakupu> korekty = d.Korekta is null && d.Status != StatusDokumentuZakupu.Szkic
            ? await zakupy.KorektyAsync(d.Id.Value, cancellationToken).ConfigureAwait(false) : [];
        return DokumentZakupuDto.Z(d) with
        {
            Korekty = [.. korekty.Select(k => new KorektaZakupuSkrotDto(k.Id.Value, k.NumerObcy, k.DataWystawienia, k.Status.ToString(), k.BruttoRazem))],
            Ostrzezenia = ostrzezenia,
            Duplikaty = await duplikaty.ZnajdzAsync(d, cancellationToken).ConfigureAwait(false),
            PolaWlasne = zPolamiWlasnymi ? await poleWlasne.ReadAsync(ZakupPolaWlasne.EntityType, d, d.Id.Value, true, cancellationToken).ConfigureAwait(false) : null,
        };
    }
}

// ---------- Zapytania ----------

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record SzukajZakupow(
    string? Fraza, string? Status, string? Typ, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string? Sort, int? Limit, string? Kursor,
    IReadOnlyDictionary<string, string>? PolaWlasne = null)
    : IQuery<CursorPage<DokumentZakupuDto>>, ITenantScoped;

public sealed class SzukajZakupowValidator : AbstractValidator<SzukajZakupow>
{
    public SzukajZakupowValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusDokumentuZakupu>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Status))
            .WithMessage("Status: Szkic, Zatwierdzony lub Anulowany.");
        RuleFor(x => x.Typ).MaximumLength(16);
        RuleFor(x => x).Must(x => x.Od is null || x.Do is null || x.Od <= x.Do).WithName("dataOd").WithMessage("Data od nie może być późniejsza niż data do.");
    }
}

internal sealed class SzukajZakupowHandler(IDokumentZakupuRepository zakupy, ICursorCodec cursors, ICustomFieldsService poleWlasne)
    : IRequestHandler<SzukajZakupow, Result<CursorPage<DokumentZakupuDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataWystawienia", "numerObcy", "brutto", "utworzono"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<DokumentZakupuDto>>> Handle(SzukajZakupow request, CancellationToken cancellationToken)
    {
        var sort = SortSpec.Parse(request.Sort, Dozwolone, new SortField("dataWystawienia", true));
        if (sort.IsFailure)
        {
            return sort.Error;
        }

        var pole = sort.Value.Fields[0];
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null)
        {
            var parts = cursors.Decode(page.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        var filtry = await poleWlasne.ParseFiltersAsync(ZakupPolaWlasne.EntityType, request.PolaWlasne, cancellationToken).ConfigureAwait(false);
        if (filtry.IsFailure)
        {
            return filtry.Error;
        }

        StatusDokumentuZakupu? status = Enum.TryParse<StatusDokumentuZakupu>(request.Status, true, out var s) ? s : null;
        var wiersze = await zakupy.SearchAsync(
            new KryteriaZakupow(
                request.Fraza?.Trim(), status, request.Typ?.Trim().ToUpperInvariant(), request.Od, request.Do, request.KontrahentId, pole.Name, pole.Descending, przesuniecie,
                page.Limit, filtry.Value),
            cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode($"{pole.Name}:{pole.Descending}|{przesuniecie + page.Limit}") : null;
        var dtos = new List<DokumentZakupuDto>();
        foreach (var d in wiersze.Take(page.Limit))
        {
            dtos.Add(DokumentZakupuDto.Z(d) with { PolaWlasne = await poleWlasne.ReadAsync(ZakupPolaWlasne.EntityType, d, d.Id.Value, false, cancellationToken).ConfigureAwait(false) });
        }

        return new CursorPage<DokumentZakupuDto>(dtos, next);
    }
}

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record PobierzZakup(Guid Id) : IQuery<DokumentZakupuDto>, ITenantScoped;

internal sealed class PobierzZakupHandler(IDokumentZakupuRepository zakupy, ZakupOdczyt odczyt) : IRequestHandler<PobierzZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(PobierzZakup request, CancellationToken cancellationToken) =>
        await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is { } d
            ? await odczyt.DtoAsync(d, true, cancellationToken).ConfigureAwait(false)
            : ZakupySupport.NieIstnieje;
}

[RequiresPermission("zakupy.odczyt")]
public sealed record HistoriaZakupu(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaZakupuHandler(IDokumentZakupuRepository zakupy, IAuditLog audit) : IRequestHandler<HistoriaZakupu, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaZakupu request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return ZakupySupport.NieIstnieje;
        }

        return Result<IReadOnlyList<AuditEntryDto>>.Success(await audit.QueryAsync(
            new AuditQuery(null, null, null, null, ZakupySupport.TypZasobu, request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Podgląd wyliczeń (VAT do odliczenia, koszt, duplikaty) bez zapisu.</summary>
[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record PrzeliczZakup(DokumentZakupuDane Dane, Guid? Id = null, string? Typ = null) : IQuery<DokumentZakupuDto>, ITenantScoped;

public sealed class PrzeliczZakupValidator : AbstractValidator<PrzeliczZakup>
{
    public PrzeliczZakupValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new DokumentZakupuDaneValidator());
        RuleFor(x => x.Typ).MaximumLength(16);
    }
}

internal sealed class PrzeliczZakupHandler(
    IDokumentZakupuRepository zakupy, ZakupBudowniczy budowniczy, ZakupOdczyt odczyt, ITenantContext tenant, TimeProvider time, IIdGenerator ids, RejestrTypowDokumentow typy)
    : IRequestHandler<PrzeliczZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(PrzeliczZakup request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        DokumentZakupu? istniejacy = null;
        if (request.Id is { } id && (istniejacy = await zakupy.GetAsync(new DokumentZakupuId(id), cancellationToken).ConfigureAwait(false)) is null)
        {
            return ZakupySupport.NieIstnieje;
        }

        if (ZakupySupport.Typ(typy, istniejacy?.TypDokumentu ?? request.Typ) is not { } typ)
        {
            return ZakupySupport.NieznanyTyp;
        }

        var dane = await budowniczy.ZbudujAsync(request.Dane, typ, istniejacy, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        // Podgląd ma identyfikator istniejącego dokumentu, żeby nie był własnym duplikatem.
        var podglad = DokumentZakupu.Utworz(istniejacy?.Id ?? new DokumentZakupuId(ids.NewId()), tenantId, typ.Kod, dane.Value, time.GetUtcNow());
        return podglad.IsFailure ? podglad.Error : await odczyt.DtoAsync(podglad.Value, false, cancellationToken).ConfigureAwait(false);
    }
}

// ---------- Komendy ----------

public sealed class DokumentZakupuDaneValidator : AbstractValidator<DokumentZakupuDane>
{
    public DokumentZakupuDaneValidator()
    {
        // Wymagalność numeru i znak kwot zależą od rodzaju dokumentu (dowód wewnętrzny, korekta) — sprawdza je domena.
        RuleFor(x => x.NumerObcy).MaximumLength(DokumentZakupu.MaksymalnaDlugoscNumeru);
        RuleFor(x => x.NumerKsef).MaximumLength(DokumentZakupu.MaksymalnaDlugoscNumeruKsef);
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= DokumentZakupu.MaksymalnaLiczbaPozycji);
        RuleForEach(x => x.Pozycje).ChildRules(p =>
        {
            p.RuleFor(x => x.Opis).NotEmpty().MaximumLength(DokumentZakupu.MaksymalnaDlugoscOpisu);
            p.RuleFor(x => x.Kategoria).NotEmpty().MaximumLength(KategoriaKosztu.MaksymalnaDlugoscKodu);
            p.RuleFor(x => x.StawkaVat).MaximumLength(Faktura.MaksymalnaDlugoscStawki);
            p.RuleFor(x => x.Netto).InclusiveBetween(-Faktura.MaksymalnaKwota, Faktura.MaksymalnaKwota);
            p.RuleFor(x => x.Vat).InclusiveBetween(-Faktura.MaksymalnaKwota, Faktura.MaksymalnaKwota).When(x => x.Vat is not null);
            p.RuleFor(x => x.ProcentVat).InclusiveBetween(0, 100).When(x => x.ProcentVat is not null);
            p.RuleFor(x => x.ProcentKup).InclusiveBetween(0, 100).When(x => x.ProcentKup is not null);
            p.RuleFor(x => x.Przypisanie!.Wydatek).MaximumLength(PrzypisanieKosztu.MaksymalnaDlugoscWydatku).When(x => x.Przypisanie is not null);
        });
        RuleFor(x => x.Waluta).MaximumLength(3);
        RuleFor(x => x.KursReczny).GreaterThan(0).LessThanOrEqualTo(KursFaktury.MaksymalnyKurs).When(x => x.KursReczny is not null);
        RuleFor(x => x.KursUzasadnienie).MaximumLength(KursFaktury.MaksymalnaDlugoscUzasadnienia);
        RuleFor(x => x.Uwagi).MaximumLength(Faktura.MaksymalnaDlugoscUwag);
        RuleFor(x => x.Dostawca!.Nazwa).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscNazwy).When(x => x.Dostawca is not null);
        RuleFor(x => x.Dostawca!.KodKraju).NotEmpty().Length(2).When(x => x.Dostawca is not null);
        RuleFor(x => x.Dostawca!.AdresL1).NotEmpty().MaximumLength(Faktura.MaksymalnaDlugoscAdresu).When(x => x.Dostawca is not null);
        RuleFor(x => x.Dostawca!.AdresL2).MaximumLength(Faktura.MaksymalnaDlugoscAdresu).When(x => x.Dostawca is not null);
        RuleFor(x => x.Dostawca!.Nip).MaximumLength(DokumentZakupu.MaksymalnaDlugoscNip).When(x => x.Dostawca is not null);
    }
}

[RequiresPermission("zakupy.edycja")]
[AllowApiKey]
public sealed record UtworzZakup(DokumentZakupuDane Dane, string? Typ = null) : ICommand<DokumentZakupuDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzZakupValidator : AbstractValidator<UtworzZakup>
{
    public UtworzZakupValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new DokumentZakupuDaneValidator());
        RuleFor(x => x.Typ).MaximumLength(16);
    }
}

internal sealed class UtworzZakupHandler(
    IDokumentZakupuRepository zakupy, ZakupBudowniczy budowniczy, ZakupOdczyt odczyt, ITenantContext tenant, TimeProvider time, IIdGenerator ids, RejestrTypowDokumentow typy,
    ICustomFieldsService poleWlasne)
    : IRequestHandler<UtworzZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(UtworzZakup request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (ZakupySupport.Typ(typy, request.Typ) is not { } typ)
        {
            return ZakupySupport.NieznanyTyp;
        }

        var dane = await budowniczy.ZbudujAsync(request.Dane, typ, null, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var nowy = DokumentZakupu.Utworz(new DokumentZakupuId(ids.NewId()), tenantId, typ.Kod, dane.Value, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        zakupy.Add(nowy.Value);
        var pola = await poleWlasne.ApplyAsync(ZakupPolaWlasne.EntityType, nowy.Value, nowy.Value.Id.Value, request.Dane.PolaWlasne, true, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await odczyt.DtoAsync(nowy.Value, true, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("zakupy.edycja")]
[AllowApiKey]
public sealed record ZmienZakup(Guid Id, DokumentZakupuDane Dane) : ICommand<DokumentZakupuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienZakupValidator : AbstractValidator<ZmienZakup>
{
    public ZmienZakupValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DokumentZakupuDaneValidator());
}

internal sealed class ZmienZakupHandler(
    IDokumentZakupuRepository zakupy, ZakupBudowniczy budowniczy, ZakupOdczyt odczyt, RejestrTypowDokumentow typy, ICustomFieldsService poleWlasne)
    : IRequestHandler<ZmienZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(ZmienZakup request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return ZakupySupport.NieIstnieje;
        }

        if (ZakupySupport.Typ(typy, d.TypDokumentu) is not { } typ)
        {
            return ZakupySupport.NieznanyTyp;
        }

        var dane = await budowniczy.ZbudujAsync(request.Dane, typ, d, cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var wynik = d.Zmien(dane.Value);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var pola = await poleWlasne.ApplyAsync(ZakupPolaWlasne.EntityType, d, d.Id.Value, request.Dane.PolaWlasne, false, cancellationToken).ConfigureAwait(false);
        return pola.IsFailure ? pola.Error : await odczyt.DtoAsync(d, true, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Potwierdzenie „to nie duplikat” dla miękkich kryteriów; zmiana dokumentu kasuje potwierdzenie.</summary>
[RequiresPermission("zakupy.edycja")]
[AllowApiKey]
public sealed record OznaczNieDuplikat(Guid Id) : ICommand<DokumentZakupuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class OznaczNieDuplikatHandler(IDokumentZakupuRepository zakupy, ZakupOdczyt odczyt) : IRequestHandler<OznaczNieDuplikat, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(OznaczNieDuplikat request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return ZakupySupport.NieIstnieje;
        }

        var wynik = d.PotwierdzNieDuplikat();
        return wynik.IsFailure ? wynik.Error : await odczyt.DtoAsync(d, true, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zatwierdzenie: kontrola duplikatów, progu paragonu i statusu VAT, zamrożenie treści; księgowanie do bufora KPiR wykonuje konsument zdarzenia.</summary>
[RequiresPermission("zakupy.zatwierdz")]
[AllowApiKey]
public sealed record ZatwierdzZakup(Guid Id) : ICommand<DokumentZakupuDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZatwierdzZakupHandler(
    IDokumentZakupuRepository zakupy, ZakupBudowniczy budowniczy, ZakupOdczyt odczyt, WykrywaczDuplikatow duplikaty, IRuleSetResolver reguly, RejestrTypowDokumentow typy, TimeProvider time,
    INumeracjaService numeracja, PrzypisaniaKosztow przypisania)
    : IRequestHandler<ZatwierdzZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(ZatwierdzZakup request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return ZakupySupport.NieIstnieje;
        }

        if (d.Status == StatusDokumentuZakupu.Szkic)
        {
            var kontrola = await SprawdzAsync(d, cancellationToken).ConfigureAwait(false);
            if (kontrola.IsFailure)
            {
                return kontrola.Error;
            }
        }

        string? numer = null;
        if (d is { Status: StatusDokumentuZakupu.Szkic, DowodWewnetrzny: not null })
        {
            // Błąd zatwierdzenia wycofuje transakcję razem z numerem, więc seria nie ma luk.
            var nadany = await numeracja.NadajNumerAsync(d.TypDokumentu, d.DataWystawienia, cancellationToken).ConfigureAwait(false);
            if (nadany.IsFailure)
            {
                return nadany.Error;
            }

            numer = nadany.Value;
        }

        var wynik = d.Zatwierdz(time.GetUtcNow(), numer);
        return wynik.IsFailure ? wynik.Error : await odczyt.DtoAsync(d, true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> SprawdzAsync(DokumentZakupu d, CancellationToken ct)
    {
        var dzien = FakturySupport.DzienRegul(d.DataWystawienia, d.DataSprzedazy);
        if (d.KorygowanyId is { } korygowany
            && await zakupy.GetAsync(new DokumentZakupuId(korygowany), ct).ConfigureAwait(false) is not { Status: StatusDokumentuZakupu.Zatwierdzony })
        {
            return KorektyZakupow.PierwotnyNiezatwierdzony;
        }

        // Korekta dokumentu z programu ma kurs dokumentu pierwotnego — nie ustalamy go od nowa.
        if (d.Waluta != Faktura.WalutaKrajowa && d.Kurs is not { CzyReczny: true } && !(d.KorygowanyId is not null && d.Kurs is not null))
        {
            var kurs = await budowniczy.KursAsync(d.Waluta, d.Korekta?.KorygowanaData ?? d.DataWystawienia, ct).ConfigureAwait(false);
            if (kurs.IsFailure)
            {
                return kurs.Error;
            }

            Result<KursFaktury>? kursVat = d.DzienObowiazkuVat is { } obowiazek ? await budowniczy.KursVatAsync(d.Waluta, d.Korekta?.KorygowanaData ?? d.DataWystawienia, obowiazek, ct).ConfigureAwait(false) : (Result<KursFaktury>?)null;
            if (kursVat is { IsFailure: true } bladKursu)
            {
                return bladKursu.Error;
            }

            d.UstalKurs(kurs.Value, kursVat?.Value);
        }

        if (d.VatRazem != 0m || d.RodzajZagraniczny is not null)
        {
            var prawo = await budowniczy.PrawoDoOdliczeniaAsync(d, ct).ConfigureAwait(false);
            if (prawo is null)
            {
                return Error.BusinessRule("zakup.brak_statusu_vat", "Ustaw status VAT firmy — od niego zależy, czy podatek jest odliczany, czy zwiększa koszt.");
            }

            if (prawo == false && d.VatOdliczony != 0m)
            {
                return Error.BusinessRule("zakup.status_vat_zmieniony", "Status VAT firmy zmienił się po zapisaniu szkicu — zapisz dokument ponownie, żeby przeliczyć koszt.");
            }
        }

        var aktualne = await przypisania.SprawdzAsync(d, dzien, ct).ConfigureAwait(false);
        if (aktualne.Wynik.IsFailure)
        {
            return aktualne.Wynik;
        }

        if (ZakupySupport.Typ(typy, d.TypDokumentu) is { CzyFakturaUproszczona: true })
        {
            var zasady = (await reguly.ForAsync(dzien, ct).ConfigureAwait(false)).Get(ZakupRuleKeys.Zasady);
            if (zasady.IsFailure)
            {
                return zasady.Error;
            }

            if (d.BruttoRazem > zasady.Value.ProgFakturyUproszczonej)
            {
                return Error.BusinessRule("zakup.paragon_powyzej_progu", "Paragon z NIP powyżej progu nie jest fakturą — poproś sprzedawcę o fakturę.");
            }
        }

        var podobne = await duplikaty.ZnajdzAsync(d, ct).ConfigureAwait(false);
        if (podobne.FirstOrDefault(x => x.Twardy) is { } duplikat)
        {
            return Error.Conflict("zakup.duplikat", $"Ten dokument jest już wprowadzony (id: {duplikat.Id}).");
        }

        return podobne.Count > 0 && !d.NieDuplikat
            ? Error.BusinessRule("zakup.mozliwy_duplikat", "Podobny dokument już istnieje — sprawdź go i potwierdź, że to nie duplikat.")
            : Result.Success();
    }
}

/// <summary>
/// Anulowanie zatwierdzonego dokumentu: zapis roboczy w buforze KPiR jest usuwany, a zaksięgowany trzeba najpierw wystornować w księdze
/// (księga jest append-only).
/// </summary>
[RequiresPermission("zakupy.zatwierdz")]
[AllowApiKey]
public sealed record AnulujZakup(Guid Id, string? Powod) : ICommand<DokumentZakupuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class AnulujZakupValidator : AbstractValidator<AnulujZakup>
{
    public AnulujZakupValidator() => RuleFor(x => x.Powod).NotEmpty().MaximumLength(DokumentZakupu.MaksymalnaDlugoscPowodu);
}

internal sealed class AnulujZakupHandler(
    IDokumentZakupuRepository zakupy, ZakupOdczyt odczyt, IAutoksiegowanieRepository autoksiegowanie, IWpisKpirRepository wpisy, TimeProvider time)
    : IRequestHandler<AnulujZakup, Result<DokumentZakupuDto>>
{
    public async Task<Result<DokumentZakupuDto>> Handle(AnulujZakup request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return ZakupySupport.NieIstnieje;
        }

        if ((await zakupy.KorektyAsync(d.Id.Value, cancellationToken).ConfigureAwait(false)).Any(k => k.Status == StatusDokumentuZakupu.Zatwierdzony))
        {
            return Error.BusinessRule("zakup.ma_korekty", "Dokument ma zatwierdzone korekty — najpierw anuluj korekty.");
        }

        var teraz = time.GetUtcNow();
        var wynik = d.Anuluj(request.Powod, teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (await autoksiegowanie.ZnajdzAsync(
            d.Id.Value, d.Korekta is null ? DokumentZakupuPostingRule.KodReguly : KorektaZakupuPostingRule.KodRegulyKorektyZakupu, cancellationToken).ConfigureAwait(false) is { } rekord)
        {
            if (rekord.WpisId is { } wpisId && await wpisy.GetAsync(new WpisKpirId(wpisId), cancellationToken).ConfigureAwait(false) is { } wpis)
            {
                if (wpis.Status == StatusWpisuKpir.Roboczy)
                {
                    wpisy.Remove(wpis);
                }
                else if (await wpisy.StornoDlaAsync(wpisId, cancellationToken).ConfigureAwait(false) is null)
                {
                    return Error.BusinessRule("zakup.zaksiegowany", "Dokument jest zaksięgowany w KPiR — najpierw wystornuj zapis w księdze.");
                }
            }

            rekord.Pomin(ZakupySupport.KodAnulowany, teraz);
        }

        return await odczyt.DtoAsync(d, true, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("zakupy.edycja")]
[AllowApiKey]
public sealed record UsunSzkicZakupu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => ZakupySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSzkicZakupuHandler(IDokumentZakupuRepository zakupy, IZalacznikRepository zalaczniki) : IRequestHandler<UsunSzkicZakupu, Result>
{
    public async Task<Result> Handle(UsunSzkicZakupu request, CancellationToken cancellationToken)
    {
        if (await zakupy.GetAsync(new DokumentZakupuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } d)
        {
            return ZakupySupport.NieIstnieje;
        }

        var bezPlikow = await zalaczniki.SprawdzUsuniecieAsync(ZakupySupport.TypZasobu, request.Id, cancellationToken).ConfigureAwait(false);
        if (bezPlikow.IsFailure)
        {
            return bezPlikow;
        }

        var wynik = d.OznaczUsuniecieSzkicu();
        if (wynik.IsSuccess)
        {
            zakupy.Remove(d);
        }

        return wynik;
    }
}

// ---------- Akcje, uprawnienia, nawigacja ----------

internal sealed class ZakupActionProvider : IActionProvider<DokumentZakupuDto>
{
    public IEnumerable<ActionDefinition> GetActions(DokumentZakupuDto d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var baza = $"/api/v1/zakupy/{d.Id}";
        var nieSzkic = d.Szkic ? null : "Dokument nie jest szkicem.";
        yield return new ActionDefinition(new ResourceAction("edytuj", "Edytuj", "PUT", baza), "zakupy.edycja", nieSzkic);
        if (d.Szkic && !d.NieDuplikat && d.Duplikaty.Count > 0 && !d.Duplikaty.Any(x => x.Twardy))
        {
            yield return new ActionDefinition(new ResourceAction("nie_duplikat", "To nie duplikat", "POST", $"{baza}/nie-duplikat"), "zakupy.edycja");
        }

        yield return new ActionDefinition(new ResourceAction("zatwierdz", "Zatwierdź", "POST", $"{baza}/zatwierdz"), "zakupy.zatwierdz", nieSzkic);
        yield return new ActionDefinition(new ResourceAction("usun", "Usuń szkic", "DELETE", baza), "zakupy.edycja", nieSzkic);
        if (d is { Korekta: null, DowodWewnetrzny: null } && d.Status == nameof(StatusDokumentuZakupu.Zatwierdzony))
        {
            yield return new ActionDefinition(new ResourceAction("koryguj", "Wprowadź korektę", "POST", $"/api/v1/zakupy?typ={KorektaZakupuTypDokumentu.KodTypu}"), "zakupy.edycja");
        }

        yield return new ActionDefinition(
            new ResourceAction("anuluj", "Anuluj dokument", "POST", $"{baza}/anuluj"), "zakupy.zatwierdz",
            d.Status == nameof(StatusDokumentuZakupu.Zatwierdzony) ? null : "Anulować można tylko zatwierdzony dokument.");
    }
}

internal sealed class ZakupActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        ZakupySupport.TypZasobu, "Dokument zakupu", typeof(DokumentZakupuDto), r => ((DokumentZakupuDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "zakupy.edycja"),
            new ActionDescriptor("nie_duplikat", "To nie duplikat", "zakupy.edycja"),
            new ActionDescriptor("zatwierdz", "Zatwierdź", "zakupy.zatwierdz"),
            new ActionDescriptor("usun", "Usuń szkic", "zakupy.edycja"),
            new ActionDescriptor("koryguj", "Wprowadź korektę", "zakupy.edycja"),
            new ActionDescriptor("anuluj", "Anuluj dokument", "zakupy.zatwierdz"),
        ]);
}

internal sealed class ZakupyPermissionProvider : IPermissionProvider
{
    public string Modul => "Zakupy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("zakupy", "odczyt", "Podgląd dokumentów zakupu i kategorii kosztów"),
        new("zakupy", "edycja", "Wprowadzanie i edycja szkiców dokumentów zakupu"),
        new("zakupy", "zatwierdz", "Zatwierdzanie i anulowanie dokumentów zakupu"),
        new("kategorie-kosztow", "zarzadzaj", "Zarządzanie kategoriami kosztów firmy"),
    ];
}

internal sealed class ZakupyNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("zakupy", "Dokumenty zakupu", "/zakupy", "shopping_cart", "zakupy.odczyt", 6, "Dokumenty"),
        new("kategorie-kosztow", "Kategorie kosztów", "/kategorie-kosztow", "category", "zakupy.odczyt", 7, "Dokumenty"),
    ];
}
