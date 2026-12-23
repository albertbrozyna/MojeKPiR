using System.Globalization;
using System.Text;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kalendarz;

public static class KalendarzRuleKeys
{
    public static readonly RuleKey<DniUstawowoWolne> DniWolne = new("kalendarz.dni_wolne");
}

internal sealed class KalendarzRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions => [new(KalendarzRuleKeys.DniWolne.Name, typeof(DniUstawowoWolne), "Dni ustawowo wolne od pracy", "daty")];
}

/// <summary>
/// Terminy wynikające z danych firmy (VAT, ZUS, PIT…). W odróżnieniu od <see cref="IDeadlineSource"/> źródło korzysta z usług swojego modułu, dlatego rejestruje je moduł
/// (<c>IModule.AddServices</c>), a nie skan — wyłączony moduł nie dodaje terminów i nie psuje kalendarza.
/// </summary>
public interface IZrodloTerminowFirmy
{
    /// <summary>Stabilny kod (małe litery, cyfry, myślnik), np. <c>vat</c>.</summary>
    string Kod { get; }

    string Nazwa { get; }

    /// <summary>Bez tego uprawnienia użytkownik widzi sam termin — bez kwoty, opisu i odnośnika.</summary>
    string UprawnienieDoSzczegolow { get; }

    /// <summary>Terminy w przedziale domkniętym, już przesunięte na dzień roboczy. Brak danych firmy oznacza pustą listę, nie błąd.</summary>
    Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken);
}

public interface IWykonanieTerminuRepository
{
    void Add(WykonanieTerminu wykonanie);

    void Remove(WykonanieTerminu wykonanie);

    Task<WykonanieTerminu?> GetAsync(string klucz, CancellationToken cancellationToken);

    Task<IReadOnlySet<string>> KluczeAsync(CancellationToken cancellationToken);
}

/// <summary>Oznacza termin jako wykonany albo cofa oznaczenie; <paramref name="Id"/> pochodzi z widoku kalendarza.</summary>
[RequiresPermission("kalendarz.zarzadzanie")]
[AllowApiKey]
public sealed record OznaczTerminKalendarza(string Id, bool Wykonany) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "termin-kalendarza";

    string IAuditSubject.ResourceId => Id;
}

public sealed class OznaczTerminKalendarzaValidator : AbstractValidator<OznaczTerminKalendarza>
{
    public OznaczTerminKalendarzaValidator() => RuleFor(x => x.Id).NotEmpty().MaximumLength(WykonanieTerminu.MaksKlucz);
}

internal sealed class OznaczTerminKalendarzaHandler(
    IWykonanieTerminuRepository wykonania, ITerminWlasnyRepository terminy, IEnumerable<IDeadlineSource> zrodla, IEnumerable<IZrodloTerminowFirmy> zrodlaFirmy, ITenantContext tenant,
    IIdGenerator ids, TimeProvider time) : IRequestHandler<OznaczTerminKalendarza, Result>
{
    public async Task<Result> Handle(OznaczTerminKalendarza request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var czesci = request.Id.Split(':');
        var znany = czesci.Length > 1 && (czesci[0] == KalendarzSupport.ZrodloWlasne
            ? Guid.TryParse(czesci[1], out var id) && await terminy.GetAsync(new TerminWlasnyId(id), cancellationToken).ConfigureAwait(false) is not null
            : zrodla.Any(z => z.Kod == czesci[0]) || zrodlaFirmy.Any(z => z.Kod == czesci[0]));
        if (!znany)
        {
            return KalendarzSupport.NieIstnieje;
        }

        var wpis = await wykonania.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (request.Wykonany && wpis is null)
        {
            wykonania.Add(WykonanieTerminu.Utworz(new WykonanieTerminuId(ids.NewId()), tenantId, request.Id, time.GetUtcNow()));
        }
        else if (!request.Wykonany && wpis is not null)
        {
            wykonania.Remove(wpis);
        }

        return Result.Success();
    }
}

public sealed record PlikKalendarza(byte[] Tresc, string TypTresci, string Nazwa);

/// <summary>Niewykonane terminy przedziału jako plik iCalendar (RFC 5545) — zdarzenia całodniowe bez kwot, bo plik trafia do zewnętrznych kalendarzy.</summary>
[RequiresPermission("kalendarz.odczyt")]
[AllowApiKey]
public sealed record EksportKalendarza(DateOnly Od, DateOnly Do) : IQuery<PlikKalendarza>, ITenantScoped;

public sealed class EksportKalendarzaValidator : AbstractValidator<EksportKalendarza>
{
    public EksportKalendarzaValidator(IOptions<KalendarzOptions> options)
    {
        RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithMessage("Koniec przedziału nie może być wcześniejszy niż początek.");
        RuleFor(x => x).Must(x => x.Do.DayNumber - x.Od.DayNumber <= options.Value.MaksZakresDni).WithMessage($"Przedział do {options.Value.MaksZakresDni} dni.").OverridePropertyName("Do");
    }
}

internal sealed class EksportKalendarzaHandler(KalendarzZbieracz zbieracz, ITenantContext tenant, TimeProvider time) : IRequestHandler<EksportKalendarza, Result<PlikKalendarza>>
{
    public async Task<Result<PlikKalendarza>> Handle(EksportKalendarza request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wpisy = (await zbieracz.ZbierzAsync(request.Od, request.Do, request.Do, cancellationToken).ConfigureAwait(false)).Select(w => w.Wpis).Where(w => !w.Wykonany);
        return new PlikKalendarza(
            Encoding.UTF8.GetBytes(PlikIcs.Zapisz(wpisy.Select(w => (Uid: $"{w.Id}@{tenantId.Value:N}.mojekpir", w.Data, w.Tytul)), time.GetUtcNow())), "text/calendar; charset=utf-8",
            string.Create(CultureInfo.InvariantCulture, $"terminy_{request.Od:yyyy-MM-dd}_{request.Do:yyyy-MM-dd}.ics"));
    }
}

/// <summary>Zapis iCalendar: znaki specjalne z ukośnikiem, linie łamane po 75 bajtach (RFC 5545 pkt 3.1 i 3.3.11).</summary>
internal static class PlikIcs
{
    public static string Zapisz(IEnumerable<(string Uid, DateOnly Data, string Tytul)> zdarzenia, DateTimeOffset teraz)
    {
        var sb = new StringBuilder();
        Linia(sb, "BEGIN:VCALENDAR");
        Linia(sb, "VERSION:2.0");
        Linia(sb, "PRODID:-//MojeKPiR//Kalendarz//PL");
        foreach (var (uid, data, tytul) in zdarzenia)
        {
            Linia(sb, "BEGIN:VEVENT");
            Linia(sb, $"UID:{uid}");
            Linia(sb, string.Create(CultureInfo.InvariantCulture, $"DTSTAMP:{teraz.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}"));
            Linia(sb, string.Create(CultureInfo.InvariantCulture, $"DTSTART;VALUE=DATE:{data:yyyyMMdd}"));
            Linia(sb, string.Create(CultureInfo.InvariantCulture, $"DTEND;VALUE=DATE:{data.AddDays(1):yyyyMMdd}"));
            Linia(sb, $"SUMMARY:{Tekst(tytul)}");
            Linia(sb, "TRANSP:TRANSPARENT");
            Linia(sb, "END:VEVENT");
        }

        Linia(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    private static string Tekst(string s) =>
        s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(";", "\\;", StringComparison.Ordinal).Replace(",", "\\,", StringComparison.Ordinal)
            .Replace("\r\n", "\\n", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", string.Empty, StringComparison.Ordinal);

    private static void Linia(StringBuilder sb, string linia)
    {
        var bajty = 0;
        foreach (var znak in linia.EnumerateRunes())
        {
            if (bajty + znak.Utf8SequenceLength > 75)
            {
                sb.Append("\r\n ");
                bajty = 1;
            }

            sb.Append(znak.ToString());
            bajty += znak.Utf8SequenceLength;
        }

        sb.Append("\r\n");
    }
}
