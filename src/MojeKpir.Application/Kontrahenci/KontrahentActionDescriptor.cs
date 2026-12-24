using MojeKpir.Application.Abstractions.Actions;

namespace MojeKpir.Application.Kontrahenci;

/// <summary>Opis typu zasobu „kontrahent” dla katalogu akcji i dostosowań przycisków (kody zgodne z <see cref="KontrahentActionProvider"/>).</summary>
internal sealed class KontrahentActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        "kontrahent", "Kontrahent", typeof(KontrahentDto), r => ((KontrahentDto)r).Id.ToString(),
        [
            new ActionDescriptor("edytuj", "Edytuj", "kontrahenci.edycja"),
            new ActionDescriptor("archiwizuj", "Archiwizuj", "kontrahenci.edycja"),
            new ActionDescriptor("przywroc", "Przywróć", "kontrahenci.edycja"),
            new ActionDescriptor("dodaj-rachunek", "Dodaj rachunek", "kontrahenci.edycja"),
            new ActionDescriptor(Weryfikacje.WeryfikacjeActionProvider.Wykaz, "weryfikacja.akcja.wykaz", "kontrahenci.weryfikuj"),
            new ActionDescriptor(Weryfikacje.WeryfikacjeActionProvider.Vies, "weryfikacja.akcja.vies", "kontrahenci.weryfikuj"),
        ]);
}
