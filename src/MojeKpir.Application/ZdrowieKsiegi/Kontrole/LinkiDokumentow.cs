using MojeKpir.Application.Dokumenty;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

internal static class LinkiDokumentow
{
    /// <summary>Adres ekranu dokumentu albo <c>null</c>, gdy osoba nie może go otworzyć.</summary>
    public static string? Dla(string agregat, Guid id, Func<string, bool> maUprawnienie) => agregat switch
    {
        ZakupySupport.Agregat when maUprawnienie("zakupy.odczyt") => $"/zakupy/{id}",
        nameof(Domain.Dokumenty.Faktura) when maUprawnienie("faktury.odczyt") => $"/faktury/{id}",
        _ => null,
    };
}
