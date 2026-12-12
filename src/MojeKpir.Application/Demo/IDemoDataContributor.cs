namespace MojeKpir.Application.Demo;

/// <summary>
/// Dostawca danych demo — jeden plik na moduł/plugin (OCP: nowy moduł = nowa klasa, wykrywana skanem assembly).
/// Dane tworzy wyłącznie przez publiczne API (<see cref="DemoContext"/>), więc obowiązują te same uprawnienia, walidacja, izolacja tenanta i audyt.
/// </summary>
public interface IDemoDataContributor
{
    /// <summary>Nazwa do logów i raportu.</summary>
    string Name { get; }

    /// <summary>Kolejność wykonania (rosnąco); zależności między dostawcami przekazuj przez <see cref="DemoContext.Items"/>.</summary>
    int Order { get; }

    Task ContributeAsync(DemoContext context, CancellationToken cancellationToken);
}
