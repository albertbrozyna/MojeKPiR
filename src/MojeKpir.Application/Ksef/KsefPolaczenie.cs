using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Stan połączenia firmy z KSeF. Poświadczenia API nie zwraca nigdy — tylko metodę, skrót odcisku i okres ważności. <paramref name="Wlaczona"/> — operator programu włączył
/// wysyłkę do KSeF; <paramref name="PobieranieWlaczone"/> — pobieranie faktur zakupu; <paramref name="Atrapa"/> — zamiast KSeF odpowiada symulator.
/// </summary>
public sealed record PolaczenieKsefDto(
    bool Wlaczona, bool Atrapa, IReadOnlyList<string> DozwoloneSrodowiska, bool Skonfigurowane, string? Srodowisko, string? Metoda, string? Nip, string? Status, DateTimeOffset? SprawdzonoO,
    string? OpisBledu, string? Odcisk, string? Podmiot, DateTimeOffset? WazneOd, DateTimeOffset? WazneDo,
    bool PobieranieWlaczone) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefWysylkaSupport.TypPolaczenia;

    string IAuditSubject.ResourceId => Srodowisko ?? "-";

    internal static PolaczenieKsefDto Z(PolaczenieKsef? p, KsefOptions o) => new(
        o.WysylkaWlaczona, o.Atrapa, [.. o.Dozwolone.Select(s => s.ToString())], p is not null, p?.Srodowisko.ToString(), p?.Metoda.ToString(), p?.Nip, p?.Status.ToString(), p?.SprawdzonoO, p?.OpisBledu,
        p?.Poswiadczenie.Odcisk, p?.Poswiadczenie.Podmiot, p?.Poswiadczenie.WazneOd, p?.Poswiadczenie.WazneDo, o.PobieranieWlaczone);
}

/// <summary>Ustawienia połączenia. Plik certyfikatu i klucza — Base64. Puste poświadczenie przy zmianie zostawia dotychczasowe, jeśli środowisko i metoda są te same.</summary>
public sealed record PolaczenieKsefDane(
    string? Srodowisko, string? Metoda, [property: Wrazliwe] string? Token = null, [property: Wrazliwe] string? Certyfikat = null, [property: Wrazliwe] string? Klucz = null,
    [property: Wrazliwe] string? Haslo = null)
{
    public override string ToString() => $"PolaczenieKsefDane {{ Srodowisko = {Srodowisko}, Metoda = {Metoda} }}";
}

internal static class KsefWysylkaSupport
{
    public const string TypPolaczenia = "ksef-polaczenie";
    public const string TypWysylki = "ksef-wysylka";

    public static readonly Error Wylaczona = Error.BusinessRule("ksef.wysylka_wylaczona", "Wysyłka do KSeF jest wyłączona w konfiguracji programu.");
    public static readonly Error BrakPolaczenia = Error.BusinessRule("ksef.brak_polaczenia", "Firma nie ma skonfigurowanego połączenia z KSeF.");
    public static readonly Error SrodowiskoNiedozwolone = Error.BusinessRule("ksef.srodowisko_niedozwolone", "To środowisko KSeF jest wyłączone w konfiguracji programu.");
    public static readonly Error NieIstnieje = Error.NotFound("ksef.wysylka_nie_istnieje", "Wysyłka nie istnieje.");

    /// <summary>Połączenie, przez które wolno teraz wysyłać.</summary>
    public static Result<PolaczenieKsef> Gotowe(PolaczenieKsef? p, KsefOptions o) =>
        !o.WysylkaWlaczona ? Wylaczona : p is null ? BrakPolaczenia : !o.Dla(p.Srodowisko).Dozwolone ? SrodowiskoNiedozwolone : p;

    /// <summary>Połączenie, które wolno sprawdzić: włączona jest wysyłka albo pobieranie.</summary>
    public static Result<PolaczenieKsef> DoSprawdzenia(PolaczenieKsef? p, KsefOptions o) =>
        o is { WysylkaWlaczona: false, PobieranieWlaczone: true } ? KsefZakupySupport.Gotowe(p, o) : Gotowe(p, o);
}

[RequiresPermission("ksef.odczyt")]
public sealed record PobierzPolaczenieKsef : IQuery<PolaczenieKsefDto>, ITenantScoped;

internal sealed class PobierzPolaczenieKsefHandler(IKsefRepository ksef, IOptions<KsefOptions> options) : IRequestHandler<PobierzPolaczenieKsef, Result<PolaczenieKsefDto>>
{
    public async Task<Result<PolaczenieKsefDto>> Handle(PobierzPolaczenieKsef request, CancellationToken cancellationToken) =>
        PolaczenieKsefDto.Z(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
}

[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record SkonfigurujPolaczenieKsef(PolaczenieKsefDane Dane) : ICommand<PolaczenieKsefDto>, ITenantScoped;

public sealed class SkonfigurujPolaczenieKsefValidator : AbstractValidator<SkonfigurujPolaczenieKsef>
{
    /// <summary>Base64 pliku do ok. 48 KB — certyfikat z łańcuchem mieści się z zapasem.</summary>
    private const int MaksPliku = 65536;

    public SkonfigurujPolaczenieKsefValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Srodowisko).Must(s => Enum.GetNames<SrodowiskoKsef>().Contains(s)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.").OverridePropertyName("srodowisko");
            RuleFor(x => x.Dane.Metoda).Must(m => Enum.GetNames<MetodaKsef>().Contains(m)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.").OverridePropertyName("metoda");
            RuleFor(x => x.Dane.Token).MaximumLength(2000).OverridePropertyName("token");
            RuleFor(x => x.Dane.Token).Must(t => t!.Trim().All(c => c is > ' ' and <= '~')).When(x => !string.IsNullOrWhiteSpace(x.Dane.Token))
                .WithErrorCode("ksef.token_znaki").WithMessage("Token zawiera niedozwolone znaki.").OverridePropertyName("token");
            RuleFor(x => x.Dane.Certyfikat).MaximumLength(MaksPliku).Must(Base64).WithErrorCode("ksef.plik_poswiadczenia").WithMessage("Nie udało się odczytać pliku.").OverridePropertyName("certyfikat");
            RuleFor(x => x.Dane.Klucz).MaximumLength(MaksPliku).Must(Base64).WithErrorCode("ksef.plik_poswiadczenia").WithMessage("Nie udało się odczytać pliku.").OverridePropertyName("klucz");
            RuleFor(x => x.Dane.Haslo).MaximumLength(256).OverridePropertyName("haslo");
        });
    }

    private static bool Base64(string? tekst) => string.IsNullOrEmpty(tekst) || System.Buffers.Text.Base64.IsValid(tekst);
}

internal sealed class SkonfigurujPolaczenieKsefHandler(
    IKsefRepository ksef, ISejfKsef sejf, IFirmaRepository firmy, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<KsefOptions> options)
    : IRequestHandler<SkonfigurujPolaczenieKsef, Result<PolaczenieKsefDto>>
{
    public async Task<Result<PolaczenieKsefDto>> Handle(SkonfigurujPolaczenieKsef request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var srodowisko = Enum.Parse<SrodowiskoKsef>(d.Srodowisko!);
        var metoda = Enum.Parse<MetodaKsef>(d.Metoda!);
        if (!options.Value.Dla(srodowisko).Dozwolone)
        {
            return KsefWysylkaSupport.SrodowiskoNiedozwolone;
        }

        if ((await firmy.GetAsync(cancellationToken).ConfigureAwait(false))?.Nip is not { } nip)
        {
            return Error.BusinessRule("ksef.brak_nip", "Uzupełnij NIP w danych firmy — KSeF rozpoznaje firmę po NIP.");
        }

        var p = await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false);
        if (p is not null && p.Srodowisko != srodowisko && await ksef.CzyWTokuAsync(cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("ksef.wysylki_w_toku", "Trwają wysyłki do dotychczasowego środowiska — zmień je po ich zakończeniu.");
        }

        var token = string.IsNullOrWhiteSpace(d.Token) ? null : d.Token.Trim();
        var bezZmian = metoda == MetodaKsef.Token ? token is null : string.IsNullOrEmpty(d.Certyfikat);
        string szyfrogram;
        OpisPoswiadczeniaKsef opis;
        if (bezZmian)
        {
            if (p is null || p.Srodowisko != srodowisko || p.Metoda != metoda)
            {
                var pole = metoda == MetodaKsef.Token ? "token" : "certyfikat";
                var tekst = metoda == MetodaKsef.Token ? "Podaj token KSeF." : "Dodaj plik certyfikatu.";
                return Error.Validation("ksef.brak_poswiadczenia", tekst, new Dictionary<string, string[]> { [pole] = [tekst] });
            }

            (szyfrogram, opis) = (p.PoswiadczenieZaszyfrowane, p.Poswiadczenie);
        }
        else
        {
            var id = p?.Id ?? new PolaczenieKsefId(ids.NewId());
            var zabezpieczone = await sejf.ZabezpieczAsync(
                new DanePoswiadczeniaKsef(metoda, token, Plik(d.Certyfikat), Plik(d.Klucz), d.Haslo), tenantId, id, cancellationToken).ConfigureAwait(false);
            if (zabezpieczone.IsFailure)
            {
                return zabezpieczone.Error;
            }

            (szyfrogram, opis) = zabezpieczone.Value;
            if (p is null)
            {
                p = PolaczenieKsef.Utworz(id, tenantId);
                ksef.Add(p);
            }
        }

        var wynik = p.Skonfiguruj(srodowisko, metoda, nip, szyfrogram, opis, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : PolaczenieKsefDto.Z(p, options.Value);
    }

    private static byte[]? Plik(string? base64) => string.IsNullOrEmpty(base64) ? null : Convert.FromBase64String(base64);
}

/// <summary>Usuwa poświadczenie z programu. Archiwum wysyłek i numery KSeF zostają.</summary>
[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record UsunPolaczenieKsef : ICommand, ITenantScoped;

internal sealed class UsunPolaczenieKsefHandler(IKsefRepository ksef) : IRequestHandler<UsunPolaczenieKsef, Result>
{
    public async Task<Result> Handle(UsunPolaczenieKsef request, CancellationToken cancellationToken)
    {
        if (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return KsefWysylkaSupport.BrakPolaczenia;
        }

        if (await ksef.CzyWTokuAsync(cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("ksef.wysylki_w_toku", "Trwają wysyłki do KSeF — usuń połączenie po ich zakończeniu.");
        }

        ksef.Remove(p);
        return Result.Success();
    }
}

/// <summary>Sprawdza poświadczenie pełnym uwierzytelnieniem w wybranym środowisku; niczego nie wysyła.</summary>
[RequiresPermission("ksef.konfiguracja")]
public sealed record TestujPolaczenieKsef : ICommand<PolaczenieKsefDto>, ITenantScoped;

internal sealed class TestujPolaczenieKsefHandler(IKsefRepository ksef, IKsefGateway brama, TimeProvider time, IOptions<KsefOptions> options)
    : IRequestHandler<TestujPolaczenieKsef, Result<PolaczenieKsefDto>>
{
    public async Task<Result<PolaczenieKsefDto>> Handle(TestujPolaczenieKsef request, CancellationToken cancellationToken)
    {
        var gotowe = KsefWysylkaSupport.DoSprawdzenia(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (gotowe.IsFailure)
        {
            return gotowe.Error;
        }

        var wynik = await brama.SprawdzAsync(gotowe.Value, cancellationToken).ConfigureAwait(false);
        gotowe.Value.ZapiszSprawdzenie(wynik.Blad?.Opis, time.GetUtcNow());
        return PolaczenieKsefDto.Z(gotowe.Value, options.Value);
    }
}
