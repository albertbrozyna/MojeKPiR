using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

public sealed partial class AutoksiegowanieDokumentow
{
    /// <summary>
    /// Wycofuje księgowanie dokumentu: zapis z bufora znika, a odrzucone księgowanie nie będzie ponawiane. Zwraca <c>true</c>, gdy zapis jest już w księdze i trzeba go
    /// odwrócić osobnym dokumentem (chyba że użytkownik sam go wystornował).
    /// </summary>
    public async Task<bool> WycofajAsync(Guid dokumentId, string regula, CancellationToken cancellationToken)
    {
        if (await rejestr.ZnajdzAsync(dokumentId, regula, cancellationToken).ConfigureAwait(false) is not { } rekord)
        {
            return false;
        }

        foreach (var cel in rekord.WpisId is null ? [] : cele)
        {
            if (await cel.WycofajAsync(rekord.WpisId!.Value, cancellationToken).ConfigureAwait(false) is not { } doOdwrocenia)
            {
                continue;
            }

            if (doOdwrocenia)
            {
                return true;
            }

            rekord.Pomin(AutoksiegowanieSupport.KodWycofane, time.GetUtcNow());
            return false;
        }

        if (rekord.WpisId is { } id && await wpisy.GetAsync(new WpisKpirId(id), cancellationToken).ConfigureAwait(false) is { } wpis)
        {
            if (wpis.MoznaUsunac().IsFailure)
            {
                return await wpisy.StornoDlaAsync(id, cancellationToken).ConfigureAwait(false) is null;
            }

            wpisy.Remove(wpis);
        }

        rekord.Pomin(AutoksiegowanieSupport.KodWycofane, time.GetUtcNow());
        return false;
    }
}
