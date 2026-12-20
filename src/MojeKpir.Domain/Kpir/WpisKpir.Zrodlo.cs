using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

/// <summary>Pochodzenie zapisu z dokumentu źródłowego (auto-księgowanie 07a-2, ADR-074).</summary>
public sealed partial class WpisKpir
{
    public const int MaksymalnaDlugoscReguly = 64;

    /// <summary>Dokument (np. faktura), z którego powstał zapis; <c>null</c> dla zapisów ręcznych. Para (dokument, reguła) jest unikalna w tenancie.</summary>
    public Guid? DokumentZrodlowyId { get; private set; }

    /// <summary>Kod reguły księgowania (<c>IPostingRule</c>), która utworzyła zapis.</summary>
    public string? RegulaZrodlowa { get; private set; }

    /// <summary>Zapis roboczy utworzony z dokumentu źródłowego regułą księgowania — jak <see cref="Utworz"/>, z zapisanym pochodzeniem.</summary>
    public static Result<WpisKpir> UtworzZDokumentu(
        WpisKpirId id, TenantId tenantId, WzorKpir wzor, DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa,
        Guid dokumentZrodlowyId, string regula, DateTimeOffset teraz)
    {
        if (dokumentZrodlowyId == Guid.Empty || string.IsNullOrWhiteSpace(regula) || regula.Length > MaksymalnaDlugoscReguly)
        {
            return Error.Validation("kpir.zrodlo", "Dokument źródłowy i kod reguły księgowania są wymagane.");
        }

        var wpis = Utworz(id, tenantId, wzor, dane, podstawa, teraz);
        if (wpis.IsFailure)
        {
            return wpis;
        }

        wpis.Value.DokumentZrodlowyId = dokumentZrodlowyId;
        wpis.Value.RegulaZrodlowa = regula;
        return wpis;
    }
}
