using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Application.Kalendarz;

/// <summary>Aktywny członek firmy z uprawnieniami ze wszystkich jego ról.</summary>
internal sealed record OdbiorcaPowiadomienia(Guid UserId, IReadOnlySet<string> Uprawnienia);

/// <summary>Komu zadanie w tle może wysłać powiadomienie o danych bieżącej firmy.</summary>
internal sealed class OdbiorcyPowiadomien(ICzlonkostwoRepository czlonkowie, IRolaRepository role)
{
    public async Task<IReadOnlyList<OdbiorcaPowiadomienia>> ZUprawnieniemAsync(string uprawnienie, CancellationToken cancellationToken)
    {
        var uprawnieniaRol = (await role.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(r => r.Id.Value, r => r.Uprawnienia);
        return
        [
            .. (await czlonkowie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(c => c.JestAktywne)
                .Select(c => new OdbiorcaPowiadomienia(c.UserId.Value, c.Role.SelectMany(r => uprawnieniaRol.GetValueOrDefault(r) ?? []).ToHashSet(StringComparer.Ordinal)))
                .Where(o => o.Uprawnienia.Contains(uprawnienie)),
        ];
    }
}
