using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.RaportZgodnosci;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>
/// Składa pakiet ZIP z sekcji wskazanych w zleceniu: każda sekcja pisze do swojego katalogu, błąd sekcji nie przerywa pozostałych (pakiet jest wtedy oznaczony jako niekompletny),
/// a manifest z SHA-256 każdego pliku podpisujemy HMAC kluczem losowym, owiniętym kluczem tenanta (ADR-108).
/// </summary>
internal sealed partial class GeneratorPakietuZgodnosci(
    RejestrSekcjiZgodnosci rejestr, IComplianceReportRunner raporty, IRaportZgodnosciJson json, ITenantRepository tenants, IFieldEncryptor encryptor, ITenantContext tenant,
    TimeProvider time, IOptions<RaportZgodnosciOptions> options, ILogger<GeneratorPakietuZgodnosci> logger)
{
    public const string SekcjaAudytu = "audyt";
    public const string MetaHashGlowy = "hashGlowy";
    public const string MetaLancuchPoprawny = "lancuchPoprawny";

    public async Task<WynikRaportuZgodnosci> GenerateAsync(ZlecenieRaportuZgodnosci zlecenie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zlecenie);
        var tenantId = tenant.Current!.Value;
        var firma = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        using var writer = new PakietZgodnosciWriter(options.Value.MaksRozmiarBajtow);
        var sekcje = new List<ManifestSekcjiRaportu>();
        string? hashGlowy = null;
        var lancuchOk = false;

        foreach (var kod in zlecenie.Sekcje)
        {
            var section = rejestr.Find(kod);
            if (section is null)
            {
                sekcje.Add(new ManifestSekcjiRaportu(kod, kod, "blad", "raport_zgodnosci.sekcja_nieznana", [], new Dictionary<string, string>()));
                continue;
            }

            try
            {
                var context = new ComplianceSectionContext(zlecenie.DataOd, zlecenie.DataDo, writer.ForSection(kod), raporty);
                var wynik = await section.BuildAsync(context, cancellationToken).ConfigureAwait(false);
                sekcje.Add(new ManifestSekcjiRaportu(kod, section.LabelKey, wynik.Empty ? "pusta" : "ok", null, wynik.Warnings, wynik.Metadata));
                if (kod == SekcjaAudytu)
                {
                    hashGlowy = wynik.Metadata.GetValueOrDefault(MetaHashGlowy);
                    lancuchOk = wynik.Metadata.GetValueOrDefault(MetaLancuchPoprawny) == "true";
                }
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or PakietZgodnosciLimitException))
            {
                LogSekcja(ex, kod, zlecenie.Id.Value);
                sekcje.Add(new ManifestSekcjiRaportu(kod, section.LabelKey, "blad", "raport_zgodnosci.sekcja_blad", [], new Dictionary<string, string>()));
            }
        }

        var kompletny = sekcje.All(s => s.Status != "blad");
        var teraz = time.GetUtcNow();
        var manifest = new ManifestRaportuZgodnosci(
            FormatPakietuZgodnosci.Wersja, zlecenie.Id.Value, tenantId.Value, firma?.Nazwa ?? string.Empty, zlecenie.DataOd, zlecenie.DataDo, teraz, "UTC", kompletny, sekcje,
            [.. writer.Entries.OrderBy(e => e.Sciezka, StringComparer.Ordinal)]);
        var klucz = RandomNumberGenerator.GetBytes(32);
        var manifestBytes = await writer.AddManifestAsync(json.Serialize(manifest), klucz, cancellationToken).ConfigureAwait(false);
        var liczbaPlikow = writer.Entries.Count;
        var zip = writer.Finish();
        var zaszyfrowanyKlucz = await encryptor.EncryptAsync(Convert.ToBase64String(klucz), RaportZgodnosciSupport.KluczContext(tenantId, zlecenie.Id.Value), cancellationToken).ConfigureAwait(false);
        var nazwa = $"raport-zgodnosci-{zlecenie.DataOd.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{zlecenie.DataDo.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{zlecenie.Id.Value.ToString("N")[..8]}.zip";
        return new WynikRaportuZgodnosci(
            nazwa, zip, FormatPakietuZgodnosci.Sha256Hex(zip), FormatPakietuZgodnosci.Sha256Hex(manifestBytes), hashGlowy, lancuchOk, liczbaPlikow, kompletny, zaszyfrowanyKlucz);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Sekcja {Sekcja} raportu zgodności {RaportId} nie powiodła się")]
    private partial void LogSekcja(Exception ex, string sekcja, Guid raportId);
}
