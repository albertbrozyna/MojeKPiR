using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;

namespace MojeKpir.Application.UnitTests.Metadata;

public sealed class FormMetadataCatalogTests
{
    private sealed class Zasob;

    private sealed class Dostawca(params FieldMetadata[] pola) : IFieldMetadataProvider<Zasob>
    {
        public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<Zasob> context) => pola;
    }

    private static FieldMetadata Pole(string nazwa, int kolejnosc) => new(nazwa, FieldTypes.Text, nazwa, kolejnosc);

    private static FormMetadataCatalog Katalog(params IFieldMetadataProvider<Zasob>[] dostawcy)
    {
        var services = new ServiceCollection();
        foreach (var d in dostawcy)
        {
            services.AddSingleton(d);
        }

        return new FormMetadataCatalog(services.BuildServiceProvider());
    }

    private static readonly FormMetadataContext<Zasob> Kontekst = new(null, new ActionContext(new HashSet<string>()));

    [Fact]
    public void Wielu_dostawcow_jest_scalanych_i_sortowanych_wg_kolejnosci()
    {
        var katalog = Katalog(new Dostawca(Pole("b", 20), Pole("a", 10)), new Dostawca(Pole("c", 15)));
        katalog.Fields(Kontekst).Select(f => f.Name).ShouldBe(["a", "c", "b"]);
    }

    [Fact]
    public void Zduplikowana_nazwa_pola_jest_bledem()
    {
        var katalog = Katalog(new Dostawca(Pole("a", 1)), new Dostawca(Pole("a", 2)));
        Should.Throw<InvalidOperationException>(() => katalog.Fields(Kontekst)).Message.ShouldContain("'a'");
    }

    [Fact]
    public void Brak_dostawcow_daje_pusta_liste() => Katalog().Fields(Kontekst).ShouldBeEmpty();
}
