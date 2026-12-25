using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

internal sealed class RoznicaKsefActionProvider : IActionProvider<RoznicaKsefDto>
{
    public IEnumerable<ActionDefinition> GetActions(RoznicaKsefDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var baza = $"/api/v1/ksef/uzgodnienie/{resource.Id}";
        var otwarta = resource.Stan == UzgodnienieSupport.Otwarta;
        if (resource is { Regula: "zakup_do_powiazania", ZakupKsefId: { } zakup })
        {
            yield return new ActionDefinition(new ResourceAction("powiaz", "ksef.akcja.roznica_powiaz", "POST", $"/api/v1/ksef/zakupy/{zakup}/powiaz"), "ksef.import");
        }

        yield return new ActionDefinition(new ResourceAction("wyjasnij", "ksef.akcja.roznica_wyjasnij", "POST", $"{baza}/wyjasnij"), "ksef.uzgodnienia", otwarta ? null : "ksef.roznica_wyjasniona");
        yield return new ActionDefinition(new ResourceAction("cofnij", "ksef.akcja.roznica_cofnij", "POST", $"{baza}/cofnij"), "ksef.uzgodnienia", otwarta ? "ksef.roznica_nie_wyjasniona" : null);
    }
}

internal sealed class RoznicaKsefActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        UzgodnienieSupport.TypZasobu, "KSeF — różnica w uzgodnieniu", typeof(RoznicaKsefDto), r => ((RoznicaKsefDto)r).Id,
        [
            new ActionDescriptor("powiaz", "Powiąż z dokumentem", "ksef.import"), new ActionDescriptor("wyjasnij", "Oznacz jako wyjaśnioną", "ksef.uzgodnienia"),
            new ActionDescriptor("cofnij", "Cofnij wyjaśnienie", "ksef.uzgodnienia"),
        ]);
}
