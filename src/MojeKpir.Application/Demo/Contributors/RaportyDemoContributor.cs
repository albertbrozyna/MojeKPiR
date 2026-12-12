namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Sprawdza, że raport listy kontrahentów jest gotowy i zwraca dane demo (wykonanie przez API z uprawnieniami właściciela).</summary>
internal sealed class RaportyDemoContributor : IDemoDataContributor
{
    public string Name => "Raporty";

    public int Order => 90;

    public async Task ContributeAsync(DemoContext context, CancellationToken cancellationToken)
    {
        var wiersze = await context.Api.PostCountAsync("/api/v1/raporty/kontrahenci.lista/wykonaj", "wiersze", cancellationToken).ConfigureAwait(false);
        if (wiersze == 0)
        {
            throw new DemoSeedException("Raport kontrahenci.lista nie zwrócił danych demo.");
        }
    }
}
