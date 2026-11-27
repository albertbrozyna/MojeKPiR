using System.Text;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;

namespace MojeKpir.Architecture.Tests;

/// <summary>Katalog uprawnień rdzenia, szablony ról (konwencje ADR-016) i generowany snapshot <c>docs/PERMISSIONS.md</c>.</summary>
public sealed class PermissionCatalogTests
{
    private sealed class Provider(string modul, params PermissionDefinition[] definitions) : IPermissionProvider
    {
        public string Modul => modul;

        public IEnumerable<PermissionDefinition> Permissions => definitions;
    }

    private static T[] Instances<T>() =>
        [.. typeof(ITenantScoped).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(T).IsAssignableFrom(t))
            .Select(t => (T)Activator.CreateInstance(t)!)];

    private static PermissionCatalog Core() => new(Instances<IPermissionProvider>());

    [Fact]
    public void Konflikt_kodu_zly_format_i_zasob_obcego_modulu_to_blad_startu()
    {
        var a = new PermissionDefinition("faktury", "odczyt", "x");
        Should.Throw<InvalidOperationException>(() => new PermissionCatalog([new Provider("A", a), new Provider("A", a)]));
        Should.Throw<InvalidOperationException>(() => new PermissionCatalog([new Provider("A", new PermissionDefinition("Faktury", "odczyt", "x"))]));
        Should.Throw<InvalidOperationException>(() => new PermissionCatalog([new Provider("A", a), new Provider("B", new PermissionDefinition("faktury", "zatwierdz", "x"))]));
        Should.NotThrow(() => new PermissionCatalog([new Provider("A", a), new Provider("B", new PermissionDefinition("kontrahenci", "odczyt", "x"))]));
    }

    [Fact]
    public void Szablony_ról_wyliczaja_uprawnienia_z_konwencji()
    {
        var catalog = new PermissionCatalog(
        [
            new Provider("T",
                new PermissionDefinition("a", "odczyt", "x"),
                new PermissionDefinition("a", "edytuj", "x"),
                new PermissionDefinition("b", "odczyt", "x"),
                new PermissionDefinition("b", "admin", "x", PermissionTags.TylkoWlasciciel),
                new PermissionDefinition("c", "audyt", "x", PermissionTags.DlaAudytora)),
        ]);
        var templates = Instances<IRoleTemplate>().ToDictionary(t => t.Kod);

        templates[SystemRoles.Owner].Select(catalog).ShouldBe(["a.edytuj", "a.odczyt", "b.admin", "b.odczyt", "c.audyt"], ignoreOrder: true);
        templates[SystemRoles.Accountant].Select(catalog).ShouldBe(["a.edytuj", "a.odczyt", "b.odczyt", "c.audyt"], ignoreOrder: true);
        templates[SystemRoles.Viewer].Select(catalog).ShouldBe(["a.odczyt", "b.odczyt"], ignoreOrder: true);
        templates[SystemRoles.Auditor].Select(catalog).ShouldBe(["a.odczyt", "b.odczyt", "c.audyt"], ignoreOrder: true);
    }

    [Fact]
    public void Docs_PERMISSIONS_odpowiada_katalogowi()
    {
        var catalog = Core();
        var templates = Instances<IRoleTemplate>().ToDictionary(t => t.Kod);
        string Mark(string role, string code) => templates[role].Select(catalog).Contains(code) ? "✓" : "—";

        var sb = new StringBuilder();
        sb.AppendLine("# Uprawnienia i mapowanie ról");
        sb.AppendLine();
        sb.AppendLine("Plik generowany testem `PermissionCatalogTests` z implementacji `IPermissionProvider` modułów (`UPDATE_SNAPSHOTS=1` odświeża). Nie edytować ręcznie.");
        sb.AppendLine();
        sb.AppendLine("Format uprawnień: `{zasob}.{akcja}` (ADR-016). Deny by default. Role systemowe per tenant są szablonami wyliczanymi z katalogu:");
        sb.AppendLine("Owner = cały katalog; Accountant = wszystko poza `[TylkoWlasciciel]`; Viewer = `*.odczyt`; Auditor = `*.odczyt` + `[DlaAudytora]`.");
        sb.AppendLine("Uprawnienie globalne `firma.utworz` (każdy zalogowany) nie należy do katalogu.");
        sb.AppendLine();
        sb.AppendLine("| Uprawnienie | Moduł | Opis | Owner | Accountant | Viewer | Auditor |");
        sb.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var d in catalog.All)
        {
            sb.AppendLine(System.Globalization.CultureInfo.InvariantCulture, $"| `{d.Kod}` | {catalog.ModulOf(d.Kod)} | {d.Opis} | {Mark("Owner", d.Kod)} | {Mark("Accountant", d.Kod)} | {Mark("Viewer", d.Kod)} | {Mark("Auditor", d.Kod)} |");
        }

        var path = Path.Combine(RepositoryRoot.Path, "docs", "PERMISSIONS.md");
        var actual = sb.ToString().ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(path, actual);
        }

        File.ReadAllText(path).ReplaceLineEndings("\n").ShouldBe(actual, "docs/PERMISSIONS.md jest nieaktualny — uruchom testy z UPDATE_SNAPSHOTS=1");
    }
}
