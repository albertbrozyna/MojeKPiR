using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

internal static class LinkiDokumentow
{
    /// <summary>Adres ekranu dokumentu albo <c>null</c>, gdy osoba nie może go otworzyć.</summary>
    public static string? Dla(string agregat, Guid id, Func<string, bool> maUprawnienie) => agregat switch
    {
        ZakupySupport.Agregat when maUprawnienie("zakupy.odczyt") => $"/zakupy/{id}",
        nameof(Faktura) when maUprawnienie("faktury.odczyt") => $"/faktury/{id}",
        _ => null,
    };

    /// <summary>Część ujęta w dniu zapłaty prowadzi do swojej faktury albo zakupu.</summary>
    public static string? Dla(DokumentDoKsiegowania dokument, Func<string, bool> maUprawnienie) => dokument.CzescDokumentuId is { } calosc
        ? Dla(dokument.Kierunek == KierunekDokumentu.Zakup ? ZakupySupport.Agregat : nameof(Faktura), calosc, maUprawnienie)
        : Dla(dokument.Agregat, dokument.Id, maUprawnienie);
}
