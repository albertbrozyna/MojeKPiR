using System.Data.Common;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Security;

/// <summary>Nazwy zdarzeń bezpieczeństwa (ADR-103). Są kontraktem dla alertów operatora — opis w docs/OPERATIONS.md §5.</summary>
public static class ZdarzenieBezpieczenstwa
{
    public const string LogowanieNieudane = "logowanie_nieudane";
    public const string DrugiCzynnikNieudany = "drugi_czynnik_nieudany";
    public const string SesjaOdrzucona = "sesja_odrzucona";
    public const string TokenUzytyPonownie = "token_uzyty_ponownie";
    public const string KluczApiOdrzucony = "klucz_api_odrzucony";
    public const string TokenOdrzucony = "token_odrzucony";
    public const string CsrfOdrzucony = "csrf_odrzucony";
    public const string LimitZadan = "limit_zadan";
    public const string OdmowaUprawnien = "odmowa_uprawnien";
    public const string ObcaFirma = "obca_firma";
    public const string NaruszenieIzolacji = "naruszenie_izolacji";
}

/// <summary>Strumień zdarzeń bezpieczeństwa: log i licznik. Nie przyjmuje danych osobowych ani sekretów — tylko nazwy, kody i typ operacji.</summary>
public interface IZdarzeniaBezpieczenstwa
{
    /// <summary>Zapisuje zdarzenie do logu i zwiększa licznik.</summary>
    /// <param name="zdarzenie">Nazwa z <see cref="ZdarzenieBezpieczenstwa"/>.</param>
    /// <param name="powod">Stały kod (kod błędu, typ wyjątku) — nigdy tekst od użytkownika.</param>
    /// <param name="operacja">Typ żądania albo encji.</param>
    /// <param name="podmiot">Id konta lub klucza API; do logu trafia tylko skrót z kluczem losowanym przy starcie procesu.</param>
    void Zglos(string zdarzenie, string powod, string operacja, Guid? podmiot = null);
}

public sealed partial class ZdarzeniaBezpieczenstwa(ILogger<ZdarzeniaBezpieczenstwa> logger) : IZdarzeniaBezpieczenstwa, IDisposable
{
    public const string Licznik = "mojekpir.bezpieczenstwo.zdarzenia";

    /// <summary>Ten sam miernik, który eksportuje API (<c>AddMeter("MojeKpir")</c>).</summary>
    private readonly Meter _meter = new("MojeKpir");
    private readonly byte[] _klucz = RandomNumberGenerator.GetBytes(32);
    private Counter<long>? _licznik;

    public void Zglos(string zdarzenie, string powod, string operacja, Guid? podmiot = null)
    {
        _licznik ??= _meter.CreateCounter<long>(Licznik, "{zdarzenie}", "Zdarzenia bezpieczeństwa wg rodzaju i powodu");
        _licznik.Add(1, new KeyValuePair<string, object?>("zdarzenie", zdarzenie), new KeyValuePair<string, object?>("powod", powod));
        LogZdarzenie(
            zdarzenie is ZdarzenieBezpieczenstwa.NaruszenieIzolacji or ZdarzenieBezpieczenstwa.TokenUzytyPonownie ? LogLevel.Error : LogLevel.Warning,
            zdarzenie, powod, operacja, podmiot is { } id ? Skrot(id) : "brak");
    }

    public void Dispose() => _meter.Dispose();

    private string Skrot(Guid id) => Convert.ToHexStringLower(HMACSHA256.HashData(_klucz, id.ToByteArray()).AsSpan(0, 6));

    [LoggerMessage(EventId = 1403, EventName = "ZdarzenieBezpieczenstwa",
        Message = "Zdarzenie bezpieczeństwa {Zdarzenie}: powód {Powod}, operacja {Operacja}, podmiot {Podmiot}")]
    private partial void LogZdarzenie(LogLevel level, string zdarzenie, string powod, string operacja, string podmiot);
}

/// <summary>Zamienia odmowy żądań (kody błędów) i odrzucenia zapisu przez bazę na zdarzenia bezpieczeństwa — jedno miejsce dla wszystkich komend, także z pluginów.</summary>
[PipelineOrder(110)]
public sealed class ZdarzeniaBezpieczenstwaBehavior<TRequest, TResponse>(IZdarzeniaBezpieczenstwa zdarzenia, ICurrentUser user)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>SQLSTATE <c>insufficient_privilege</c>: brak prawa roli albo wiersz odrzucony przez politykę RLS.</summary>
    private const string BrakPrawaWBazie = "42501";

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        try
        {
            var response = await next().ConfigureAwait(false);
            if (response is IOperationResult { IsFailure: true } odmowa && Nazwa(odmowa.Error) is { } nazwa)
            {
                zdarzenia.Zglos(nazwa, odmowa.Error.Code, typeof(TRequest).Name, user.UserId?.Value);
            }

            return response;
        }
        catch (Exception ex) when (OdrzuconePrzezBaze(ex))
        {
            zdarzenia.Zglos(ZdarzenieBezpieczenstwa.NaruszenieIzolacji, BrakPrawaWBazie, typeof(TRequest).Name, user.UserId?.Value);
            throw;
        }
    }

    private static string? Nazwa(Error error) => error.Type is not (ErrorType.Forbidden or ErrorType.Unauthorized)
        ? null
        : error.Code switch
        {
            // Zwykły przebieg logowania i potwierdzania tożsamości, nie nadużycie.
            "auth.unauthenticated" or "auth.step_up_wymagany" or "mfa_wymagane" or "auth.email_not_confirmed" => null,
            "auth.invalid_credentials" => ZdarzenieBezpieczenstwa.LogowanieNieudane,
            "mfa.kod_niepoprawny" => ZdarzenieBezpieczenstwa.DrugiCzynnikNieudany,
            "auth.invalid_refresh_token" => ZdarzenieBezpieczenstwa.SesjaOdrzucona,
            "tenant.brak_dostepu" => ZdarzenieBezpieczenstwa.ObcaFirma,
            _ => ZdarzenieBezpieczenstwa.OdmowaUprawnien,
        };

    private static bool OdrzuconePrzezBaze(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is DbException { SqlState: BrakPrawaWBazie })
            {
                return true;
            }
        }

        return false;
    }
}
