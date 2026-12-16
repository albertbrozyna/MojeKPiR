using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Akcje;

/// <summary>
/// Tłumaczy etykiety akcji i powody blokady w języku żądania (ADR-064): wartość będąca kluczem katalogu (np. <c>kpir.akcja.storno</c>) staje się tekstem,
/// a zwykły tekst i słownik języków przechodzą bez zmian. Dostawca akcji deklaruje więc klucz, nie twardy tekst.
/// </summary>
internal sealed class TlumaczenieEtykietAkcji(ITranslator translator) : IActionCustomizer
{
    public Task<IReadOnlyList<ResourceAction>> CustomizeAsync(string resourceType, IReadOnlyList<ResourceAction> actions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actions);
        IReadOnlyList<ResourceAction> przetlumaczone = [.. actions.Select(a => a with
        {
            Label = translator.Label(a.Label),
            DisabledReason = a.DisabledReason is null ? null : translator.Label(a.DisabledReason),
        })];
        return Task.FromResult(przetlumaczone);
    }
}
