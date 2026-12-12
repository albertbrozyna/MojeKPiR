namespace MojeKpir.Application.Zalaczniki;

/// <summary>Port odczytowy dla raportów: liczba aktywnych (nieusuniętych) załączników per właściciel w bieżącym tenancie.</summary>
public interface IZalacznikiCounter
{
    Task<IReadOnlyDictionary<Guid, int>> CountAsync(string wlascicielTyp, IReadOnlyCollection<Guid> wlascicielIds, CancellationToken cancellationToken);
}
