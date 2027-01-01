using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pulpit;

/// <summary><paramref name="Blad"/> — karty nie udało się policzyć; pozostałe działają dalej.</summary>
public sealed record KartaPulpituDto(
    string Kod, string Tytul, string Rodzaj, string? Podsumowanie, IReadOnlyList<PozycjaKarty> Pozycje, string? Pusto, string? Link, string? TekstLinku, bool Blad);

/// <summary>
/// Karty pulpitu bieżącego użytkownika w kolejności jego układu. Bez uprawnienia całego pulpitu: każda karta sprawdza własne, więc pulpit pokazuje tyle, ile użytkownik może
/// zobaczyć w modułach. Bez firmy lista jest pusta. Klucz API tu nie wchodzi, bo wymaga jawnego uprawnienia; te same dane ma w modułach.
/// </summary>
public sealed record PobierzPulpit : IQuery<IReadOnlyList<KartaPulpituDto>>;

internal sealed partial class PobierzPulpitHandler(
    RejestrKartPulpitu rejestr, ICurrentPermissions permissions, ICurrentUser user, IBusinessCalendar kalendarz, IUkladyUiApplier uklady, ITranslator translator, ILogger<PobierzPulpitHandler> logger)
    : IRequestHandler<PobierzPulpit, Result<IReadOnlyList<KartaPulpituDto>>>
{
    public async Task<Result<IReadOnlyList<KartaPulpituDto>>> Handle(PobierzPulpit request, CancellationToken cancellationToken)
    {
        if (await permissions.GetAsync(cancellationToken).ConfigureAwait(false) is not { } uprawnienia)
        {
            return Result<IReadOnlyList<KartaPulpituDto>>.Success([]);
        }

        var karty = rejestr.Dla(uprawnienia.Has).ToDictionary(k => k.Kod, StringComparer.Ordinal);
        var kolejnosc = karty.Values.Select(k => (k.Kod, Etykieta: (string?)null)).ToList();
        if (await uklady.RozwiazAsync(PulpitUklad.Zasob, cancellationToken).ConfigureAwait(false) is { } uklad)
        {
            kolejnosc =
            [
                .. UkladOczyszczanie.Lista(uklad.Model, PulpitUklad.Katalog(karty.Values, translator)).Kolumny
                    .Where(k => k.Widoczna).OrderBy(k => k.Kolejnosc).Select(k => (k.Klucz, k.Etykieta)),
            ];
        }

        var kontekst = new KontekstPulpitu(kalendarz.Today(), user.UserId?.Value, uprawnienia.Has);
        var wynik = new List<KartaPulpituDto>();
        foreach (var (kod, etykieta) in kolejnosc)
        {
            var karta = karty[kod];
            TrescKarty? tresc;
            var blad = false;
            try
            {
                tresc = await karta.PobierzAsync(kontekst, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Jedna zepsuta karta (np. z dodatku) nie może zabrać całego pulpitu.
                LogKarta(ex, kod);
                (tresc, blad) = (new TrescKarty([]), true);
            }

            if (tresc is not null)
            {
                var klucz = PulpitUklad.Klucz(kod);
                wynik.Add(new KartaPulpituDto(
                    kod, etykieta ?? translator.T(klucz), karta.Rodzaj, tresc.Podsumowanie, tresc.Pozycje,
                    tresc.Pozycje.Count == 0 && !blad && karta.Rodzaj == RodzajeKart.Lista ? translator.T($"{klucz}.pusto") : null,
                    tresc.Link, tresc.Link is null ? null : translator.T($"{klucz}.link"), blad));
            }
        }

        return wynik;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Karta pulpitu {Kod} zakończyła się błędem")]
    private partial void LogKarta(Exception ex, string kod);
}

/// <summary>Pulpit w mechanizmie układów (ADR-062): karta = kolumna listy. Dzięki temu ma edytor, układ osobisty i firmowy, historię i przywracanie.</summary>
internal sealed class PulpitUklad(RejestrKartPulpitu rejestr, ITranslator translator) : IUkladZasob
{
    public const string Zasob = "pulpit";

    string IUkladZasob.Klucz => Zasob;

    public string Rodzaj => RodzajeUkladu.Lista;

    public string Nazwa => "Pulpit — karty";

    public string WymaganeUprawnienie => UkladySupport.UprawnienieOdczyt;

    public static string Klucz(string kod) => $"pulpit.karta.{kod}";

    public static IReadOnlyList<UkladPoleKatalogDto> Katalog(IEnumerable<IKartaPulpitu> karty, ITranslator translator) =>
        [.. karty.Select(k => new UkladPoleKatalogDto(k.Kod, translator.T(Klucz(k.Kod)), "karta", false, true, false, false))];

    public Task<IReadOnlyList<UkladPoleKatalogDto>> KatalogAsync(ActionContext uprawnienia, CancellationToken cancellationToken) =>
        Task.FromResult(Katalog(rejestr.Dla(uprawnienia.Has), translator));
}

public static class PulpitDependencyInjection
{
    internal static IServiceCollection AddPulpitApplication(this IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assemblies);
        services.Scan(scan => scan
            .FromAssemblies(assemblies.Append(typeof(PulpitDependencyInjection).Assembly).Distinct())
            .AddClasses(c => c.AssignableTo<IKartaPulpitu>(), publicOnly: false)
            .As<IKartaPulpitu>()
            .WithScopedLifetime());
        services.AddScoped<RejestrKartPulpitu>();
        return services;
    }
}
