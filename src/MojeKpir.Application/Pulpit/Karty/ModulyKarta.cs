namespace MojeKpir.Application.Pulpit.Karty;

/// <summary>Skróty do modułów z menu użytkownika.</summary>
internal sealed class ModulyKarta : IKartaPulpitu
{
    public string Kod => "moduly";

    public int Kolejnosc => 100;

    public string? WymaganeUprawnienie => null;

    public string Rodzaj => RodzajeKart.Moduly;

    public Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken) => Task.FromResult<TrescKarty?>(new TrescKarty([]));
}
