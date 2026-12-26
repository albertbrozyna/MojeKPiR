namespace MojeKpir.Domain.Zalaczniki;

/// <summary>
/// Polityka retencji załączników: przechowywanie do końca okresu liczonego od końca roku podatkowego dokumentu, z którym załącznik jest powiązany.
/// Gdy załącznik jest powiązany z kilkoma dokumentami, obowiązuje najdłuższy okres. Liczba lat jest daną konfiguracji (reguła z datą obowiązywania,
/// źródło do potwierdzenia — V-16, docs/BACKLOG.md), a nie stałą w kodzie; brak liczby lat oznacza brak automatycznej retencji.
/// </summary>
public sealed record PolitykaRetencji
{
    public const int MaksymalnaLiczbaLat = 50;

    private PolitykaRetencji(int lata)
    {
        Lata = lata;
    }

    public int Lata { get; }

    /// <summary>Polityka dla liczby lat z konfiguracji; <c>null</c> (nieustawiona) lub poza zakresem 1–50 → brak polityki.</summary>
    public static PolitykaRetencji? Z(int? lata) => lata is >= 1 and <= MaksymalnaLiczbaLat ? new PolitykaRetencji(lata.Value) : null;

    /// <summary>Ostatni dzień retencji dla dokumentu z datą <paramref name="dataDokumentu"/>: 31 grudnia roku (rok dokumentu + <see cref="Lata"/>).</summary>
    public DateOnly KoniecRetencji(DateOnly dataDokumentu) => new(Math.Min(dataDokumentu.Year + Lata, DateOnly.MaxValue.Year), 12, 31);

    /// <summary>Najdłuższy okres spośród powiązanych dokumentów; <c>null</c>, gdy brak dokumentów (załącznik niepowiązany z dokumentem).</summary>
    public DateOnly? KoniecRetencji(IEnumerable<DateOnly> datyDokumentow)
    {
        ArgumentNullException.ThrowIfNull(datyDokumentow);
        DateOnly? najdluzszy = null;
        foreach (var data in datyDokumentow)
        {
            var koniec = KoniecRetencji(data);
            if (najdluzszy is null || koniec > najdluzszy)
            {
                najdluzszy = koniec;
            }
        }

        return najdluzszy;
    }
}
