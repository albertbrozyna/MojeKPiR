using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Wynik zapisania dokumentu poza KPiR: zapis, świadome pominięcie (kod powodu) albo błąd do ponowienia.</summary>
public sealed record WynikCeluKsiegowania(Guid? WpisId, string? Pominiety, Error? Blad)
{
    public static WynikCeluKsiegowania Zapisany(Guid wpisId) => new(wpisId, null, null);

    public static WynikCeluKsiegowania Pomijany(string kod) => new(null, kod, null);

    public static WynikCeluKsiegowania Odrzucony(Error blad) => new(null, null, blad);
}

/// <summary>
/// Inna niż KPiR ewidencja, do której trafiają dokumenty w dniach właściwych dla niej (rejestr, OCP) — np. ewidencja przychodów ryczałtowca. Regułę i dzień zdarzenia
/// ustala wspólny serwis auto-księgowania; rejestr prób, idempotencja i ponawianie też są wspólne.
/// </summary>
public interface ICelKsiegowania
{
    Task<bool> ObslugujeAsync(DateOnly data, CancellationToken cancellationToken);

    Task<WynikCeluKsiegowania> KsiegujAsync(DokumentDoKsiegowania dokument, string regula, DateOnly data, CancellationToken cancellationToken);

    /// <summary>Usuwa szkic zapisu. <c>true</c> — zapis jest zaksięgowany i niewystornowany; <c>null</c> — to nie jest zapis tej ewidencji.</summary>
    Task<bool?> WycofajAsync(Guid wpisId, CancellationToken cancellationToken);

    /// <summary>Adresy ekranów tych ze wskazanych zapisów, które należą do tej ewidencji.</summary>
    Task<IReadOnlyDictionary<Guid, string>> LinkiAsync(IReadOnlyCollection<Guid> wpisy, CancellationToken cancellationToken);
}
