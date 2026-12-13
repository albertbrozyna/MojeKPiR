using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kalendarz;

/// <summary>Skrzynka w aplikacji: zapis <see cref="Powiadomienie"/> jest już źródłem prawdy, więc kanał nie wysyła niczego dodatkowo. Obowiązkowy.</summary>
internal sealed class SkrzynkaKanal : INotificationChannel
{
    public string Kod => ReguliPowiadomien.KanalInApp;

    public string Nazwa => "Skrzynka w aplikacji";

    public bool Obowiazkowy => true;

    public Task<bool> DeliverAsync(NotificationDelivery delivery, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>E-mail przez istniejący port wysyłki (outbox + rejestr szablonów). W trybie zestawienia odracza wysyłkę do joba dziennego.</summary>
internal sealed class EmailKanal(IEventPublisher publisher, TimeProvider time) : INotificationChannel
{
    public string Kod => ReguliPowiadomien.KanalEmail;

    public string Nazwa => "E-mail";

    public bool Obowiazkowy => false;

    public Task<bool> DeliverAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        if (delivery.Tryb == TrybPowiadomienPocztowych.Zestawienie || string.IsNullOrWhiteSpace(delivery.Email))
        {
            return Task.FromResult(false);
        }

        var p = delivery.Powiadomienie;
        publisher.Publish(new ZazadanoWyslaniaEmaila(delivery.Email, PowiadomieniaEmailSzablony.Pojedyncze, null, PowiadomieniaEmailSzablony.Zloz(p.Tytul, p.Tresc, p.Link)));
        p.OznaczWyslanoEmail(time.GetUtcNow());
        return Task.FromResult(true);
    }
}

public static class PowiadomieniaEmailSzablony
{
    public const string Pojedyncze = "powiadomienie";
    public const string Zestawienie = "powiadomienia-zestawienie";
    private const char Separator = '\u001f';

    public static string Zloz(string tytul, string tresc, string? link) => string.Join(Separator, Czysc(tytul), Czysc(tresc), link ?? string.Empty);

    public static string ZlozZestawienie(IEnumerable<Powiadomienie> pozycje) =>
        string.Join('\n', pozycje.Select(p => $"- {Czysc(p.Tytul)}: {Czysc(p.Tresc)}"));

    /// <summary>Usuwa znaki sterujące (separator, CR/LF), aby treść użytkownika nie zniekształciła struktury ładunku.</summary>
    private static string Czysc(string s) => new(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray());

    public static (string Tytul, string Tresc, string? Link) Rozloz(string? dane)
    {
        var czesci = (dane ?? string.Empty).Split(Separator);
        return (czesci.ElementAtOrDefault(0) ?? string.Empty, czesci.ElementAtOrDefault(1) ?? string.Empty, czesci.ElementAtOrDefault(2) is { Length: > 0 } l ? l : null);
    }
}

internal sealed class PowiadomienieEmailTemplate : IEmailTemplate
{
    public string Name => PowiadomieniaEmailSzablony.Pojedyncze;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator)
    {
        var (tytul, tresc, link) = PowiadomieniaEmailSzablony.Rozloz(data);
        var tekst = tresc + (link is null ? string.Empty : $"\n\n{publicBaseUrl.TrimEnd('/')}{link}");
        return new EmailMessage(
            address,
            translator.T("email.powiadomienie.subject", new Dictionary<string, object?> { ["tytul"] = tytul }),
            tekst + "\n\n" + translator.T("email.powiadomienie.stopka"));
    }

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class PowiadomieniaZestawienieEmailTemplate : IEmailTemplate
{
    public string Name => PowiadomieniaEmailSzablony.Zestawienie;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) =>
        new(
            address,
            translator.T("email.powiadomienia-zestawienie.subject"),
            translator.T("email.powiadomienia-zestawienie.body", new Dictionary<string, object?> { ["lista"] = data, ["link"] = $"{publicBaseUrl.TrimEnd('/')}/powiadomienia" }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

/// <summary>Tworzy powiadomienie w skrzynce i doręcza je kanałami wybranymi w preferencjach (poza wyciszonymi typami).</summary>
internal sealed class NotificationService(
    IPowiadomienieRepository powiadomienia, IPreferencjePowiadomienRepository preferencje, IEnumerable<INotificationChannel> kanaly, IIdentityGateway identity,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : INotificationService
{
    private readonly HashSet<string> _widziane = [];

    public async Task<Result<bool>> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var prefs = await preferencje.GetAsync(request.UserId, cancellationToken).ConfigureAwait(false);
        if (prefs?.WyciszoneTypy.Contains(request.Typ, StringComparer.Ordinal) == true)
        {
            return false;
        }

        // Duplikat w tej samej jednostce pracy (jeszcze nie zapisany) albo już zapisany w bazie.
        if (!_widziane.Add($"{request.UserId}:{request.KluczDedup}") || await powiadomienia.ExistsAsync(request.UserId, request.KluczDedup, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var nowe = Powiadomienie.Utworz(
            new PowiadomienieId(ids.NewId()), tenantId, request.UserId, request.Typ, request.Tytul, request.Tresc, request.Poziom, request.Link, request.KluczDedup, time.GetUtcNow());
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        var p = nowe.Value;
        powiadomienia.Add(p);
        var wlaczone = (prefs?.Kanaly ?? PreferencjePowiadomien.DomyslneKanaly).ToHashSet(StringComparer.Ordinal);
        var tryb = prefs?.Tryb ?? TrybPowiadomienPocztowych.Natychmiast;
        string? email = null;
        foreach (var kanal in kanaly.Where(k => k.Obowiazkowy || wlaczone.Contains(k.Kod)))
        {
            if (kanal.Kod == ReguliPowiadomien.KanalEmail && email is null)
            {
                email = (await identity.GetAccountAsync(new UserId(request.UserId), cancellationToken).ConfigureAwait(false))?.Email;
            }

            await kanal.DeliverAsync(new NotificationDelivery(p, email, tryb), cancellationToken).ConfigureAwait(false);
        }

        return true;
    }
}
