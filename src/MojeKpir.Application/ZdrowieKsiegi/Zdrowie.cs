using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.ZdrowieKsiegi;

public enum StanKontroli
{
    Ok = 1,
    Ostrzezenia = 2,
    Bledy = 3,

    /// <summary>Nie dało się sprawdzić — powód w uwadze.</summary>
    Niesprawdzona = 4,

    /// <summary>Brak uprawnienia do danych tej kontroli.</summary>
    Niedostepna = 5,
}

public sealed record UstalenieDto(string Poziom, string Tekst, DateOnly? Data, string? Link);

/// <summary><paramref name="Ustalenia"/> mogą być skrócone do limitu; liczniki dotyczą wszystkich.</summary>
public sealed record KontrolaDto(string Kod, string Tytul, string Opis, string Stan, int Bledy, int Ostrzezenia, string? Uwaga, IReadOnlyList<UstalenieDto> Ustalenia);

/// <summary>
/// Stan ksiąg za okres. <paramref name="Stan"/>: <c>Ok</c>, <c>Ostrzezenia</c> albo <c>Bledy</c>; <paramref name="Pelne"/> = <c>false</c> — części kontroli nie wykonano, więc brak uwag
/// nie znaczy, że wszystko jest w porządku.
/// </summary>
public sealed record ZdrowieKsiegiDto(string Okres, DateOnly Od, DateOnly Do, string Stan, bool Pelne, int Bledy, int Ostrzezenia, IReadOnlyList<KontrolaDto> Kontrole);

/// <summary>Kontrola ze swoim wynikiem; <c>null</c> — brak uprawnienia.</summary>
internal sealed record WykonanaKontrola(IKontrolaSpojnosci Kontrola, WynikKontroli? Wynik)
{
    public int Bledy => Wynik?.Ustalenia.Count(u => u.Poziom == PoziomUstalenia.Blad) ?? 0;

    public int Ostrzezenia => Wynik?.Ustalenia.Count(u => u.Poziom == PoziomUstalenia.Ostrzezenie) ?? 0;

    public StanKontroli Stan => Wynik switch
    {
        null => StanKontroli.Niedostepna,
        _ when Bledy > 0 => StanKontroli.Bledy,
        _ when Ostrzezenia > 0 => StanKontroli.Ostrzezenia,
        { Sprawdzona: false } => StanKontroli.Niesprawdzona,
        _ => StanKontroli.Ok,
    };
}

internal sealed class SprawdzanieKsiag(RejestrKontroli rejestr, IBusinessCalendar kalendarz)
{
    public const string Uprawnienie = "zdrowie-ksiegi.odczyt";

    public static OkresPodatkowy? Okres(string? kod) => LiczeniePit.Parsuj(kod);

    public async Task<IReadOnlyList<WykonanaKontrola>> SprawdzAsync(OkresPodatkowy okres, Guid? uzytkownik, Func<string, bool> maUprawnienie, CancellationToken ct)
    {
        var kontekst = new KontekstKontroli(okres.Poczatek, okres.Koniec, kalendarz.Today(), uzytkownik, maUprawnienie);
        var wynik = new List<WykonanaKontrola>();
        foreach (var k in rejestr.Kontrole)
        {
            wynik.Add(new WykonanaKontrola(k, maUprawnienie(k.WymaganeUprawnienie) ? await k.SprawdzAsync(kontekst, ct).ConfigureAwait(false) : null));
        }

        return wynik;
    }

    /// <summary>Najważniejsze i najstarsze sprawy na początku.</summary>
    public static IEnumerable<Ustalenie> Uporzadkuj(IEnumerable<Ustalenie> ustalenia) =>
        ustalenia.OrderBy(u => u.Poziom).ThenBy(u => u.Data ?? DateOnly.MaxValue).ThenBy(u => u.Tekst, StringComparer.Ordinal);

    public static string Tytul(ITranslator t, string kod) => t.T($"zdrowie.kontrola.{kod}");
}

/// <summary>Kontrole spójności ksiąg za okres: miesiąc <c>RRRR-MM</c>, kwartał <c>RRRR-Qn</c> albo rok <c>RRRR</c>. Bez okresu — poprzedni miesiąc.</summary>
[RequiresPermission(SprawdzanieKsiag.Uprawnienie)]
[AllowApiKey]
public sealed record PobierzZdrowieKsiegi(string? Okres) : IQuery<ZdrowieKsiegiDto>, ITenantScoped;

public sealed class PobierzZdrowieKsiegiValidator : AbstractValidator<PobierzZdrowieKsiegi>
{
    public PobierzZdrowieKsiegiValidator() =>
        RuleFor(x => x.Okres).Must(o => string.IsNullOrEmpty(o) || SprawdzanieKsiag.Okres(o) is not null).WithErrorCode("zdrowie.okres").WithMessage("Okres w postaci RRRR-MM, RRRR-Qn albo RRRR.");
}

internal sealed class PobierzZdrowieKsiegiHandler(
    SprawdzanieKsiag sprawdzanie, ICurrentPermissions permissions, ICurrentUser user, IBusinessCalendar kalendarz, ITranslator translator)
    : IRequestHandler<PobierzZdrowieKsiegi, Result<ZdrowieKsiegiDto>>
{
    /// <summary>Ile spraw jednej kontroli trafia do odpowiedzi; pełną listę daje raport.</summary>
    internal const int MaksUstalen = 100;

    public async Task<Result<ZdrowieKsiegiDto>> Handle(PobierzZdrowieKsiegi request, CancellationToken cancellationToken)
    {
        var okres = SprawdzanieKsiag.Okres(request.Okres) ?? OkresPodatkowy.Dla(kalendarz.Today(), RodzajOkresu.Miesiac).Poprzedni();
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var kontrole = await sprawdzanie.SprawdzAsync(okres, user.UserId?.Value, k => efektywne?.Has(k) == true, cancellationToken).ConfigureAwait(false);
        var (bledy, ostrzezenia) = (kontrole.Sum(k => k.Bledy), kontrole.Sum(k => k.Ostrzezenia));
        return new ZdrowieKsiegiDto(
            okres.ToString(), okres.Poczatek, okres.Koniec, (bledy > 0 ? StanKontroli.Bledy : ostrzezenia > 0 ? StanKontroli.Ostrzezenia : StanKontroli.Ok).ToString(),
            kontrole.All(k => k.Wynik is { Sprawdzona: true, Uwaga: null }), bledy, ostrzezenia,
            [
                .. kontrole.Select(k => new KontrolaDto(
                    k.Kontrola.Kod, SprawdzanieKsiag.Tytul(translator, k.Kontrola.Kod), translator.T($"zdrowie.kontrola.{k.Kontrola.Kod}.opis"), k.Stan.ToString(), k.Bledy, k.Ostrzezenia,
                    k.Wynik is null ? translator.T("zdrowie.brak_uprawnienia") : k.Wynik.Uwaga,
                    [.. SprawdzanieKsiag.Uporzadkuj(k.Wynik?.Ustalenia ?? []).Take(MaksUstalen).Select(u => new UstalenieDto(u.Poziom.ToString(), u.Tekst, u.Data, u.Link))])),
            ]);
    }
}
