using System.Globalization;
using System.Text;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Katalog;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Odczyty katalogu na potrzeby pozycji faktury — zawsze w bieżącej firmie (filtr tenanta i RLS).</summary>
public interface IKatalogNaFakturze
{
    /// <summary>Istniejące pozycje z podanych: identyfikator → czy zarchiwizowana. Obcych i nieistniejących nie ma w wyniku.</summary>
    Task<IReadOnlyDictionary<Guid, bool>> StanAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Kody GTU podanych pozycji, bez powtórzeń; także pozycji zarchiwizowanych po wystawieniu faktury.</summary>
    Task<IReadOnlyList<string>> KodyGtuAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Aktywne pozycje najczęściej używane na fakturach (bez korekt) od podanego dnia, od najczęstszej.</summary>
    Task<IReadOnlyList<PozycjaKatalogu>> NajczestszeAsync(DateOnly od, int limit, CancellationToken cancellationToken);
}

/// <summary>
/// Pozycja katalogu przygotowana do wstawienia na fakturę: cena według metody liczenia, stawki tylko te, które obowiązują w dniu faktury.
/// <c>BrakCeny</c> to powód braku ceny: <c>waluta</c> (inna niż na fakturze) albo <c>stawka</c> (bez stawki nie da się policzyć brutto).
/// </summary>
public sealed record PropozycjaPozycjiDto(
    Guid PozycjaKataloguId, string Kod, string Nazwa, string Jednostka, decimal? CenaJednostkowa, string? StawkaVat, string? StawkaRyczaltu, string? Pkwiu, string? Cn,
    decimal CenaNetto, string Waluta, string? BrakCeny);

/// <summary>Pozycje katalogu do wyboru na fakturze; bez frazy — najczęściej używane, uzupełnione pozostałymi według nazwy.</summary>
[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record KatalogDoFaktury(string? Fraza, string? MetodaLiczenia, string? Waluta, DateOnly? NaDzien, int? Limit)
    : IQuery<IReadOnlyList<PropozycjaPozycjiDto>>, ITenantScoped;

public sealed class KatalogDoFakturyValidator : AbstractValidator<KatalogDoFaktury>
{
    public const int MaksymalnyLimit = 50;

    public KatalogDoFakturyValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.MetodaLiczenia).MetodaLiczeniaFaktury();
        RuleFor(x => x.Waluta).Length(3).When(x => !string.IsNullOrEmpty(x.Waluta));
        RuleFor(x => x.Limit).InclusiveBetween(1, MaksymalnyLimit).When(x => x.Limit is not null);
    }
}

internal sealed class KatalogDoFakturyHandler(
    IPozycjaKatalogRepository pozycje, IKatalogNaFakturze katalog, RejestrJednostek jednostki, IRuleSetResolver reguly, StawkiRyczaltu stawkiRyczaltu, IBusinessCalendar kalendarz)
    : IRequestHandler<KatalogDoFaktury, Result<IReadOnlyList<PropozycjaPozycjiDto>>>
{
    private const int DomyslnyLimit = 10;

    /// <summary>Okres, z którego liczy się „najczęściej używane” — wygoda edytora, nie reguła podatkowa.</summary>
    private const int MiesiaceUzycia = 12;

    public async Task<Result<IReadOnlyList<PropozycjaPozycjiDto>>> Handle(KatalogDoFaktury request, CancellationToken cancellationToken)
    {
        var dzien = request.NaDzien ?? kalendarz.Today();
        var limit = request.Limit ?? DomyslnyLimit;
        var fraza = request.Fraza?.Trim();
        List<PozycjaKatalogu> wybrane = [];
        if (string.IsNullOrEmpty(fraza))
        {
            wybrane.AddRange(await katalog.NajczestszeAsync(kalendarz.Today().AddMonths(-MiesiaceUzycia), limit, cancellationToken).ConfigureAwait(false));
        }

        if (wybrane.Count < limit)
        {
            var uzyte = wybrane.Select(p => p.Id).ToHashSet();
            var kolejne = await pozycje.SearchAsync(new KryteriaKatalogu(fraza, null, null, null, false, "nazwa", false, 0, limit), cancellationToken).ConfigureAwait(false);
            wybrane.AddRange(kolejne.Where(p => !uzyte.Contains(p.Id)).Take(limit - wybrane.Count));
        }

        var r = await FakturySupport.RegulyAsync(reguly, dzien, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<string> stawki = r.IsSuccess ? r.Value.Stawki : [];
        var ryczalt = (await stawkiRyczaltu.OpcjeAsync(dzien, cancellationToken).ConfigureAwait(false))?.Select(o => o.Value).ToHashSet(StringComparer.Ordinal) ?? [];
        var skroty = jednostki.Wszystkie.ToDictionary(j => j.Klucz, j => j.Skrot, StringComparer.Ordinal);
        var metoda = MetodaZTekstu.Odczytaj(request.MetodaLiczenia);
        var waluta = string.IsNullOrWhiteSpace(request.Waluta) ? Faktura.WalutaKrajowa : request.Waluta.Trim().ToUpperInvariant();
        return wybrane.ConvertAll(p =>
        {
            var stawka = stawki.FirstOrDefault(s => string.Equals(s, p.StawkaVat, StringComparison.OrdinalIgnoreCase));
            var cena = p.Waluta == waluta ? CenaKatalogowa.NaFakture(p.CenaNetto, stawka, metoda) : null;
            return new PropozycjaPozycjiDto(
                p.Id.Value, p.Kod, p.Nazwa, skroty.GetValueOrDefault(p.Jednostka, p.Jednostka), cena, stawka,
                p.StawkaRyczaltu is { } kod && ryczalt.Contains(kod) ? kod : null, p.Pkwiu, p.Cn,
                CenaKatalogowa.NaFakture(p.CenaNetto, null, MetodaLiczeniaFaktury.OdNetto) ?? p.CenaNetto, p.Waluta,
                cena is not null ? null : p.Waluta != waluta ? "waluta" : "stawka");
        });
    }
}

/// <summary>Dane pozycji faktury, z których ma powstać pozycja katalogu (także niekompletne — formularz katalogu dopyta o resztę).</summary>
public sealed record PozycjaDoKatalogu(
    string? Nazwa, string? Jednostka, decimal? CenaJednostkowa, string? StawkaVat, string? Pkwiu, string? Cn, string? StawkaRyczaltu, string? MetodaLiczenia, string? Waluta);

/// <summary>Wartości początkowe formularza katalogu; rodzaj wybiera użytkownik, bo faktura go nie rozróżnia.</summary>
public sealed record SzkicPozycjiKataloguDto(
    string Kod, string? Nazwa, string? Jednostka, decimal? CenaNetto, string Waluta, string? StawkaVat, string? Pkwiu, string? Cn, string? StawkaRyczaltu);

/// <summary>Przygotowuje pozycję katalogu z pozycji faktury — bez zapisu; zapis idzie zwykłym utworzeniem pozycji katalogu.</summary>
[RequiresPermission("katalog.edycja")]
[AllowApiKey]
public sealed record SzkicPozycjiKatalogu(PozycjaDoKatalogu Pozycja) : IQuery<SzkicPozycjiKataloguDto>, ITenantScoped;

public sealed class SzkicPozycjiKataloguValidator : AbstractValidator<SzkicPozycjiKatalogu>
{
    public SzkicPozycjiKataloguValidator() => RuleFor(x => x.Pozycja).NotNull().ChildRules(p =>
    {
        p.RuleFor(x => x.Nazwa).MaximumLength(Faktura.MaksymalnaDlugoscPozycji);
        p.RuleFor(x => x.Jednostka).MaximumLength(Faktura.MaksymalnaDlugoscJednostki);
        p.RuleFor(x => x.CenaJednostkowa).InclusiveBetween(0, Faktura.MaksymalnaKwota).When(x => x.CenaJednostkowa is not null);
        p.RuleFor(x => x.StawkaVat).MaximumLength(Faktura.MaksymalnaDlugoscStawki);
        p.RuleFor(x => x.Pkwiu).MaximumLength(16);
        p.RuleFor(x => x.Cn).MaximumLength(Faktura.MaksymalnaDlugoscCn);
        p.RuleFor(x => x.StawkaRyczaltu).MaximumLength(PozycjaKatalogu.MaksymalnaDlugoscStawki);
        p.RuleFor(x => x.MetodaLiczenia).MetodaLiczeniaFaktury();
        p.RuleFor(x => x.Waluta).Length(3).When(x => !string.IsNullOrEmpty(x.Waluta));
    });
}

internal sealed class SzkicPozycjiKataloguHandler(IPozycjaKatalogRepository pozycje, RejestrJednostek jednostki, IRuleSetResolver reguly, IBusinessCalendar kalendarz)
    : IRequestHandler<SzkicPozycjiKatalogu, Result<SzkicPozycjiKataloguDto>>
{
    private const int DlugoscKodu = 24;

    public async Task<Result<SzkicPozycjiKataloguDto>> Handle(SzkicPozycjiKatalogu request, CancellationToken cancellationToken)
    {
        var p = request.Pozycja;
        // Katalog przyjmuje tylko stawki krajowe; stawka transakcji zagranicznej zostaje na fakturze.
        var stawki = (await reguly.ForAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false)).Get(RuleKeys.VatStawki);
        var stawka = stawki.IsSuccess ? stawki.Value.FirstOrDefault(s => string.Equals(s, p.StawkaVat?.Trim(), StringComparison.OrdinalIgnoreCase)) : null;
        var cena = p.CenaJednostkowa is { } c ? CenaKatalogowa.DoKatalogu(c, p.StawkaVat, MetodaZTekstu.Odczytaj(p.MetodaLiczenia)) : null;
        return new SzkicPozycjiKataloguDto(
            await WolnyKodAsync(p.Nazwa, cancellationToken).ConfigureAwait(false), Pusty(p.Nazwa), Jednostka(p.Jednostka), cena,
            Pusty(p.Waluta)?.ToUpperInvariant() ?? Faktura.WalutaKrajowa, stawka, Pusty(p.Pkwiu), Pusty(p.Cn), Pusty(p.StawkaRyczaltu));
    }

    /// <summary>Na fakturze jednostka jest dowolnym tekstem, w katalogu kluczem słownika; nierozpoznaną wybiera użytkownik.</summary>
    private string? Jednostka(string? tekst)
    {
        if (Pusty(tekst)?.TrimEnd('.') is not { } szukana)
        {
            return null;
        }

        return jednostki.Wszystkie.FirstOrDefault(j => new[] { j.Klucz, j.Skrot.TrimEnd('.'), j.Nazwa }.Contains(szukana, StringComparer.OrdinalIgnoreCase))?.Klucz;
    }

    private async Task<string> WolnyKodAsync(string? nazwa, CancellationToken ct)
    {
        var baza = Kod(nazwa);
        var kod = baza;
        for (var nr = 2; nr <= 99 && await pozycje.FindByKodAsync(kod, null, ct).ConfigureAwait(false) is not null; nr++)
        {
            kod = $"{baza}-{nr.ToString(CultureInfo.InvariantCulture)}";
        }

        return kod;
    }

    private static string Kod(string? nazwa)
    {
        var kod = new StringBuilder(DlugoscKodu);
        foreach (var c in (nazwa ?? string.Empty).ToUpperInvariant().Replace('Ł', 'L').Normalize(NormalizationForm.FormD))
        {
            if (kod.Length == DlugoscKodu)
            {
                break;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                kod.Append(c);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && kod.Length > 0 && kod[^1] != '-')
            {
                kod.Append('-');
            }
        }

        return kod.ToString().TrimEnd('-') is { Length: > 0 } wynik ? wynik : "POZYCJA";
    }

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Powiązanie pozycji faktury z katalogiem: nowe tylko z aktywną pozycją tej samej firmy, istniejące na dokumencie zostaje także po jej archiwizacji.</summary>
internal static class PowiazaniaZKatalogiem
{
    public static async Task SprawdzAsync(
        IKatalogNaFakturze katalog, IReadOnlyList<PozycjaFakturyDane> pozycje, Faktura? dokument, Dictionary<string, string[]> bledy, CancellationToken cancellationToken)
    {
        if (pozycje.All(p => p.PozycjaKataloguId is null))
        {
            return;
        }

        var dotychczasowe = Uzycia(dokument?.Pozycje);
        foreach (var (id, liczba) in Uzycia(dokument?.Korekta?.PozycjePrzed))
        {
            dotychczasowe[id] = Math.Max(liczba, dotychczasowe.GetValueOrDefault(id));
        }

        var stan = await katalog.StanAsync(pozycje.Select(p => p.PozycjaKataloguId).OfType<Guid>().ToHashSet(), cancellationToken).ConfigureAwait(false);
        for (var i = 0; i < pozycje.Count; i++)
        {
            if (pozycje[i].PozycjaKataloguId is not { } id || (stan.TryGetValue(id, out var zarchiwizowana) && !zarchiwizowana))
            {
                continue;
            }

            if (dotychczasowe.GetValueOrDefault(id) > 0)
            {
                dotychczasowe[id]--;
                continue;
            }

            bledy[$"pozycje[{i}].pozycjaKataloguId"] = [stan.ContainsKey(id) ? "Pozycja katalogu jest zarchiwizowana." : "Pozycja katalogu nie istnieje."];
        }
    }

    private static Dictionary<Guid, int> Uzycia(IReadOnlyList<PozycjaFaktury>? pozycje) =>
        (pozycje ?? []).Select(p => p.PozycjaKataloguId).OfType<Guid>().GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
}

internal static class MetodaZTekstu
{
    public static MetodaLiczeniaFaktury Odczytaj(string? tekst) =>
        Enum.TryParse<MetodaLiczeniaFaktury>(tekst, true, out var metoda) ? metoda : Domain.Dokumenty.MetodaLiczeniaFaktury.OdNetto;

    public static IRuleBuilderOptions<T, string?> MetodaLiczeniaFaktury<T>(this IRuleBuilder<T, string?> regula) =>
        regula.Must(m => string.IsNullOrEmpty(m) || (Enum.TryParse<MetodaLiczeniaFaktury>(m, true, out var metoda) && Enum.IsDefined(metoda)))
            .WithMessage("Metoda liczenia: OdNetto lub OdBrutto.");
}
