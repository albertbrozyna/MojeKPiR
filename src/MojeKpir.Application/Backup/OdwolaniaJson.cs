namespace MojeKpir.Application.Backup;

/// <summary>
/// Odwołania do wierszy archiwum zapisane wewnątrz kolumn jsonb (zapis księgi przy odpisie, pozycja katalogu na fakturze, pojazd w koszcie). Restore nadaje wierszom nowe ID,
/// więc każdy tekst równy staremu ID z archiwum zamieniamy na nowy. ID są losowe, więc przypadkowa zgodność z inną wartością nie wchodzi w grę.
/// </summary>
internal static class OdwolaniaJson
{
    public static DataNode? Przemapuj(DataNode? node, IReadOnlyDictionary<Guid, Guid> idMap)
    {
        switch (node)
        {
            case DataValue v when v.TryGetValue<string>(out var s) && Guid.TryParse(s, out var g) && idMap.TryGetValue(g, out var mapped):
                return DataValue.Create(mapped.ToString());
            case DataObject o:
                foreach (var (k, child) in o.ToList())
                {
                    // Węzeł ma już rodzica, więc przypisujemy tylko podmienioną wartość.
                    if (Przemapuj(child, idMap) is var nowy && !ReferenceEquals(nowy, child))
                    {
                        o[k] = nowy;
                    }
                }

                return o;
            case DataArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (Przemapuj(a[i], idMap) is var nowy && !ReferenceEquals(nowy, a[i]))
                    {
                        a[i] = nowy;
                    }
                }

                return a;
            default:
                return node;
        }
    }
}
