using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kalendarz;

namespace MojeKpir.Application.Zalaczniki;

/// <summary>
/// Przypomina najwyżej raz w miesiącu o plikach, których okres przechowywania minął. Dostaje je tylko osoba, która może usuwać pliki i widzi typ zasobu co najmniej jednego z nich —
/// tak jak na liście kandydatów. Liczby nie podajemy, bo część plików może być dla niej niewidoczna.
/// </summary>
internal sealed class PowiadomieniaRetencji(
    OdbiorcyPowiadomien odbiorcy, IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, INotificationService powiadomienia, ITranslator translator)
{
    public const string Typ = "zalaczniki-retencja";

    public async Task WyslijAsync(DateOnly dzis, CancellationToken cancellationToken)
    {
        foreach (var o in await odbiorcy.ZUprawnieniemAsync("zalaczniki.usun", cancellationToken).ConfigureAwait(false))
        {
            string[] typy = [.. ZalacznikiSupport.Dostepne(wlasciciele, new EffectivePermissions(o.Uprawnienia, [])).Select(w => w.Typ)];
            if (typy.Length == 0 || (await zalaczniki.KandydaciDoUsunieciaAsync(typy, dzis, 0, 1, cancellationToken).ConfigureAwait(false)).Count == 0)
            {
                continue;
            }

            await powiadomienia.NotifyAsync(
                new NotificationRequest(
                    o.UserId, Typ, translator.T("zalaczniki.retencja.powiadomienie.tytul"), translator.T("zalaczniki.retencja.powiadomienie.tresc"), $"{Typ}:{dzis:yyyy-MM}",
                    PoziomPowiadomienia.Info, "/zalaczniki/po-retencji"),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
