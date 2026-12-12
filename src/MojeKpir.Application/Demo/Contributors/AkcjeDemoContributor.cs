namespace MojeKpir.Application.Demo.Contributors;

/// <summary>Przykładowe dostosowania akcji firmy (etykieta, ikona, grupa, kolejność) — pokazują konfigurowalność przycisków bez zmiany kodu.</summary>
internal sealed class AkcjeDemoContributor : IDemoDataContributor
{
    public string Name => "Dostosowania akcji";

    public int Order => 30;

    public Task ContributeAsync(DemoContext context, CancellationToken cancellationToken) =>
        context.Api.PostAsync(
            "/api/v1/akcje/dostosowania",
            new
            {
                zakres = "firma",
                typZasobu = "kontrahent",
                kodAkcji = "edytuj",
                dane = new { ukryta = false, etykieta = "Edytuj dane kontrahenta", kolejnosc = -10, grupa = (string?)null, ikona = "edit", potwierdzenie = (string?)null, skrot = "Ctrl+E", styl = (string?)null },
            },
            cancellationToken);
}
