using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>
/// WNT, import usług i dostawa rozliczana przez nabywcę: podatek należny i naliczony w tym samym okresie — powstania obowiązku (art. 86 ust. 10 i 10b pkt 2–3).
/// Metoda kasowa nie przesuwa podatku należnego, a odliczenie wymaga wtedy zapłaty (art. 21 ust. 1, art. 86 ust. 10e).
/// </summary>
internal sealed class ZakupZagranicznyVat : IZasadaUjeciaVat
{
    public string Kod => "zakup_zagraniczny";

    public int Priorytet => 4;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) =>
        dokument is { SamoobliczenieNabywcy: true, Korekta: null } && !(metodaKasowa && dokument.Dane.Rejestr == RejestrVat.Zakup);

    public UjecieVat Ustal(DokumentVat dokument) => new(dokument.DataObowiazku);
}

/// <summary>Odliczenie podatku od zakupu zagranicznego przy metodzie kasowej — po zapłacie, bez warunku otrzymania faktury.</summary>
internal sealed class ZakupZagranicznyKasowyVat : IZasadaUjeciaVat
{
    public string Kod => "zakup_zagraniczny_kasowy";

    public int Priorytet => 4;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) =>
        metodaKasowa && dokument is { SamoobliczenieNabywcy: true, Korekta: null, Dane.Rejestr: RejestrVat.Zakup };

    public UjecieVat Ustal(DokumentVat dokument) => new(dokument.DataObowiazku, PowodyOczekiwaniaVat.Zaplata);
}

/// <summary>
/// Korekta zakupu rozliczanego przez nabywcę: okres, w którym zaistniała przyczyna zmiany podstawy (art. 29a ust. 15a i 17, art. 30a ust. 1 i 1a), a podatek
/// naliczony idzie za podstawą (art. 86 ust. 19c).
/// </summary>
internal sealed class KorektaZakupuZagranicznegoVat : IZasadaUjeciaVat
{
    public string Kod => "korekta_zakupu_zagranicznego";

    public int Priorytet => 3;

    public bool Obsluguje(DokumentVat dokument, bool metodaKasowa) => dokument is { SamoobliczenieNabywcy: true, Korekta: not null };

    public UjecieVat Ustal(DokumentVat dokument)
    {
        var dzien = dokument is { Korekta: CharakterPrzyczynyKorekty.Pierwotna } ? dokument.UjeciePierwotnego?.Data ?? dokument.DataObowiazkuPierwotna ?? dokument.Dane.DataWystawienia
            : dokument.Dane.DataWystawienia;
        return dokument.UjeciePierwotnego is { PowodOczekiwania: { } powod } p ? new(p.Data > dzien ? p.Data : dzien, powod) : new(dzien);
    }
}
