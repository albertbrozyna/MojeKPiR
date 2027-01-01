using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

/// <summary>
/// Rachunku kontrahenta nie ma w wykazie: wiedzą o tym od razu osoby, które wpisują zapłaty i widzą kontrahentów. Zdarzenie powstaje tylko przy zmianie statusu,
/// więc codzienne sprawdzanie nie powtarza powiadomienia.
/// </summary>
internal sealed class PowiadomienieORachunkuHandler(
    ITenantContext tenant, IKontrahentRepository kontrahenci, IRachunekKontrahentaRepository rachunki, OdbiorcyPowiadomien odbiorcy, INotificationService powiadomienia, ITranslator translator)
    : IEventHandler<RachunekSpozaBialejListyWykryty>
{
    public const string Typ = "kontrahenci.rachunek";

    public async Task Handle(RachunekSpozaBialejListyWykryty domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        await tenant.SwitchAsync(new TenantId(domainEvent.TenantId), cancellationToken).ConfigureAwait(false);
        var id = new KontrahentId(domainEvent.KontrahentId);
        if (await kontrahenci.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { Zarchiwizowany: false } k
            || (await rachunki.ListAsync(id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(r => r.Id.Value == domainEvent.RachunekId) is not { StatusWeryfikacji: StatusRachunku.SpozaWykazu } r)
        {
            return;
        }

        var tresc = translator.T("kontrahent.powiadomienie.rachunek.tresc", new Dictionary<string, object?>
        {
            ["rachunek"] = r.NumerMaskowany, ["nazwa"] = k.Nazwa, ["dzien"] = domainEvent.NaDzien.ToString("d", translator.Culture),
        });
        foreach (var o in (await odbiorcy.ZUprawnieniemAsync("platnosci.edycja", cancellationToken).ConfigureAwait(false)).Where(o => o.Uprawnienia.Contains("kontrahenci.odczyt")))
        {
            await powiadomienia.NotifyAsync(
                new NotificationRequest(
                    o.UserId, Typ, translator.T("kontrahent.powiadomienie.rachunek.tytul"), tresc.Length > ReguliPowiadomien.MaksTresc ? tresc[..ReguliPowiadomien.MaksTresc] : tresc,
                    $"rachunek-spoza-wykazu:{domainEvent.RachunekId:N}:{domainEvent.NaDzien:yyyy-MM-dd}", PoziomPowiadomienia.Pilne, $"/kontrahenci/{domainEvent.KontrahentId}"),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
