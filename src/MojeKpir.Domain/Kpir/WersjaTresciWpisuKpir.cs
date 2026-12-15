using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.Kpir;

public readonly record struct WersjaTresciWpisuKpirId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Poprzednia treść zaksięgowanego zapisu zachowana przy korekcie treści (§ 6 ust. 2 pkt 1 rozporządzenia KPiR) — wiersz append-only,
/// pozwala odtworzyć księgę „jak była” przed korektą (np. na potrzeby kontroli).
/// </summary>
public sealed class WersjaTresciWpisuKpir : Entity<WersjaTresciWpisuKpirId>, ITenantOwned
{
    private WersjaTresciWpisuKpir()
        : base(new WersjaTresciWpisuKpirId(Guid.AllBitsSet))
    {
    }

    private WersjaTresciWpisuKpir(WersjaTresciWpisuKpirId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public WpisKpirId WpisId { get; private set; }

    public int Wersja { get; private set; }

    public Dictionary<string, string> Teksty { get; private set; } = [];

    public string? KodKrajuIdentyfikatora { get; private set; }

    public string? PodstawaDowoduWewnetrznego { get; private set; }

    public Dictionary<string, string> DaneDowoduWewnetrznego { get; private set; } = [];

    /// <summary>Uzasadnienie korekty, która zastąpiła tę wersję.</summary>
    public string Uzasadnienie { get; private set; } = string.Empty;

    public DateTimeOffset ZastapionoO { get; private set; }

    public Guid? ZastapilUzytkownikId { get; private set; }

    public static WersjaTresciWpisuKpir Z(
        WersjaTresciWpisuKpirId id, WpisKpir wpis, MigawkaTresciKpir migawka, string uzasadnienie, DateTimeOffset teraz, Guid? uzytkownikId)
    {
        ArgumentNullException.ThrowIfNull(wpis);
        ArgumentNullException.ThrowIfNull(migawka);
        return new WersjaTresciWpisuKpir(id)
        {
            TenantId = wpis.TenantId,
            WpisId = wpis.Id,
            Wersja = migawka.Wersja,
            Teksty = new Dictionary<string, string>(migawka.Teksty, StringComparer.Ordinal),
            KodKrajuIdentyfikatora = migawka.KodKrajuIdentyfikatora,
            PodstawaDowoduWewnetrznego = migawka.PodstawaDowoduWewnetrznego,
            DaneDowoduWewnetrznego = new Dictionary<string, string>(migawka.DaneDowoduWewnetrznego, StringComparer.Ordinal),
            Uzasadnienie = uzasadnienie.Trim(),
            ZastapionoO = teraz,
            ZastapilUzytkownikId = uzytkownikId,
        };
    }
}
