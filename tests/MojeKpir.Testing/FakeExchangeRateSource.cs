using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Testing;

/// <summary>Programowalne źródło kursów dla testów (zero ruchu sieciowego): kursy dodaje się metodą <see cref="Dodaj"/>, wywołania są liczone, awarię włącza <see cref="Niedostepne"/>.</summary>
public sealed class FakeExchangeRateSource : IExchangeRateSource
{
    private readonly List<KursWaluty> _kursy = [];
    private int _wywolania;

    public string Nazwa => "NBP";

    public int Wywolania => Volatile.Read(ref _wywolania);

    public bool Niedostepne { get; set; }

    public void Dodaj(string waluta, TabelaKursow tabela, DateOnly data, decimal kurs)
    {
        lock (_kursy)
        {
            _kursy.Add(new KursWaluty(waluta, tabela, data, $"{data:yyyyMMdd}/{tabela}/NBP", kurs));
        }
    }

    public Task<Result<IReadOnlyList<KursWaluty>>> PobierzSerieAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _wywolania);
        if (Niedostepne)
        {
            return Task.FromResult<Result<IReadOnlyList<KursWaluty>>>(Error.BusinessRule("kursy.zrodlo_niedostepne", "Źródło kursów jest niedostępne."));
        }

        lock (_kursy)
        {
            IReadOnlyList<KursWaluty> seria = [.. _kursy.Where(k => k.Waluta == waluta && k.Tabela == tabela && k.DataObowiazywania >= od && k.DataObowiazywania <= doDnia).OrderBy(k => k.DataObowiazywania)];
            return Task.FromResult(Result<IReadOnlyList<KursWaluty>>.Success(seria));
        }
    }
}
