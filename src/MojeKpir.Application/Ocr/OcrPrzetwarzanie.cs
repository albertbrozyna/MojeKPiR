using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Ocr;

/// <summary>
/// Worker zadania odczytu (zdarzenie z outboxa): załącznik → silnik tekstu → ekstraktory → szkic zaszyfrowany DEK tenanta. Zawartość pliku jest niezaufana:
/// limity rozmiaru, stron, linii i czasu; błędy plików są trwałe (status <c>Blad</c> z kodem), wyjątki infrastruktury wracają do outboxa (ponowienie z backoffem).
/// Brak ruchu sieciowego; do dziennika trafiają wyłącznie identyfikatory i kody.
/// </summary>
internal sealed partial class OcrPrzetwarzanieHandler(
    ITenantContext tenant, IZadanieOcrRepository zadania, IZalacznikRepository zalaczniki, ZalacznikiContent tresci, RejestrSilnikowOcr silniki,
    RejestrEkstraktorowOcr ekstraktory, IFieldEncryptor encryptor, ISzkicSerializer serializer, IOptions<OcrOptions> options, TimeProvider time, ILogger<OcrPrzetwarzanieHandler> logger)
    : IEventHandler<ZadanieOcrZaplanowane>
{
    public async Task Handle(ZadanieOcrZaplanowane domainEvent, CancellationToken cancellationToken)
    {
        var tenantId = new TenantId(domainEvent.TenantId);
        await tenant.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (await zadania.GetAsync(new ZadanieOcrId(domainEvent.ZadanieId), cancellationToken).ConfigureAwait(false) is not { } z || !z.Otwarte)
        {
            return;
        }

        z.Rozpocznij();
        var teraz = time.GetUtcNow();
        try
        {
            var wynik = await PrzetworzAsync(z, tenantId, cancellationToken).ConfigureAwait(false);
            if (wynik.Kod is not null)
            {
                LogBlad(z.Id.Value, wynik.Kod);
                z.ZapiszBlad(wynik.Kod, teraz);
                return;
            }

            z.ZapiszWynik(wynik.Silnik!, wynik.Ekstraktory!, wynik.Koperta!, teraz);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogBlad(z.Id.Value, "ocr.timeout");
            z.ZapiszBlad("ocr.timeout", teraz);
        }
    }

    private sealed record WynikPrzetwarzania(string? Kod, string? Silnik, string? Ekstraktory, string? Koperta)
    {
        public static WynikPrzetwarzania Blad(string kod) => new(kod, null, null, null);
    }

    private async Task<WynikPrzetwarzania> PrzetworzAsync(ZadanieOcr z, TenantId tenantId, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var zalacznik = await zalaczniki.GetAsync(new ZalacznikId(z.ZalacznikId), cancellationToken).ConfigureAwait(false);
        var wersja = zalacznik?.Wersje.FirstOrDefault(w => w.Numer == z.NumerWersji);
        if (zalacznik is null || zalacznik.Usuniety || wersja is null)
        {
            return WynikPrzetwarzania.Blad("ocr.zalacznik_nie_istnieje");
        }

        if (wersja.StatusSkanu == StatusSkanu.Zainfekowany)
        {
            return WynikPrzetwarzania.Blad("ocr.wirus");
        }

        if (!OcrSupport.ObslugiwaneTypy.Contains(wersja.TypTresci))
        {
            return WynikPrzetwarzania.Blad("ocr.typ_nieobslugiwany");
        }

        if (wersja.Rozmiar > o.MaksRozmiarBajtow)
        {
            return WynikPrzetwarzania.Blad("ocr.za_duzy");
        }

        var otwarty = await tresci.OtworzAsync(wersja, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return WynikPrzetwarzania.Blad("ocr.brak_pliku");
        }

        byte[] bajty;
        await using (otwarty.Value.ConfigureAwait(false))
        {
            using var bufor = new MemoryStream();
            await otwarty.Value.CopyToAsync(bufor, cancellationToken).ConfigureAwait(false);
            if (bufor.Length > o.MaksRozmiarBajtow)
            {
                return WynikPrzetwarzania.Blad("ocr.za_duzy");
            }

            bajty = bufor.ToArray();
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(o.TimeoutSekundy, 1, 600)));
        var wejscie = new WejscieOcr(bajty, wersja.TypTresci, Math.Clamp(o.MaksStron, 1, 500), o.Jezyk);
        TekstDokumentu? tekst = null;
        string? ostatniBlad = null;
        foreach (var silnik in silniki.Kandydaci(wersja.TypTresci))
        {
            try
            {
                tekst = await silnik.RozpoznajAsync(wejscie, limit.Token).ConfigureAwait(false);
                break;
            }
            catch (OcrException ex)
            {
                ostatniBlad = ex.Kod;
            }
        }

        if (tekst is null)
        {
            return WynikPrzetwarzania.Blad(ostatniBlad ?? "ocr.brak_silnika");
        }

        var ostrzezenia = new List<string>();
        if (tekst.Linie.Count > o.MaksLinii)
        {
            tekst = tekst with { Linie = [.. tekst.Linie.Take(o.MaksLinii)] };
            ostrzezenia.Add("ocr.tekst_obciety");
        }

        if (tekst.Linie.Count == 0)
        {
            return WynikPrzetwarzania.Blad("ocr.pusty_tekst");
        }

        var wyniki = new List<IReadOnlyDictionary<string, PoleSzkicu>>();
        var uzyte = new List<string>();
        foreach (var e in ekstraktory.Wszystkie)
        {
            try
            {
                wyniki.Add(await e.WyodrebnijAsync(tekst, limit.Token).ConfigureAwait(false));
                uzyte.Add(e.Kod);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Ekstraktor (także z pluginu) nie może zepsuć zadania: pomijamy jego wynik, w dzienniku tylko typ wyjątku.
                LogEkstraktor(z.Id.Value, e.Kod, ex.GetType().Name);
                ostrzezenia.Add("ocr.ekstraktor_blad:" + e.Kod);
            }
        }

        var szkic = SzkicLogika.Zloz(wyniki, ostrzezenia);
        var koperta = await encryptor.EncryptAsync(serializer.Serializuj(szkic), OcrSupport.Kontekst(tenantId, z.Id.Value), cancellationToken).ConfigureAwait(false);
        return new WynikPrzetwarzania(null, tekst.Silnik, string.Join(',', uzyte), koperta);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Zadanie odczytu {ZadanieId} zakończone błędem {Kod}")]
    private partial void LogBlad(Guid zadanieId, string kod);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ekstraktor {Kod} zadania {ZadanieId} zgłosił wyjątek {Typ}")]
    private partial void LogEkstraktor(Guid zadanieId, string kod, string typ);
}
