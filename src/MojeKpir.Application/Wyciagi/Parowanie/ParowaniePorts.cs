using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

public interface IParowanieRepository
{
    Task<TransakcjaBankowa?> TransakcjaAsync(TransakcjaBankowaId id, CancellationToken cancellationToken);

    /// <summary>Jak <see cref="TransakcjaAsync"/>, ale blokuje wiersz do końca transakcji bazy: równoległe zapisy czekają i widzą już zmieniony stan.</summary>
    Task<TransakcjaBankowa?> TransakcjaDoZmianyAsync(TransakcjaBankowaId id, CancellationToken cancellationToken);

    /// <summary>Transakcje czekające na parowanie, od najstarszej.</summary>
    Task<IReadOnlyList<TransakcjaBankowa>> NoweAsync(ImportWyciaguId? import, int limit, CancellationToken cancellationToken);

    void Add(DopasowanieTransakcji dopasowanie);

    /// <summary>Obowiązujące dopasowanie transakcji.</summary>
    Task<DopasowanieTransakcji?> DopasowanieAsync(TransakcjaBankowaId transakcja, CancellationToken cancellationToken);

    /// <summary>Obowiązujące dopasowanie, które wskazuje ten zapis.</summary>
    Task<DopasowanieTransakcji?> DopasowanieZapisuAsync(Guid zapisId, CancellationToken cancellationToken);

    /// <summary>Spośród podanych zapisów te, które mają już transakcję.</summary>
    Task<IReadOnlySet<Guid>> PowiazaneZapisyAsync(IReadOnlyCollection<Guid> zapisy, CancellationToken cancellationToken);

    /// <summary>Kontrahenci z tym rachunkiem w kartotece oraz ci, z którymi dopasowano wcześniejsze transakcje z tego rachunku.</summary>
    Task<IReadOnlySet<Guid>> KontrahenciRachunkuAsync(string indeksKartoteki, string? indeksTransakcji, CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> DokumentyKsefAsync(IReadOnlyCollection<string> numery, CancellationToken cancellationToken);

    /// <summary>Płatności wpisane inaczej niż z wyciągu, bez powiązanej transakcji.</summary>
    Task<IReadOnlyList<Platnosc>> PlatnosciBezTransakcjiAsync(KierunekPlatnosci kierunek, string waluta, decimal kwota, DateOnly od, DateOnly @do, CancellationToken cancellationToken);

    Task<UstawieniaParowania?> UstawieniaAsync(CancellationToken cancellationToken);

    void Add(UstawieniaParowania ustawienia);
}
