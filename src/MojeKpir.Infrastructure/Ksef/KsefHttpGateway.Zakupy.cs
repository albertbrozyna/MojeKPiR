using System.Globalization;
using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Infrastructure.Ksef;

/// <summary>Listy faktur zakupu i sprzedaży oraz pliki faktur zakupu (<c>POST /invoices/query/metadata</c>, <c>GET /invoices/ksef/{numer}</c>; ADR-097, ADR-101).</summary>
internal sealed partial class KsefHttpGateway : IKsefZakupyGateway
{
    public async Task<WynikKsef<StronaZakupowKsef>> ListaZakupowAsync(PolaczenieKsef polaczenie, ZapytanieZakupowKsef zapytanie, CancellationToken cancellationToken)
    {
        var wynik = await ZTokenemAsync<OdpLista>(
            polaczenie,
            () => Zadanie(
                HttpMethod.Post,
                string.Create(CultureInfo.InvariantCulture, $"invoices/query/metadata?sortOrder=Asc&pageOffset={zapytanie.Strona}&pageSize={zapytanie.Rozmiar}"),
                new
                {
                    subjectType = zapytanie.Zakres == ZakresImportuKsef.Sprzedaz ? "Subject1" : "Subject2",
                    dateRange = new { dateType = "PermanentStorage", from = zapytanie.Od.UtcDateTime, to = zapytanie.Do?.UtcDateTime, restrictToPermanentStorageHwmDate = true },
                }),
            cancellationToken).ConfigureAwait(false);
        if (wynik.Wartosc is not { Invoices: { } lista } odp)
        {
            return wynik.Blad ?? Nieczytelna();
        }

        // Strona z nieczytelną pozycją odpada w całości: pominięta faktura byłaby luką, o której nikt by się nie dowiedział.
        var faktury = lista.Select(Metadane).OfType<MetadaneFakturyKsef>().ToList();
        return faktury.Count == lista.Count ? new StronaZakupowKsef(faktury, odp.HasMore, odp.IsTruncated, odp.PermanentStorageHwmDate) : Nieczytelna();
    }

    public async Task<WynikKsef<byte[]>> PobierzFaktureAsync(PolaczenieKsef polaczenie, string numerKsef, CancellationToken cancellationToken) =>
        await ZTokenemAsync(polaczenie, () => Zadanie(HttpMethod.Get, $"invoices/ksef/{Sciezka(numerKsef)}"), (r, ct) => r.Content.ReadAsByteArrayAsync(ct)!, cancellationToken).ConfigureAwait(false);

    private static MetadaneFakturyKsef? Metadane(OdpMetadane f) =>
        f is
        {
            KsefNumber.Length: > 0 and <= MetadaneFakturyKsef.MaksNumeruKsef, InvoiceNumber.Length: > 0 and <= MetadaneFakturyKsef.MaksNumeruFaktury, Seller.Nip.Length: 10,
            Currency.Length: 3, InvoiceType.Length: > 0 and <= 16, InvoiceHash.Length: MetadaneFakturyKsef.DlugoscSkrotu, IssueDate: { } wystawiono, AcquisitionDate: { } nadano, PermanentStorageDate: { } zapisano,
        } && f.Seller.Nip.All(char.IsAsciiDigit)
            ? new MetadaneFakturyKsef(
                f.KsefNumber, f.InvoiceNumber, wystawiono, nadano, zapisano, f.Seller.Nip, f.Seller.Name, f.NetAmount, f.VatAmount, f.GrossAmount, f.Currency, f.InvoiceType,
                f.FormCode?.SystemCode is { Length: <= 32 } kod ? kod : string.Empty, f.InvoiceHash, f.IsSelfInvoicing, f.HasAttachment,
                new NabywcaFakturyKsef(f.Buyer?.Identifier?.Type ?? "None", f.Buyer?.Identifier?.Value, f.Buyer?.Name))
            : null;

    private sealed record OdpLista(bool HasMore, bool IsTruncated, DateTimeOffset? PermanentStorageHwmDate, List<OdpMetadane>? Invoices);

    private sealed record OdpMetadane(
        string? KsefNumber, string? InvoiceNumber, DateOnly? IssueDate, DateTimeOffset? AcquisitionDate, DateTimeOffset? PermanentStorageDate, OdpSprzedawca? Seller, decimal NetAmount,
        decimal GrossAmount, decimal VatAmount, string? Currency, string? InvoiceType, OdpFormularz? FormCode, bool IsSelfInvoicing, bool HasAttachment, string? InvoiceHash,
        OdpNabywca? Buyer);

    private sealed record OdpNabywca(OdpIdentyfikator? Identifier, string? Name);

    private sealed record OdpIdentyfikator(string? Type, string? Value);

    private sealed record OdpSprzedawca(string? Nip, string? Name);

    private sealed record OdpFormularz(string? SystemCode);
}
