using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Validation;

namespace MojeKpir.Application.UnitTests.Messaging;

public sealed class CatalogPagingValidationTests
{
    public sealed record Doc(bool Locked);

    internal sealed class DocActions : IActionProvider<Doc>
    {
        public IEnumerable<ActionDefinition> GetActions(Doc resource)
        {
            yield return new ActionDefinition(new ResourceAction("view", "Pokaż", "GET", "/d"));
            yield return new ActionDefinition(new ResourceAction("edit", "Edytuj", "PUT", "/d"), "doc.edit", resource.Locked ? "Dokument zablokowany." : null);
            yield return new ActionDefinition(new ResourceAction("delete", "Usuń", "DELETE", "/d"), "doc.delete");
        }
    }

    private static IActionCatalog Catalog()
    {
        var services = new ServiceCollection();
        services.AddScoped<IActionProvider<Doc>, DocActions>();
        services.AddScoped<IActionCatalog>(sp => (IActionCatalog)Activator.CreateInstance(
            typeof(IActionCatalog).Assembly.GetType("MojeKpir.Application.Abstractions.Actions.ActionCatalog")!, sp)!);
        return services.BuildServiceProvider().GetRequiredService<IActionCatalog>();
    }

    [Fact]
    public void Actions_without_permission_are_disabled_with_reason()
    {
        var actions = Catalog().For(new Doc(false), new ActionContext(new HashSet<string> { "doc.edit" }));

        actions.Select(a => a.Id).ShouldBe(["view", "edit", "delete"]);
        actions[0].Enabled.ShouldBeTrue();
        actions[1].Enabled.ShouldBeTrue();
        actions[2].Enabled.ShouldBeFalse();
        actions[2].DisabledReason.ShouldBe("Brak uprawnienia.");
    }

    [Fact]
    public void State_block_overrides_permission()
    {
        var actions = Catalog().For(new Doc(true), new ActionContext(new HashSet<string> { "doc.edit" }));
        actions[1].Enabled.ShouldBeFalse();
        actions[1].DisabledReason.ShouldBe("Dokument zablokowany.");
    }

    [Theory]
    [InlineData(null, 25)]
    [InlineData(0, 1)]
    [InlineData(500, 100)]
    [InlineData(40, 40)]
    public void PageRequest_limit_is_clamped(int? limit, int expected) => new PageRequest(limit).Limit.ShouldBe(expected);

    [Fact]
    public void PageRequest_blank_cursor_is_null() => new PageRequest(10, "  ").Cursor.ShouldBeNull();

    [Fact]
    public void SortSpec_parses_against_whitelist()
    {
        var allowed = new HashSet<string> { "nazwa", "data" };

        var ok = SortSpec.Parse("nazwa,-Data", allowed);
        ok.Value.Fields.ShouldBe([new SortField("nazwa", false), new SortField("data", true)]);

        SortSpec.Parse("haslo", allowed).Error.Code.ShouldBe("sort.pole");
        SortSpec.Parse(null, allowed).Value.Fields.ShouldBeEmpty();
        SortSpec.Parse("", allowed, new SortField("data", true)).Value.Fields.Count.ShouldBe(1);
    }

    private sealed record Form(string? Nip, string? Iban, string? Regon, string? Name);

    private sealed class FormValidator : AbstractValidator<Form>
    {
        public FormValidator()
        {
            RuleFor(x => x.Nip).MustBeValidNip();
            RuleFor(x => x.Iban).MustBeValidIban();
            RuleFor(x => x.Regon).MustBeValidRegon();
            RuleFor(x => x.Name).MaxLengthSafe(5);
        }
    }

    [Fact]
    public async Task Common_rules_validate_value_objects()
    {
        var v = new FormValidator();
        (await v.ValidateAsync(new Form("5260250274", "PL61109010140000071219812874", "123456785", "ok"), TestContext.Current.CancellationToken)).IsValid.ShouldBeTrue();

        var bad = await v.ValidateAsync(new Form("1", "x", "1", "za długie"), TestContext.Current.CancellationToken);
        bad.Errors.Count.ShouldBe(4);
    }
}
