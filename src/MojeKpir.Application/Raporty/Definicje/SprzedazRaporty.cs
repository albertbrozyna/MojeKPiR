using MojeKpir.Application.Raporty.Zrodla;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Sprzedaż według pozycji katalogu (pozycje spoza katalogu — według nazwy z faktury); korekty zmniejszają ilość i kwoty.</summary>
internal sealed class SprzedazKatalogRaport(WykonawcaRaportu wykonawca, ITranslator translator) : RaportZeZrodla(wykonawca)
{
    public override string Code => "sprzedaz.katalog";

    public override string Name => translator.T($"raport.{Code}.nazwa");

    public override string Description => translator.T($"raport.{Code}.opis");

    protected override DefinicjaRaportu Definicja { get; } = new(
        PozycjeFakturZrodlo.Kod,
        [
            new("kodKatalogu"), new("towar"), new("jednostka"), new("ilosc", FunkcjeRaportu.Suma), new("nettoPln", FunkcjeRaportu.Suma), new("vatPln", FunkcjeRaportu.Suma),
            new("bruttoPln", FunkcjeRaportu.Suma),
        ],
        Sortowanie: [new(4, Malejaco: true), new(1)]);

    public override bool IsAvailable(Func<string, bool> hasPermission) => base.IsAvailable(hasPermission) && hasPermission("katalog.odczyt");
}

/// <summary>Sprzedaż według kontrahenta w złotych.</summary>
internal sealed class SprzedazKontrahenciRaport(WykonawcaRaportu wykonawca, ITranslator translator) : RaportZeZrodla(wykonawca)
{
    public override string Code => "sprzedaz.kontrahenci";

    public override string Name => translator.T($"raport.{Code}.nazwa");

    public override string Description => translator.T($"raport.{Code}.opis");

    protected override DefinicjaRaportu Definicja { get; } = new(
        FakturyZrodlo.Kod,
        [
            new("kontrahent"), new("nip"), new("numer", FunkcjeRaportu.Liczba), new("nettoPln", FunkcjeRaportu.Suma), new("vatPln", FunkcjeRaportu.Suma), new("bruttoPln", FunkcjeRaportu.Suma),
        ],
        Sortowanie: [new(3, Malejaco: true), new(0)]);
}
