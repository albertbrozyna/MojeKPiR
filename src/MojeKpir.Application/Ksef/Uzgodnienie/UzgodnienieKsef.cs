using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>Porównywana wartość z nazwą pola w języku użytkownika; kwoty z kropką, daty ISO — formatuje je klient wg <paramref name="Typ"/>.</summary>
public sealed record WartoscRoznicyDto(string Pole, string Etykieta, string Typ, string? Program, string? Ksef);

/// <summary>Odnośnik do ekranu, na którym można coś z różnicą zrobić.</summary>
public sealed record OdnosnikRoznicyDto(string Kod, string Etykieta, string Link);

/// <summary>Wyjaśnienie różnicy; <paramref name="Aktualne"/> — dotyczy bieżących wartości i nie zostało cofnięte.</summary>
public sealed record WyjasnienieRoznicyDto(Guid Id, string Uzasadnienie, Guid? Kto, DateTimeOffset KiedyO, DateTimeOffset? CofnietoO, bool Aktualne);

/// <summary>
/// Różnica między KSeF a programem. <paramref name="Stan"/>: <c>Otwarta</c> albo <c>Wyjasniona</c>; <paramref name="Zmieniona"/> — była wyjaśniona, ale dane się zmieniły;
/// <paramref name="Odcisk"/> — skrót wartości, odsyłany przy wyjaśnianiu.
/// </summary>
public sealed record RoznicaKsefDto(
    string Id, string Regula, string Tytul, string CoZrobic, string Strona, string Waga, string Stan, bool Zmieniona, DateOnly Data, string Numer, string? NumerKsef, string? Kontrahent,
    string? KontrahentNip, decimal? Kwota, string? Waluta, string? Opis, string Odcisk, IReadOnlyList<WartoscRoznicyDto> Wartosci, IReadOnlyList<OdnosnikRoznicyDto> Odnosniki, Guid? ZakupKsefId,
    Guid? DokumentId, IReadOnlyList<WyjasnienieRoznicyDto> Historia) : IAuditSubject
{
    string IAuditSubject.ResourceType => UzgodnienieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id;
}

/// <summary>
/// Podsumowanie strony. <paramref name="WProgramie"/> i <paramref name="WKsef"/> — liczba faktur w okresie; <paramref name="KompletneDo"/> — na kiedy aktualna jest lista z KSeF
/// (<c>null</c> — nigdy jej nie pobrano); <paramref name="Uwagi"/> — czego porównanie nie obejmuje.
/// </summary>
public sealed record StronaUzgodnieniaDto(
    int WProgramie, int WKsef, int Bledy, int Ostrzezenia, int Informacje, int Wyjasnione, DateOnly? OdDnia, DateTimeOffset? KompletneDo, bool PelneDane, IReadOnlyList<string> Uwagi);

public sealed record LicznikRoznicyDto(string Regula, string Tytul, string Strona, int Otwarte, int Wyjasnione);

/// <summary>
/// Stan uzgodnienia za okres. <paramref name="Stan"/>: <c>Zgodne</c> (nie ma otwartych błędów ani ostrzeżeń, a dane z KSeF obejmują okres), <c>Roznice</c> albo <c>Niepelne</c> (różnic nie
/// widać, ale danych z KSeF brakuje). Strona <c>null</c> — brak uprawnienia do faktur albo zakupów.
/// </summary>
public sealed record UzgodnienieKsefDto(
    DateOnly Od, DateOnly Do, string Srodowisko, bool Polaczenie, string Stan, StronaUzgodnieniaDto? Sprzedaz, StronaUzgodnieniaDto? Zakupy, IReadOnlyList<LicznikRoznicyDto> Liczniki);

/// <summary>Uzasadnienie zostaje w historii; <paramref name="Odcisk"/> chroni przed wyjaśnieniem różnicy, która w międzyczasie się zmieniła.</summary>
public sealed record WyjasnienieRoznicyDane(string? Uzasadnienie, string? Odcisk = null);

internal static class UzgodnienieSupport
{
    public const string TypZasobu = "ksef-roznica";
    public const string Otwarta = "Otwarta";
    public const string Wyjasniona = "Wyjasniona";

    public static readonly Error NieIstnieje = Error.NotFound("ksef.roznica_nie_istnieje", "Tej różnicy już nie ma — dane się zgadzają albo obiekt usunięto.");
    public static readonly Error BrakDostepu = Error.Forbidden("ksef.uzgodnienie_bez_stron", "Do uzgodnienia potrzebny jest też podgląd faktur sprzedaży albo zakupów.");

    /// <summary>Uzgodnienie pokazuje dane faktur i zakupów, więc samo <c>ksef.odczyt</c> nie wystarcza do obejrzenia żadnej ze stron.</summary>
    public static async Task<(bool Sprzedaz, bool Zakupy)> StronyAsync(ICurrentPermissions permissions, CancellationToken ct)
    {
        var p = await permissions.GetAsync(ct).ConfigureAwait(false);
        return (p?.Has("faktury.odczyt") == true, p?.Has("zakupy.odczyt") == true);
    }

    public static string Tytul(ITranslator t, string regula) => t.T($"ksef.roznica.{regula}");

    public static RoznicaKsefDto Dto(WynikRoznicy w, ITranslator t)
    {
        var r = w.Roznica;
        var rada = $"ksef.roznica.{w.Regula.Kod}.rada";
        List<WartoscRoznicyDto> wartosci = [.. r.Wartosci.Select(x => new WartoscRoznicyDto(x.Pole, t.T($"ksef.roznica_pole.{x.Pole}"), x.Typ, x.Program, x.Ksef))];
        return new RoznicaKsefDto(
            w.Id, w.Regula.Kod, Tytul(t, w.Regula.Kod), t.T(r.Wariant is { } v && t.Has($"{rada}.{v}") ? $"{rada}.{v}" : rada), w.Regula.Strona.ToString(), r.Waga.ToString(),
            w.Otwarta ? Otwarta : Wyjasniona, w.Nieaktualne is not null, r.Data, r.Numer, r.NumerKsef, r.Kontrahent, r.KontrahentNip, r.Kwota, r.Waluta, Opis(wartosci, t), w.Odcisk, wartosci,
            Odnosniki(r, t), r.ZakupKsefId, r.DokumentId,
            [.. w.Historia.Select(h => new WyjasnienieRoznicyDto(h.Id.Value, h.Uzasadnienie, h.Kto, h.KiedyO, h.CofnietoO, h == w.Wyjasnienie))]);
    }

    /// <summary>Różne wartości w jednym zdaniu — do listy i raportu.</summary>
    public static string? Opis(IReadOnlyList<WartoscRoznicyDto> wartosci, ITranslator t)
    {
        List<string> czesci =
        [
            .. wartosci.Where(w => w.Program != w.Ksef).Select(w => w.Program is not null && w.Ksef is not null
                ? t.T("ksef.uzgodnienie.opis_roznicy", w.Etykieta, Wartosc(w.Typ, w.Program, t), Wartosc(w.Typ, w.Ksef, t)) : $"{w.Etykieta}: {Wartosc(w.Typ, w.Program ?? w.Ksef!, t)}"),
        ];
        return czesci.Count == 0 ? null : string.Join("; ", czesci);
    }

    private static string Wartosc(string typ, string wartosc, ITranslator t) => typ switch
    {
        FieldTypes.Money => decimal.Parse(wartosc, CultureInfo.InvariantCulture).ToString("N2", t.Culture),
        FieldTypes.Date => DateOnly.ParseExact(wartosc, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("d", t.Culture),
        _ => wartosc,
    };

    private static List<OdnosnikRoznicyDto> Odnosniki(RoznicaKsef r, ITranslator t)
    {
        List<OdnosnikRoznicyDto> wynik = [];
        void Dodaj(string kod, Guid? id, string trasa)
        {
            if (id is { } i)
            {
                wynik.Add(new OdnosnikRoznicyDto(kod, t.T($"ksef.uzgodnienie.link.{kod}"), $"{trasa}/{i}"));
            }
        }

        Dodaj("faktura", r.FakturaId, "/faktury");
        Dodaj("wysylka", r.WysylkaId, "/ksef/wysylki");
        Dodaj("offline", r.OfflineId, "/ksef/offline");
        Dodaj("zakup_ksef", r.ZakupKsefId, "/ksef/zakupy");
        Dodaj("dokument", r.DokumentId, "/zakupy");
        Dodaj("drugi_dokument", r.DrugiDokumentId, "/zakupy");
        return wynik;
    }

    public static UzgodnienieKsefDto Podsumuj(WynikUzgodnienia w, bool sprzedaz, bool zakupy, ITranslator t)
    {
        var k = w.Kontekst;
        var s = sprzedaz ? Strona(w, StronaUzgodnienia.Sprzedaz, k.Sprzedaz.Count(p => p.Faktura is not null), k.Sprzedaz.Count(p => p.Ksef is not null), w.ImportSprzedazy, t) : null;
        var z = zakupy ? Strona(w, StronaUzgodnienia.Zakupy, k.Dokumenty.Count, k.Zakupy.Count, w.ImportZakupow, t) : null;
        List<StronaUzgodnieniaDto> strony = [.. new[] { s, z }.OfType<StronaUzgodnieniaDto>()];
        var stan = strony.Exists(x => x.Bledy + x.Ostrzezenia > 0) ? "Roznice" : strony.TrueForAll(x => x.PelneDane) ? "Zgodne" : "Niepelne";
        return new UzgodnienieKsefDto(
            k.Od, k.Do, k.Srodowisko.ToString(), w.Polaczenie, stan, s, z,
            [
                .. w.Roznice.GroupBy(r => r.Regula).OrderBy(g => g.Key.Strona).ThenByDescending(g => g.Count(r => r.Otwarta)).ThenBy(g => g.Key.Kod, StringComparer.Ordinal)
                    .Select(g => new LicznikRoznicyDto(g.Key.Kod, Tytul(t, g.Key.Kod), g.Key.Strona.ToString(), g.Count(r => r.Otwarta), g.Count(r => !r.Otwarta))),
            ]);
    }

    private static StronaUzgodnieniaDto Strona(WynikUzgodnienia w, StronaUzgodnienia strona, int program, int ksef, ImportKsef? import, ITranslator t)
    {
        var k = w.Kontekst;
        var roznice = w.Roznice.Where(r => r.Regula.Strona == strona).ToList();
        int Otwarte(WagaRoznicy waga) => roznice.Count(r => r.Otwarta && r.Roznica.Waga == waga);
        DateTimeOffset? kompletne = import?.KompletnyO is null ? null : import.Punkt;
        List<string> uwagi = [];
        if (kompletne is not { } punkt)
        {
            uwagi.Add(t.T(strona == StronaUzgodnienia.Sprzedaz ? "ksef.uzgodnienie.bez_listy_sprzedazy" : "ksef.uzgodnienie.bez_listy_zakupow"));
        }
        else
        {
            if (import!.OdDnia > k.Od)
            {
                uwagi.Add(t.T("ksef.uzgodnienie.przed_poczatkiem", import.OdDnia.ToString("d", t.Culture)));
            }

            // Bieżący okres nigdy nie jest domknięty; wystarczy lista z dzisiaj.
            if (k.Dzien(punkt) < (k.Do < k.Dzis ? k.Do.AddDays(1) : k.Dzis))
            {
                uwagi.Add(t.T("ksef.uzgodnienie.nieaktualne", k.Dzien(punkt).ToString("d", t.Culture)));
            }
        }

        return new StronaUzgodnieniaDto(
            program, ksef, Otwarte(WagaRoznicy.Blad), Otwarte(WagaRoznicy.Ostrzezenie), Otwarte(WagaRoznicy.Informacja), roznice.Count(r => !r.Otwarta), import?.OdDnia, kompletne, uwagi.Count == 0,
            uwagi);
    }
}

// ---------- Odczyt ----------

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PodsumujUzgodnienieKsef(DateOnly Od, DateOnly Do) : IQuery<UzgodnienieKsefDto>, ITenantScoped;

internal sealed class PodsumujUzgodnienieKsefHandler(UzgadnianieKsef uzgadnianie, ICurrentPermissions permissions, ITranslator translator)
    : IRequestHandler<PodsumujUzgodnienieKsef, Result<UzgodnienieKsefDto>>
{
    public async Task<Result<UzgodnienieKsefDto>> Handle(PodsumujUzgodnienieKsef request, CancellationToken cancellationToken)
    {
        if (UzgadnianieKsef.Sprawdz(request.Od, request.Do) is { IsFailure: true } okres)
        {
            return okres.Error;
        }

        var (sprzedaz, zakupy) = await UzgodnienieSupport.StronyAsync(permissions, cancellationToken).ConfigureAwait(false);
        return sprzedaz || zakupy
            ? UzgodnienieSupport.Podsumuj(await uzgadnianie.PoliczAsync(request.Od, request.Do, sprzedaz, zakupy, cancellationToken).ConfigureAwait(false), sprzedaz, zakupy, translator)
            : UzgodnienieSupport.BrakDostepu;
    }
}

/// <summary>Różnice z okresu: najpierw otwarte, od najważniejszych. Bez filtra stanu zwraca otwarte i wyjaśnione.</summary>
[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record SzukajRoznicKsef(DateOnly Od, DateOnly Do, string? Strona, string? Stan, string? Waga, string? Regula, int? Limit, string? Kursor)
    : IQuery<CursorPage<RoznicaKsefDto>>, ITenantScoped;

public sealed class SzukajRoznicKsefValidator : AbstractValidator<SzukajRoznicKsef>
{
    private static readonly string[] Stany = [UzgodnienieSupport.Otwarta, UzgodnienieSupport.Wyjasniona];

    public SzukajRoznicKsefValidator()
    {
        RuleFor(x => x.Strona).IsEnumName(typeof(StronaUzgodnienia), false).When(x => !string.IsNullOrEmpty(x.Strona)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.");
        RuleFor(x => x.Waga).IsEnumName(typeof(WagaRoznicy), false).When(x => !string.IsNullOrEmpty(x.Waga)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.");
        RuleFor(x => x.Stan).Must(s => Stany.Contains(s, StringComparer.OrdinalIgnoreCase)).When(x => !string.IsNullOrEmpty(x.Stan)).WithErrorCode("ksef.wybierz_z_listy")
            .WithMessage("Wybierz wartość z listy.");
        RuleFor(x => x.Regula).MaximumLength(WyjasnienieRoznicyKsef.MaksReguly);
    }
}

internal sealed class SzukajRoznicKsefHandler(UzgadnianieKsef uzgadnianie, ICurrentPermissions permissions, ICursorCodec cursors, ITranslator translator)
    : IRequestHandler<SzukajRoznicKsef, Result<CursorPage<RoznicaKsefDto>>>
{
    private const string Prefiks = "ksef-roznice|";

    public async Task<Result<CursorPage<RoznicaKsefDto>>> Handle(SzukajRoznicKsef request, CancellationToken cancellationToken)
    {
        if (UzgadnianieKsef.Sprawdz(request.Od, request.Do) is { IsFailure: true } okres)
        {
            return okres.Error;
        }

        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null
            && (cursors.Decode(page.Cursor) is not { } kursor || !kursor.StartsWith(Prefiks, StringComparison.Ordinal)
                || !int.TryParse(kursor.AsSpan(Prefiks.Length), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie)))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var (sprzedaz, zakupy) = await UzgodnienieSupport.StronyAsync(permissions, cancellationToken).ConfigureAwait(false);
        if (!sprzedaz && !zakupy)
        {
            return UzgodnienieSupport.BrakDostepu;
        }

        StronaUzgodnienia? strona = Enum.TryParse<StronaUzgodnienia>(request.Strona, true, out var s) ? s : null;
        var wynik = await uzgadnianie.PoliczAsync(request.Od, request.Do, sprzedaz && strona != StronaUzgodnienia.Zakupy, zakupy && strona != StronaUzgodnienia.Sprzedaz, cancellationToken)
            .ConfigureAwait(false);
        var pasujace = Filtruj(wynik.Roznice, request.Stan, request.Waga, request.Regula).ToList();
        return new CursorPage<RoznicaKsefDto>(
            [.. pasujace.Skip(przesuniecie).Take(page.Limit).Select(r => UzgodnienieSupport.Dto(r, translator))],
            pasujace.Count > przesuniecie + page.Limit ? cursors.Encode(Prefiks + (przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null);
    }

    internal static IEnumerable<WynikRoznicy> Filtruj(IEnumerable<WynikRoznicy> roznice, string? stan, string? waga, string? regula)
    {
        bool? otwarta = string.IsNullOrEmpty(stan) ? null : string.Equals(stan, UzgodnienieSupport.Otwarta, StringComparison.OrdinalIgnoreCase);
        WagaRoznicy? w = Enum.TryParse<WagaRoznicy>(waga, true, out var x) ? x : null;
        return roznice.Where(r => (otwarta is null || r.Otwarta == otwarta) && (w is null || r.Roznica.Waga == w) && (string.IsNullOrEmpty(regula) || r.Regula.Kod == regula));
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzRozniceKsef(string Id) : IQuery<RoznicaKsefDto>, ITenantScoped;

internal sealed class PobierzRozniceKsefHandler(UzgadnianieKsef uzgadnianie, ICurrentPermissions permissions, ITranslator translator)
    : IRequestHandler<PobierzRozniceKsef, Result<RoznicaKsefDto>>
{
    public async Task<Result<RoznicaKsefDto>> Handle(PobierzRozniceKsef request, CancellationToken cancellationToken)
    {
        var (sprzedaz, zakupy) = await UzgodnienieSupport.StronyAsync(permissions, cancellationToken).ConfigureAwait(false);
        return await uzgadnianie.JednaAsync(request.Id, sprzedaz, zakupy, cancellationToken).ConfigureAwait(false) is { } r ? UzgodnienieSupport.Dto(r, translator) : UzgodnienieSupport.NieIstnieje;
    }
}

// ---------- Wyjaśnienia ----------

/// <summary>Oznacza różnicę jako wyjaśnioną. Nie zmienia faktury, zakupu, ksiąg ani rozliczeń; zmiana porównywanych danych otwiera różnicę ponownie.</summary>
[RequiresPermission("ksef.uzgodnienia")]
[AllowApiKey]
public sealed record WyjasnijRozniceKsef(string Id, WyjasnienieRoznicyDane Dane) : ICommand<RoznicaKsefDto>, ITenantScoped;

public sealed class WyjasnijRozniceKsefValidator : AbstractValidator<WyjasnijRozniceKsef>
{
    public WyjasnijRozniceKsefValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class WyjasnijRozniceKsefHandler(
    UzgadnianieKsef uzgadnianie, IUzgodnienieKsefRepository repo, ICurrentPermissions permissions, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, ITranslator translator,
    TimeProvider time)
    : IRequestHandler<WyjasnijRozniceKsef, Result<RoznicaKsefDto>>
{
    public async Task<Result<RoznicaKsefDto>> Handle(WyjasnijRozniceKsef request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var (sprzedaz, zakupy) = await UzgodnienieSupport.StronyAsync(permissions, cancellationToken).ConfigureAwait(false);
        if (await uzgadnianie.JednaAsync(request.Id, sprzedaz, zakupy, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return UzgodnienieSupport.NieIstnieje;
        }

        if (!r.Otwarta)
        {
            return Error.Conflict("ksef.roznica_wyjasniona", "Ta różnica jest już wyjaśniona.");
        }

        if (request.Dane.Odcisk is { Length: > 0 } odcisk && odcisk != r.Odcisk)
        {
            return Error.Conflict("ksef.roznica_zmieniona", "Dane tej różnicy się zmieniły — obejrzyj ją jeszcze raz.");
        }

        var (srodowisko, _) = await uzgadnianie.SrodowiskoAsync(cancellationToken).ConfigureAwait(false);
        var teraz = time.GetUtcNow();
        var nowe = WyjasnienieRoznicyKsef.Utworz(
            new WyjasnienieRoznicyKsefId(ids.NewId()), tenantId, srodowisko, r.Regula.Kod, ((char)r.Roznica.Obiekt).ToString(), r.Roznica.ObiektId, r.Roznica.DrugiId, r.Odcisk,
            request.Dane.Uzasadnienie, user.UserId?.Value, teraz);
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        // Wyjaśnienie poprzednich wartości przestaje obowiązywać, ale zostaje w historii.
        if (r.Nieaktualne is { } stare
            && await repo.AktywneAsync(srodowisko, stare.Regula, stare.ObiektId, stare.DrugiId, cancellationToken).ConfigureAwait(false) is { } poprzednie)
        {
            poprzednie.Cofnij(user.UserId?.Value, teraz);
            repo.Add(nowe.Value);
            return UzgodnienieSupport.Dto(r with { Historia = [nowe.Value, poprzednie, .. r.Historia.Where(h => h.Id != poprzednie.Id)] }, translator);
        }

        repo.Add(nowe.Value);
        return UzgodnienieSupport.Dto(r with { Historia = [nowe.Value, .. r.Historia] }, translator);
    }
}

[RequiresPermission("ksef.uzgodnienia")]
[AllowApiKey]
public sealed record CofnijWyjasnienieKsef(string Id) : ICommand<RoznicaKsefDto>, ITenantScoped;

internal sealed class CofnijWyjasnienieKsefHandler(
    UzgadnianieKsef uzgadnianie, IUzgodnienieKsefRepository repo, ICurrentPermissions permissions, ICurrentUser user, ITranslator translator, TimeProvider time)
    : IRequestHandler<CofnijWyjasnienieKsef, Result<RoznicaKsefDto>>
{
    public async Task<Result<RoznicaKsefDto>> Handle(CofnijWyjasnienieKsef request, CancellationToken cancellationToken)
    {
        var (sprzedaz, zakupy) = await UzgodnienieSupport.StronyAsync(permissions, cancellationToken).ConfigureAwait(false);
        if (await uzgadnianie.JednaAsync(request.Id, sprzedaz, zakupy, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return UzgodnienieSupport.NieIstnieje;
        }

        var (srodowisko, _) = await uzgadnianie.SrodowiskoAsync(cancellationToken).ConfigureAwait(false);
        if (await repo.AktywneAsync(srodowisko, r.Regula.Kod, r.Roznica.ObiektId, r.Roznica.DrugiId, cancellationToken).ConfigureAwait(false) is not { } aktywne)
        {
            return Error.Conflict("ksef.roznica_nie_wyjasniona", "Ta różnica nie ma wyjaśnienia, które można cofnąć.");
        }

        var wynik = aktywne.Cofnij(user.UserId?.Value, time.GetUtcNow());
        return wynik.IsFailure
            ? wynik.Error : UzgodnienieSupport.Dto(r with { Historia = [.. r.Historia.Select(h => h.Id == aktywne.Id ? aktywne : h)] }, translator);
    }
}
