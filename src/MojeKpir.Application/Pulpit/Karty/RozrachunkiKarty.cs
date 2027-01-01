using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Application.Pulpit.Karty;

/// <summary>Najstarsze rozrachunki i ich suma w każdej walucie osobno.</summary>
internal static class KartaRozrachunkow
{
    private const int Najwyzej = 5;

    public static async Task<TrescKarty> PobierzAsync(
        IRozrachunkiRepository rozrachunki, ITranslator translator, string kod, Func<Rozrachunek, bool> warunek, DateOnly dzis, CancellationToken ct)
    {
        // Ujemne saldo to nadpłata: nie ma czego ściągać ani płacić.
        var wybrane = (await rozrachunki.OtwarteAsync(null, ct).ConfigureAwait(false)).Where(r => r.Saldo > 0m && warunek(r)).OrderBy(r => r.Termin).ThenBy(r => r.Numer, StringComparer.Ordinal).ToList();
        var razem = string.Join(" + ", wybrane.GroupBy(r => r.Waluta).OrderBy(g => g.Key != Faktura.WalutaKrajowa).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => translator.FormatMoney(g.Sum(r => r.Saldo), g.Key)));
        return new TrescKarty(
            [
                .. wybrane.Take(Najwyzej).Select(r => new PozycjaKarty(
                    string.IsNullOrWhiteSpace(r.KontrahentNazwa) ? r.Numer : $"{r.Numer} — {r.KontrahentNazwa}", r.Termin, r.Saldo, r.Waluta, $"/rozrachunki/{r.Id.Value}", r.Przeterminowany(dzis))),
            ],
            wybrane.Count == 0 ? null : translator.T($"pulpit.karta.{kod}.razem", wybrane.Count, razem), "/rozrachunki");
    }
}

/// <summary>Należności po terminie.</summary>
internal sealed class NaleznosciKarta(IRozrachunkiRepository rozrachunki, ITranslator translator) : IKartaPulpitu
{
    public string Kod => "naleznosci";

    public int Kolejnosc => 20;

    public string? WymaganeUprawnienie => "rozrachunki.odczyt";

    public async Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return await KartaRozrachunkow.PobierzAsync(
            rozrachunki, translator, Kod, r => r.Rodzaj == RodzajRozrachunku.Naleznosc && r.Przeterminowany(kontekst.Dzis), kontekst.Dzis, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zobowiązania po terminie i z terminem w ciągu dwóch tygodni.</summary>
internal sealed class ZobowiazaniaKarta(IRozrachunkiRepository rozrachunki, ITranslator translator) : IKartaPulpitu
{
    private const int Dni = 14;

    public string Kod => "zobowiazania";

    public int Kolejnosc => 30;

    public string? WymaganeUprawnienie => "rozrachunki.odczyt";

    public async Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return await KartaRozrachunkow.PobierzAsync(
            rozrachunki, translator, Kod, r => r.Rodzaj == RodzajRozrachunku.Zobowiazanie && r.Termin <= kontekst.Dzis.AddDays(Dni), kontekst.Dzis, cancellationToken).ConfigureAwait(false);
    }
}
