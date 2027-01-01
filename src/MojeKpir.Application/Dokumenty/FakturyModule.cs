using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Application.Dokumenty;

/// <summary>
/// Moduł faktur sprzedaży VAT (etap 05a-2, ADR-073). Handlery, walidatory, akcje, metadane, układy, pola własne i reguły dochodzą ze skanowania assembly;
/// tu rejestr typów dokumentów (nowy typ = nowa implementacja <see cref="IDocumentTypeDefinition"/> rejestrowana tak samo, także w pluginie) i usługi pomocnicze.
/// </summary>
public sealed class FakturyModule : IModule
{
    public string Name => "Faktury";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaVatTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaKorygujacaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaZaliczkowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, FakturaKoncowaTypDokumentu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IDocumentTypeDefinition, ProformaTypDokumentu>());
        services.TryAddSingleton<RejestrTypowDokumentow>();
        services.TryAddScoped<FakturyDoKsiegowania>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IZrodloDokumentowKsiegowania, FakturyDoKsiegowania>());
        services.AddScoped<ZaliczkiZamowieniaService>();
        services.AddScoped<SzkicZDokumentu>();
        services.AddScoped<KursFakturyService>();
        services.AddScoped<FakturaBudowniczy>();
        services.AddScoped<OstrzezeniaFaktury>();
        services.AddScoped<WystawianieFaktur>();
        services.AddScoped<FakturaSlownikiKontekst>();

        // Wydruk i wysyłka (05d, ADR-028/088): sekcja lub kolumna z pluginu rejestruje się tak samo.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaNaglowek>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaKsef>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaStrony>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaKorekta>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaPozycje>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaZaliczki>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaPodsumowanie>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaAdnotacje>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaPlatnosc>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaUwagi>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ISekcjaWydrukuFaktury, SekcjaPolaWlasne>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaLp>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaNazwa>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaPkwiu>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaCn>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaIlosc>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaJednostka>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaCena>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaStawka>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaWartosc>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IKolumnaPozycjiFaktury, KolumnaVat>());
        services.AddSingleton<RejestrWydrukuFaktury>();
        services.AddScoped<PdfFakturyService>();
        services.AddScoped<UstawieniaWydrukowService>();
        services.AddScoped<WydrukiMetadane>();
        services.AddScoped<IWlascicielZalacznika, FirmaWlascicielZalacznikow>();
        services.AddScoped<IActionResourceExtension, WydrukFakturyActionExtension>();
        services.AddScoped<IWlascicielZalacznika, ZakupWlascicielZalacznikow>();
        services.AddScoped<IWlascicielZalacznika, FakturaWlascicielZalacznikow>();
        services.AddScoped<IActionResourceExtension, ZakupZalacznikiActionExtension>();
        services.AddScoped<IActionResourceExtension, FakturaZalacznikiActionExtension>();
    }
}
