using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.UnitTests.Akcje;

public sealed class ActionResourceExtensionTests
{
    private sealed record Plik(Guid Id);

    private sealed class PlikDescriptor : IActionResourceDescriptor
    {
        public ActionResourceType Describe() => new("plik", "Plik", typeof(Plik), r => ((Plik)r).Id.ToString(), [new ActionDescriptor("pokaz", "Pokaż", null)]);
    }

    private sealed class Extension(string code, params string[] actions) : IActionResourceExtension
    {
        public string ResourceCode => code;

        public IReadOnlyList<ActionDescriptor> Actions { get; } = [.. actions.Select(a => new ActionDescriptor(a, a, "x.y"))];
    }

    [Fact]
    public void Rozszerzenie_dokłada_akcje_do_typu_zasobu_bez_edycji_deskryptora()
    {
        var types = new ActionResourceTypes([new PlikDescriptor()], [new Extension("plik", "zalaczniki"), new Extension("plik", "inna")]);
        types.Find("plik")!.Actions.Select(a => a.Code).ShouldBe(["pokaz", "zalaczniki", "inna"]);
        types.Find(typeof(Plik))!.Actions.Count.ShouldBe(3);
    }

    [Fact]
    public void Rozszerzenie_nieznanego_typu_lub_z_powtorzona_akcja_to_blad_konfiguracji()
    {
        Should.Throw<InvalidOperationException>(() => new ActionResourceTypes([new PlikDescriptor()], [new Extension("brak", "a")]));
        Should.Throw<InvalidOperationException>(() => new ActionResourceTypes([new PlikDescriptor()], [new Extension("plik", "pokaz")]));
    }
}
