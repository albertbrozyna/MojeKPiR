using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

/// <summary>Słownik rodzajów ulg (rejestr <see cref="IRodzajUlgi"/>) dla selecta w UI.</summary>
public sealed record RodzajUlgiDto(string Kod, string Nazwa);

[RequiresPermission("firma.odczyt")]
public sealed record ListaRodzajowUlg : IQuery<IReadOnlyList<RodzajUlgiDto>>, ITenantScoped;

internal sealed class ListaRodzajowUlgHandler(IEnumerable<IRodzajUlgi> rodzaje)
    : IRequestHandler<ListaRodzajowUlg, Result<IReadOnlyList<RodzajUlgiDto>>>
{
    public Task<Result<IReadOnlyList<RodzajUlgiDto>>> Handle(ListaRodzajowUlg request, CancellationToken cancellationToken)
    {
        IReadOnlyList<RodzajUlgiDto> lista = [.. rodzaje.OrderBy(r => r.Nazwa, StringComparer.Ordinal).Select(r => new RodzajUlgiDto(r.Kod, r.Nazwa))];
        return Task.FromResult(Result<IReadOnlyList<RodzajUlgiDto>>.Success(lista));
    }
}
