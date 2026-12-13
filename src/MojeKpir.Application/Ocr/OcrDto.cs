using MojeKpir.Application.Security;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ocr;

/// <summary>Zadanie odczytu danych dokumentu. <c>Szkic</c> tylko w szczegółach i tylko dla gotowego/zaakceptowanego zadania (odszyfrowany na żądanie).</summary>
public sealed record ZadanieOcrDto(
    Guid Id, Guid ZalacznikId, int NumerWersji, string Status, string? Silnik, string? Ekstraktory, string? KodBledu, Guid? KontrahentId,
    DateTimeOffset UtworzonoO, DateTimeOffset? ZakonczonoO, DateTimeOffset? RozstrzygnietoO, DateTimeOffset WygasaO, SzkicDokumentu? Szkic = null)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "zadanie-ocr";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ZadanieOcrDto Z(ZadanieOcr z, SzkicDokumentu? szkic = null) => new(
        z.Id.Value, z.ZalacznikId, z.NumerWersji, z.Status.ToString(), z.Silnik, z.Ekstraktory, z.KodBledu, z.KontrahentId,
        z.UtworzonoO, z.ZakonczonoO, z.RozstrzygnietoO, z.WygasaO, szkic);
}

public sealed record SilnikOcrDto(string Kod, bool Dostepny, int Priorytet);

public sealed record EkstraktorOcrDto(string Kod, int Priorytet);

/// <summary>Co potrafi bieżąca instalacja: silniki (z informacją o dostępności), ekstraktory i limity.</summary>
public sealed record MozliwosciOcrDto(
    bool Wlaczony, IReadOnlyList<SilnikOcrDto> Silniki, IReadOnlyList<EkstraktorOcrDto> Ekstraktory, long MaksRozmiarBajtow, int MaksStron, int RetencjaDni);

internal static class OcrSupport
{
    public const string PurposeWynik = "ocr-wynik";
    public const string TypPdf = "application/pdf";

    public static readonly IReadOnlySet<string> ObslugiwaneTypy = new HashSet<string>(StringComparer.Ordinal) { "application/pdf", "image/png", "image/jpeg" };

    public static readonly Error NieIstnieje = Error.NotFound("ocr.nie_istnieje", "Zadanie odczytu nie istnieje.");
    public static readonly Error ZalacznikNieIstnieje = Error.NotFound("ocr.zalacznik_nie_istnieje", "Załącznik lub jego wersja nie istnieje.");
    public static readonly Error Wylaczony = Error.BusinessRule("ocr.wylaczony", "Odczyt danych z dokumentów jest wyłączony w tej instalacji.");
    public static readonly Error BrakSilnika = Error.BusinessRule("ocr.brak_silnika", "Brak skonfigurowanego silnika odczytu dla tego typu pliku (zob. docs/OCR.md).");
    public static readonly Error TypNieobslugiwany = Error.Validation("ocr.typ_nieobslugiwany", "Odczyt danych działa dla PDF, PNG i JPEG.");
    public static readonly Error ZaDuzy = Error.Validation("ocr.za_duzy", "Plik przekracza limit rozmiaru odczytu danych.");
    public static readonly Error Wirus = Error.BusinessRule("ocr.wirus", "Plik oznaczony przez skaner jako zainfekowany nie jest odczytywany.");
    public static readonly Error Limit = Error.BusinessRule("ocr.limit_zadan", "Zbyt wiele zadań odczytu w toku — poczekaj na zakończenie poprzednich.");

    public static Error BrakUprawnienia(string kod) => Error.Forbidden("ocr.brak_uprawnienia", $"Brak uprawnienia {kod}.");

    public static EncryptionContext Kontekst(Domain.SharedKernel.Primitives.TenantId tenant, Guid zadanieId) => new(tenant, PurposeWynik, zadanieId.ToString());
}
