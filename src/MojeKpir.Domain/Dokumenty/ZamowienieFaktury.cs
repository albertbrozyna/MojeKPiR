namespace MojeKpir.Domain.Dokumenty;

/// <summary>Rodzaj dokumentu agregatu <see cref="Faktura"/>. Korekta zachowuje rodzaj faktury korygowanej (rozpoznaje się ją po <see cref="Faktura.Korekta"/>).</summary>
public enum RodzajFaktury
{
    Podstawowa = 1,

    /// <summary>Faktura dokumentująca otrzymanie zapłaty przed sprzedażą (art. 106b ust. 1 pkt 4, art. 106f ust. 1 ustawy o VAT).</summary>
    Zaliczkowa = 2,

    /// <summary>Faktura po wydaniu towaru lub wykonaniu usługi pomniejszona o zaliczki (art. 106f ust. 3).</summary>
    Koncowa = 3,

    /// <summary>Propozycja sprzedaży — nie jest fakturą: bez skutków w VAT i KPiR, bez korekt.</summary>
    Proforma = 4,
}

/// <summary>Wcześniejsza faktura zaliczkowa tego samego zamówienia (art. 106f ust. 3–4) — kwoty po ewentualnych korektach.</summary>
public sealed record ZaliczkaFaktury(string Numer, DateOnly DataWystawienia, string? NumerKsef, IReadOnlyList<SumaStawki> Podsumowanie)
{
    public bool TakaSama(ZaliczkaFaktury inna)
    {
        ArgumentNullException.ThrowIfNull(inna);
        return Numer == inna.Numer && DataWystawienia == inna.DataWystawienia && NumerKsef == inna.NumerKsef && Podsumowanie.SequenceEqual(inna.Podsumowanie);
    }
}

/// <summary>
/// Dane zamówienia na fakturze zaliczkowej lub końcowej: pozycje faktury opisują zamówienie (art. 106f ust. 1 pkt 4), <see cref="Wartosc"/> to jego wartość
/// per stawka, a podsumowanie samej faktury to zaliczka albo kwota pozostała po odjęciu zaliczek.
/// </summary>
public sealed record DaneZamowienia(decimal? KwotaZaplaty, IReadOnlyList<ZaliczkaFaktury> Zaliczki, IReadOnlyList<SumaStawki> Wartosc)
{
    public bool TeSameZaliczki(IReadOnlyList<ZaliczkaFaktury> inne)
    {
        ArgumentNullException.ThrowIfNull(inne);
        return Zaliczki.Count == inne.Count && Zaliczki.Zip(inne).All(p => p.First.TakaSama(p.Second));
    }
}
