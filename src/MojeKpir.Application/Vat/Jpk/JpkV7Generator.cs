using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

/// <summary>Części pliku JPK_V7: pierwotny zawiera obie; korekta może objąć tylko tę, która się zmieniła (broszura, rozdział o korektach).</summary>
public static class CzesciJpkV7
{
    public const string Calosc = "calosc";
    public const string Ewidencja = "ewidencja";
    public const string Deklaracja = "deklaracja";

    public static readonly IReadOnlyList<string> Wszystkie = [Calosc, Ewidencja, Deklaracja];
}

/// <summary>
/// Wspólny generator JPK_V7M i JPK_V7K (ADR-079). Deklaracja powstaje z zatwierdzonego rozliczenia VAT, a ewidencja z zapisów jednego miesiąca;
/// przy rozliczeniu kwartalnym deklaracja jest tylko w pliku za ostatni miesiąc kwartału, a dwa pierwsze miesiące to sama ewidencja.
/// </summary>
internal abstract class JpkV7Generator(
    RodzajOkresu rozliczanie, IRuleSetResolver reguly, IFirmaRepository firmy, RozliczanieVat rozliczenia, IBusinessCalendar kalendarz, TimeProvider time) : IJpkGenerator
{
    public abstract string Rodzaj { get; }

    public abstract string KodSchematu { get; }

    public async Task<Result<WynikGeneracjiJpk>> GenerujAsync(ZadanieJpk zadanie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        var czesc = zadanie.Czesc ?? CzesciJpkV7.Calosc;
        if (zadanie.CelZlozenia == CelZlozeniaJpk.Zlozenie && czesc != CzesciJpkV7.Calosc)
        {
            return VatJpkSupport.Pole("czesc", "Pierwsze złożenie obejmuje cały plik; pojedynczą część składa się tylko w korekcie.");
        }

        if (zadanie.DataDo >= kalendarz.Today())
        {
            return Error.BusinessRule("vat.okres_trwa", "Okres jeszcze się nie skończył.");
        }

        var okres = await rozliczenia.OkresAsync(zadanie.DataOd, cancellationToken).ConfigureAwait(false);
        if (okres.IsFailure)
        {
            return okres.Error;
        }

        var ostatniMiesiac = okres.Value.Koniec == zadanie.DataDo;
        if (czesc == CzesciJpkV7.Deklaracja && !ostatniMiesiac)
        {
            return VatJpkSupport.Pole("czesc", "Deklarację kwartalną zawiera tylko plik za ostatni miesiąc kwartału.");
        }

        var zestaw = await reguly.ForAsync(zadanie.DataDo, cancellationToken).ConfigureAwait(false);
        var regula = zestaw.Get(VatJpkRuleKeys.V7);
        if (regula.IsFailure)
        {
            return Error.BusinessRule("vat.jpk_brak_struktury", "Dla tego okresu nie ma w danych struktury JPK_V7 — obsługiwane są okresy od lutego 2026 r.");
        }

        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma?.Nip is not { } tekst || Nip.Create(tekst) is not { IsSuccess: true } nip)
        {
            return Error.BusinessRule("vat.jpk_brak_nip", "Profil firmy nie ma NIP — uzupełnij dane firmy przed wygenerowaniem JPK_V7.");
        }

        if (KontaktJpk.Email(firma.Email) is not { } email)
        {
            return Error.BusinessRule("vat.jpk_brak_email", "JPK_V7 wymaga adresu e-mail podatnika — uzupełnij go w danych firmy.");
        }

        var wyliczenie = await rozliczenia.WyliczAsync(okres.Value, null, null, cancellationToken).ConfigureAwait(false);
        if (wyliczenie.IsFailure)
        {
            return wyliczenie.Error;
        }

        var w = wyliczenie.Value;
        if (ostatniMiesiac && w.Dto.Status != StatusyRozliczeniaVat.Zatwierdzone)
        {
            return VatJpkSupport.Niezatwierdzone;
        }

        var ostrzezenia = new List<OstrzezenieJpk>();
        if (w.Dto.LiczbaOczekujacych > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("vat.ostrzezenie.oczekujace"));
        }

        if (!string.IsNullOrWhiteSpace(firma.Telefon) && KontaktJpk.Telefon(firma.Telefon) is null)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.pominieto_kontakt"));
        }

        DeklaracjaV7? deklaracja = null;
        if (ostatniMiesiac && czesc != CzesciJpkV7.Ewidencja)
        {
            deklaracja = new DeklaracjaV7(w.Kwoty, okres.Value.Kwartal, zadanie.CelZlozenia == CelZlozeniaJpk.Korekta ? w.Ostatnia?.Uzasadnienie : null);
        }

        var wynik = JpkV7Budowniczy.Zbuduj(new WejscieJpkV7(
            regula.Value with
            {
                Stawki = [.. regula.Value.Stawki, .. FakturySupport.Transakcje(zestaw).Select(t => new StawkaJpkV7(t.Kod, t.PoleJpk, null, t.PoleJpkWTym)),
                    .. ZakupyZagraniczne.Rodzaje(zestaw).Select(r => new StawkaJpkV7(r.Kod, r.PoleNetto, r.PolePodatek))],
            },
            rozliczanie, zadanie.DataOd, zadanie.CelZlozenia, nip.Value.Value, email, KontaktJpk.Telefon(firma.Telefon), zadanie.Podatnik,
            czesc == CzesciJpkV7.Deklaracja ? null : Ewidencja(w.Zapisy, zadanie.DataOd), deklaracja, time.GetUtcNow()));
        return wynik.IsFailure ? wynik.Error : wynik.Value with { Ostrzezenia = ostrzezenia };
    }

    /// <summary>Zapisy miesiąca bez dokumentów anulowanych: zapis i jego storno znoszą się, a plik pokazuje stan aktualny.</summary>
    private static List<ZapisVat> Ewidencja(IReadOnlyList<ZapisVat> zapisy, DateOnly miesiac)
    {
        var anulowane = zapisy.Where(z => z.Rodzaj == RodzajZapisuVat.Storno).Select(z => z.DokumentId).ToHashSet();
        return [.. zapisy.Where(z => z.Miesiac == miesiac && !anulowane.Contains(z.DokumentId)).OrderBy(z => z.DataVat).ThenBy(z => z.Id.Value)];
    }
}

internal sealed class JpkV7MGenerator(IRuleSetResolver reguly, IFirmaRepository firmy, RozliczanieVat rozliczenia, IBusinessCalendar kalendarz, TimeProvider time)
    : JpkV7Generator(RodzajOkresu.Miesiac, reguly, firmy, rozliczenia, kalendarz, time)
{
    public const string KodRodzaju = "V7M";

    public override string Rodzaj => KodRodzaju;

    public override string KodSchematu => "V7M/3";
}

internal sealed class JpkV7KGenerator(IRuleSetResolver reguly, IFirmaRepository firmy, RozliczanieVat rozliczenia, IBusinessCalendar kalendarz, TimeProvider time)
    : JpkV7Generator(RodzajOkresu.Kwartal, reguly, firmy, rozliczenia, kalendarz, time)
{
    public const string KodRodzaju = "V7K";

    public override string Rodzaj => KodRodzaju;

    public override string KodSchematu => "V7K/3";
}

/// <summary>
/// Kontrola aktualności pliku JPK_V7 przed zatwierdzeniem i wysłaniem. Osobnej blokady okresu nie ma: zapisy i ustawienia VAT zamraża już zatwierdzenie
/// rozliczenia (ADR-032), z którego plik powstaje.
/// </summary>
internal abstract class JpkV7Kontrola(RozliczanieVat rozliczenia) : IJpkBlokadaOkresu
{
    public abstract string Rodzaj { get; }

    public async Task<Result> SprawdzAsync(PlikJpk plik, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plik);
        var okres = await rozliczenia.OkresAsync(plik.DataOd, cancellationToken).ConfigureAwait(false);
        if (okres.IsFailure)
        {
            return okres.Error;
        }

        if (okres.Value.Koniec != plik.DataDo)
        {
            return Result.Success();
        }

        var w = await rozliczenia.WyliczAsync(okres.Value, null, null, cancellationToken).ConfigureAwait(false);
        if (w.IsFailure)
        {
            return w.Error;
        }

        if (w.Value.Dto.Status != StatusyRozliczeniaVat.Zatwierdzone)
        {
            return VatJpkSupport.Niezatwierdzone;
        }

        return w.Value.Ostatnia!.ZatwierdzonoO > plik.WygenerowanoO
            ? Error.BusinessRule("vat.jpk_nieaktualny", "Rozliczenie VAT zmieniło się po wygenerowaniu pliku — wygeneruj go ponownie.")
            : Result.Success();
    }

    public Task<Result> ZablokujAsync(PlikJpk plik, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}

internal sealed class JpkV7MKontrola(RozliczanieVat rozliczenia) : JpkV7Kontrola(rozliczenia)
{
    public override string Rodzaj => JpkV7MGenerator.KodRodzaju;
}

internal sealed class JpkV7KKontrola(RozliczanieVat rozliczenia) : JpkV7Kontrola(rozliczenia)
{
    public override string Rodzaj => JpkV7KGenerator.KodRodzaju;
}

internal static class VatJpkSupport
{
    internal static readonly Error Niezatwierdzone =
        Error.BusinessRule("vat.jpk_rozliczenie_niezatwierdzone", "Najpierw zatwierdź rozliczenie VAT tego okresu (albo jego korektę).");

    internal static Error Pole(string pole, string opis) =>
        Error.Validation("vat.jpk_niepoprawne", "Zlecenie JPK_V7 jest niepoprawne.", new Dictionary<string, string[]> { [pole] = [opis] });
}
