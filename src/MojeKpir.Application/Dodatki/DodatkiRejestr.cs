using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Plugins;
using MojeKpir.Extensions.Ui;

namespace MojeKpir.Application.Dodatki;

/// <summary>Ekran dodatku w rejestrze: identyfikator dodatku (z manifestu pluginu albo nazwy assembly) + deklaracja (ADR-069).</summary>
public sealed record EkranDodatku(string Dodatek, AddonScreen Ekran)
{
    /// <summary>Klucz zasobu układu (ADR-062) — edytor „Dostosuj widok” działa dla każdego ekranu dodatku.</summary>
    public string ZasobUkladu => $"dodatek.{Dodatek}.{Ekran.Id}";

    /// <summary>Ścieżka SPA ogólnej trasy ekranów dodatków.</summary>
    public string Sciezka => $"/dodatki/{Dodatek}/{Ekran.Id}";

    public string UprawnienieZapisu => Ekran.WritePermission ?? Ekran.Permission;
}

/// <summary>Deklaracja odrzucona przy starcie (widoczna dla administratora w <c>GET /api/v1/dodatki</c>).</summary>
public sealed record OdrzuconyEkran(string Dodatek, string? Ekran, string Powod);

/// <summary>
/// Rejestr ekranów dodatków budowany przy starcie z implementacji <see cref="IAddonScreenProvider"/> w assembly modułów i pluginów.
/// Błędna deklaracja nie zatrzymuje hosta — ekran jest pomijany z powodem (jak plugin w <c>PluginLoader</c>).
/// </summary>
public sealed class DodatkiRejestr
{
    private const int MaksKluczUkladu = 64;

    private DodatkiRejestr(IReadOnlyList<EkranDodatku> ekrany, IReadOnlyList<OdrzuconyEkran> odrzucone)
    {
        Ekrany = ekrany;
        Odrzucone = odrzucone;
    }

    public IReadOnlyList<EkranDodatku> Ekrany { get; }

    public IReadOnlyList<OdrzuconyEkran> Odrzucone { get; }

    public EkranDodatku? Znajdz(string? dodatek, string? ekran) =>
        Ekrany.FirstOrDefault(e => string.Equals(e.Dodatek, dodatek, StringComparison.Ordinal) && string.Equals(e.Ekran.Id, ekran, StringComparison.Ordinal));

    /// <summary>Identyfikator dodatku dla assembly: id z manifestu załadowanego pluginu, a dla modułów wbudowanych — nazwa assembly małymi literami.</summary>
    public static string IdDodatku(Assembly assembly, PluginRegistry? pluginy)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return pluginy?.Reports.FirstOrDefault(r => r.Assembly == assembly)?.Id
            ?? (assembly.GetName().Name ?? "dodatek").ToLowerInvariant();
    }

    public static DodatkiRejestr Zbuduj(IEnumerable<Assembly> assemblies, PluginRegistry? pluginy)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var ekrany = new List<EkranDodatku>();
        var odrzucone = new List<OdrzuconyEkran>();
        foreach (var assembly in assemblies.Distinct())
        {
            var dodatek = IdDodatku(assembly, pluginy);
            var zDodatku = new List<AddonScreen>();
            foreach (var typ in assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(IAddonScreenProvider).IsAssignableFrom(t)))
            {
                try
                {
                    zDodatku.AddRange(((IAddonScreenProvider)Activator.CreateInstance(typ)!).Screens);
                }
                catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException or InvalidOperationException or ArgumentException)
                {
                    odrzucone.Add(new OdrzuconyEkran(dodatek, null, $"{typ.Name}: {ex.GetType().Name} (wymagany publiczny konstruktor bezparametrowy)"));
                }
            }

            Waliduj(dodatek, zDodatku, ekrany, odrzucone);
        }

        return new DodatkiRejestr([.. ekrany.OrderBy(e => e.Dodatek, StringComparer.Ordinal).ThenBy(e => e.Ekran.Id, StringComparer.Ordinal)], odrzucone);
    }

    private static void Waliduj(string dodatek, List<AddonScreen> deklaracje, List<EkranDodatku> ekrany, List<OdrzuconyEkran> odrzucone)
    {
        var poprawne = new List<AddonScreen>();
        foreach (var ekran in deklaracje)
        {
            var blad = ekran?.Validate();
            if (ekran is null || blad is not null)
            {
                odrzucone.Add(new OdrzuconyEkran(dodatek, ekran?.Id, blad ?? "pusta deklaracja"));
            }
            else if (poprawne.Any(p => p.Id == ekran.Id))
            {
                odrzucone.Add(new OdrzuconyEkran(dodatek, ekran.Id, "duplikat identyfikatora ekranu"));
            }
            else if (new EkranDodatku(dodatek, ekran).ZasobUkladu.Length > MaksKluczUkladu)
            {
                odrzucone.Add(new OdrzuconyEkran(dodatek, ekran.Id, $"klucz układu dłuższy niż {MaksKluczUkladu} znaków — skróć id dodatku lub ekranu"));
            }
            else
            {
                poprawne.Add(ekran);
            }
        }

        foreach (var ekran in poprawne)
        {
            var cel = ekran.FormScreen ?? ekran.ListScreen;
            var rodzajCelu = ekran.FormScreen is not null ? AddonScreenKinds.Form : AddonScreenKinds.List;
            if (cel is not null && !poprawne.Any(p => p.Id == cel && p.Kind == rodzajCelu))
            {
                odrzucone.Add(new OdrzuconyEkran(dodatek, ekran.Id, $"wskazany ekran '{cel}' nie istnieje w dodatku albo ma inny rodzaj"));
                continue;
            }

            ekrany.Add(new EkranDodatku(dodatek, ekran));
        }
    }
}

public static class DodatkiDependencyInjection
{
    /// <summary>Rejestr ekranów, zasoby układów ekranów i magazyn danych dodatków (ADR-069).</summary>
    public static IServiceCollection AddDodatkiApplication(this IServiceCollection services, IEnumerable<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        // PluginRegistry jest rejestrowany instancją przed AddApplication (Program.cs); bez niego wszystkie assembly traktujemy jak wbudowane.
        var pluginy = services.LastOrDefault(d => d.ServiceType == typeof(PluginRegistry))?.ImplementationInstance as PluginRegistry;
        var rejestr = DodatkiRejestr.Zbuduj(assemblies, pluginy);
        services.AddSingleton(rejestr);

        // Skan assembly (Scrutor) rejestruje każdą klasę IUkladZasob z konstruktora — zasób ekranu dodatku tworzymy fabryką per ekran.
        foreach (var skanowany in services.Where(d => d.ImplementationType == typeof(EkranDodatkuUklad)).ToList())
        {
            services.Remove(skanowany);
        }

        foreach (var ekran in rejestr.Ekrany)
        {
            services.AddScoped<UkladyUI.IUkladZasob>(sp => new EkranDodatkuUklad(ekran, sp.GetService<Tlumaczenia.ITranslator>()));
        }

        services.AddScoped<Extensions.Data.IAddonDataStore, MagazynDodatkow>();
        return services;
    }
}
