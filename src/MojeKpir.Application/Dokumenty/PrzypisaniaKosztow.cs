using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Przypisanie pozycji zakupu do obiektu kosztu. <paramref name="Wydatek"/>: „{kod modułu}.{rodzaj}”, np. <c>pojazd.eksploatacja</c>. Bez obiektu — pozycja nieprzypisana.</summary>
public sealed record PrzypisanieKosztuDane(Guid? ObiektId = null, string? Wydatek = null);

/// <summary>Rozliczenie wydatku na obiekt: najwyższe dozwolone procenty, proporcja ograniczająca koszt i ostrzeżenia (kody).</summary>
public sealed record RozliczenieKosztuObiektu(string Nazwa, decimal ProcentVat, decimal ProcentKup, decimal? Limit = null, decimal? Wartosc = null, IReadOnlyList<string>? Ostrzezenia = null);

/// <summary>
/// Obiekt kosztu, który wyznacza odliczenie VAT i część będącą kosztem (ADR-091). Nowy rodzaj obiektu = klasa zarejestrowana w module — dokumenty zakupu, VAT
/// i księga nie zależą od modułu, który ją dostarcza.
/// </summary>
public interface IObiektKosztu
{
    /// <summary>Przedrostek kodów wydatków, np. <c>pojazd</c>.</summary>
    string Kod { get; }

    /// <summary>Obiekty do wyboru w pozycji dokumentu z danego dnia.</summary>
    Task<IReadOnlyList<FieldOption>> ObiektyAsync(DateOnly dzien, CancellationToken cancellationToken);

    /// <summary>Rodzaje wydatków (wartość bez przedrostka, etykieta — klucz tłumaczenia).</summary>
    Task<IReadOnlyList<FieldOption>> WydatkiAsync(DateOnly dzien, CancellationToken cancellationToken);

    /// <summary>Rozliczenie wydatku z danego dnia; <c>null</c> — obiekt nie istnieje.</summary>
    Task<Result<RozliczenieKosztuObiektu>?> RozliczAsync(Guid obiektId, string wydatek, DateOnly dzien, CancellationToken cancellationToken);
}

/// <summary>Rejestr obiektów kosztu dla dokumentów zakupu.</summary>
public sealed class PrzypisaniaKosztow(IEnumerable<IObiektKosztu> obiekty)
{
    /// <summary>Procenty <c>null</c> — bez ograniczenia (pozycja nieprzypisana albo korekta dziedzicząca po dokumencie pierwotnym).</summary>
    public sealed record Ustalone(PrzypisanieKosztu Przypisanie, decimal? ProcentVat, decimal? ProcentKup);

    public async Task<(IReadOnlyList<FieldOption> Obiekty, IReadOnlyList<FieldOption> Wydatki)> SlownikAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var (listaObiektow, listaWydatkow) = (new List<FieldOption>(), new List<FieldOption>());
        foreach (var o in obiekty.OrderBy(o => o.Kod, StringComparer.Ordinal))
        {
            listaObiektow.AddRange(await o.ObiektyAsync(dzien, cancellationToken).ConfigureAwait(false));
            listaWydatkow.AddRange((await o.WydatkiAsync(dzien, cancellationToken).ConfigureAwait(false)).Select(w => w with { Value = $"{o.Kod}.{w.Value}" }));
        }

        return (listaObiektow, listaWydatkow);
    }

    /// <summary>
    /// Pozycja wzorcowa korekty i przypisanie. Korekta przejmuje przypisanie z dokumentu pierwotnego razem z proporcją, żeby odwrócić dokładnie to, co było kosztem.
    /// </summary>
    internal async Task<(PozycjaZakupu? Wzorcowa, Ustalone? Przypisanie)> ZbudujAsync(
        PrzypisanieKosztuDane? dane, string kategoria, DokumentZakupu? pierwotny, DateOnly dzien, int i, Dictionary<string, string[]> bledy, CancellationToken cancellationToken)
    {
        var kandydaci = pierwotny?.Pozycje.Where(x => x.KategoriaKod == kategoria).ToList() ?? [];
        if (dane is not { ObiektId: { } id })
        {
            var domyslna = kandydaci.FirstOrDefault();
            return (domyslna, domyslna?.Przypisanie is { } odziedziczone ? new Ustalone(odziedziczone, null, null) : null);
        }

        if (kandydaci.Find(x => x.Przypisanie is { } p && p.ObiektId == id && p.Wydatek == dane.Wydatek) is { Przypisanie: { } takieSamo } wzorcowa)
        {
            return (wzorcowa, new Ustalone(takieSamo, null, null));
        }

        var wynik = await RozliczAsync(id, dane.Wydatek, dzien, cancellationToken).ConfigureAwait(false);
        if (wynik is null)
        {
            bledy[$"pozycje[{i}].przypisanie.obiektId"] = ["Wybrany pojazd lub inny obiekt kosztu nie istnieje."];
            return (null, null);
        }

        if (wynik.Value.IsFailure)
        {
            bledy[$"pozycje[{i}].przypisanie.wydatek"] = [wynik.Value.Error.Message];
            return (null, null);
        }

        var r = wynik.Value.Value;
        return (null, new Ustalone(new PrzypisanieKosztu(id, dane.Wydatek!, r.Nazwa, r.Limit, r.Wartosc), r.ProcentVat, r.ProcentKup));
    }

    /// <summary>Porównuje zapisane przypisania z bieżącym stanem obiektów — między zapisem szkicu a zatwierdzeniem mogło się zmienić używanie, wartość albo zgłoszenie.</summary>
    internal async Task<(Result Wynik, IReadOnlyList<string> Ostrzezenia)> SprawdzAsync(DokumentZakupu d, DateOnly dzien, CancellationToken cancellationToken)
    {
        var ostrzezenia = new List<string>();
        if (d.Korekta is not null)
        {
            return (Result.Success(), ostrzezenia);
        }

        var wynik = Result.Success();
        foreach (var p in d.Pozycje.Where(p => p.Przypisanie is not null))
        {
            var zapisane = p.Przypisanie!;
            var teraz = await RozliczAsync(zapisane.ObiektId, zapisane.Wydatek, dzien, cancellationToken).ConfigureAwait(false);
            if (teraz is not { IsSuccess: true } || p.ProcentVat > teraz.Value.Value.ProcentVat || p.ProcentKup > teraz.Value.Value.ProcentKup
                || zapisane.Limit != teraz.Value.Value.Limit || zapisane.Wartosc != teraz.Value.Value.Wartosc)
            {
                ostrzezenia.Add("zakup.ostrzezenie.przypisanie_nieaktualne");
                wynik = Error.BusinessRule("zakup.przypisanie_nieaktualne", "Dane pojazdu zmieniły się po zapisaniu szkicu — wyczyść procenty w pozycji i zapisz dokument ponownie.");
            }

            ostrzezenia.AddRange(teraz is { IsSuccess: true } r ? r.Value.Ostrzezenia ?? [] : []);
        }

        return (wynik, [.. ostrzezenia.Distinct(StringComparer.Ordinal)]);
    }

    private async Task<Result<RozliczenieKosztuObiektu>?> RozliczAsync(Guid id, string? wydatek, DateOnly dzien, CancellationToken cancellationToken)
    {
        var czesci = wydatek?.Split('.', 2) ?? [];
        return czesci.Length == 2 && obiekty.FirstOrDefault(o => o.Kod == czesci[0]) is { } obiekt
            ? await obiekt.RozliczAsync(id, czesci[1], dzien, cancellationToken).ConfigureAwait(false)
            : Error.Validation("zakup.rodzaj_wydatku", "Wybierz rodzaj wydatku.");
    }
}
