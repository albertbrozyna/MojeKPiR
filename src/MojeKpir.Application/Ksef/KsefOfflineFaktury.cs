using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Faktura wystawiona w trybie offline. <paramref name="Termin"/> jest pusty, dopóki trwa zdarzenie, od którego końca się go liczy. <paramref name="AdresFaktury"/> i
/// <paramref name="AdresCertyfikatu"/> to treści KODU I i KODU II.
/// </summary>
public sealed record FakturaOfflineDto(
    Guid Id, Guid FakturaId, Guid WysylkaId, string NumerFaktury, DateOnly DataWystawienia, string Srodowisko, string Tryb, string Uzasadnienie, string Status, DateOnly? Termin, bool PoTerminie,
    DateTimeOffset WystawionoO, string StatusWysylki, DateTimeOffset? PrzeslanoO, string? NumerKsef, int? KodBledu, string? Blad, bool KorektaTechniczna, bool PonowneDoslanie, string AdresFaktury,
    string AdresCertyfikatu) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypFaktury;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static FakturaOfflineDto Z(FakturaOffline f, WysylkaKsef w, KsefOptions o)
    {
        var zwolniona = f.Status == StatusFakturyOffline.Zwolniona;
        return new FakturaOfflineDto(
            f.Id.Value, f.FakturaId, w.Id.Value, f.NumerFaktury, f.DataWystawienia, f.Srodowisko.ToString(), f.Tryb.ToString(), f.Uzasadnienie, f.Status.ToString(), f.Termin, f.PoTerminie, f.WystawionoO,
            w.Status.ToString(), w.PrzeslanoO, w.NumerKsef, w.KodBledu, w.OpisBledu, !zwolniona && FakturaOffline.DoKorektyTechnicznej(w), !zwolniona && FakturaOffline.DoPonownegoDoslania(w),
            KodQrFaktury.Adres(w, o), f.AdresCertyfikatu);
    }
}

public sealed record TrybOfflineDto(string Tryb, string Podstawa, DateOnly? Termin, string? Komunikat);

/// <summary>
/// Czy i jak fakturę da się teraz wystawić offline. <paramref name="Tryby"/> — tylko dozwolone w dniu wystawienia; <paramref name="Zalecany"/> — wynikający z komunikatów.
/// <paramref name="Przeszkoda"/> — powód, dla którego nie można.
/// </summary>
public sealed record PropozycjaOfflineDto(
    string? Srodowisko, string? Przeszkoda, string? KodPrzeszkody, string? Zalecany, IReadOnlyList<TrybOfflineDto> Tryby, IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad);

public sealed record WystawienieOfflineDane(string? Tryb, string? Uzasadnienie);

/// <summary>Które tryby offline są dozwolone dla daty wystawienia i na jakiej podstawie.</summary>
internal static class DoborTrybuOffline
{
    /// <summary>
    /// Podczas awarii fakturę wystawia się w trybie awaryjnym (art. 106nf). W pierwszym i ostatnim dniu zdarzenia zostaje wybór, bo program nie zna godzin.
    /// Podczas awarii całkowitej faktur nie wystawia się w KSeF ani offline (art. 106ng).
    /// </summary>
    public static Result<IReadOnlyList<(TrybOfflineKsef Tryb, KomunikatKsef? Podstawa)>> Dozwolone(DateOnly data, IReadOnlyList<KomunikatKsef> komunikaty)
    {
        var obejmujace = komunikaty.Where(k => k.Obejmuje(data)).ToList();
        if (obejmujace.Exists(k => k.Rodzaj == RodzajKomunikatuKsef.AwariaCalkowita))
        {
            return Error.BusinessRule("ksef.offline_awaria_calkowita", "W dniu wystawienia trwa awaria całkowita — faktury wystawia się wtedy poza KSeF, bez kodów QR.");
        }

        List<(TrybOfflineKsef, KomunikatKsef?)> wynik = [];
        var awaria = Najdluzszy(RodzajKomunikatuKsef.Awaria);
        if (awaria is not null)
        {
            wynik.Add((TrybOfflineKsef.Awaria, awaria));
        }

        if (awaria is null || awaria.Od == data || awaria.Do == data)
        {
            if (Najdluzszy(RodzajKomunikatuKsef.Niedostepnosc) is { } niedostepnosc)
            {
                wynik.Add((TrybOfflineKsef.Niedostepnosc, niedostepnosc));
            }

            wynik.Add((TrybOfflineKsef.Offline24, null));
        }

        return wynik;

        KomunikatKsef? Najdluzszy(RodzajKomunikatuKsef rodzaj) => obejmujace.Where(k => k.Rodzaj == rodzaj).MaxBy(k => k.Do ?? DateOnly.MaxValue);
    }
}

// ---------- Komendy ----------

/// <summary>
/// Wystawia wystawioną fakturę w trybie offline: zamraża plik, podpisuje KOD II i liczy termin dosłania. Jest jawnym zleceniem dosłania do KSeF, więc — jak <see cref="WyslijDoKsef"/> —
/// nie jest dostępne dla kluczy API ani agenta.
/// </summary>
[RequiresPermission("ksef.wysylka")]
public sealed record WystawFaktureOffline(Guid Id, WystawienieOfflineDane Dane) : ICommand<FakturaOfflineDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class WystawFaktureOfflineValidator : AbstractValidator<WystawFaktureOffline>
{
    public WystawFaktureOfflineValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Tryb).Must(t => Enum.GetNames<TrybOfflineKsef>().Contains(t)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.").OverridePropertyName("tryb");
            RuleFor(x => x.Dane.Uzasadnienie).NotEmpty().MaximumLength(FakturaOffline.MaksUzasadnienia).OverridePropertyName("uzasadnienie");
        });
    }
}

internal sealed class WystawFaktureOfflineHandler(
    IFakturaRepository faktury, IKsefRepository ksef, IKsefOfflineRepository offline, ZlecanieKsef zlecanie, ObslugaOffline obsluga, ICurrentUser user, IIdGenerator ids, TimeProvider time,
    IOptions<KsefOptions> options) : IRequestHandler<WystawFaktureOffline, Result<FakturaOfflineDto>>
{
    public async Task<Result<FakturaOfflineDto>> Handle(WystawFaktureOffline request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        // Wystawienie offline zleca dosłanie, więc obowiązuje je ta sama zapora co zwykłą wysyłkę.
        var gotowe = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (gotowe.IsFailure)
        {
            return gotowe.Error;
        }

        var polaczenie = gotowe.Value;
        if (await offline.PoFakturzeAsync(polaczenie.Srodowisko, request.Id, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("ksef.juz_offline", "Faktura jest już wystawiona offline.");
        }

        var tryb = Enum.Parse<TrybOfflineKsef>(request.Dane.Tryb!);
        var komunikaty = await offline.KomunikatyAsync(cancellationToken).ConfigureAwait(false);
        var dozwolone = DoborTrybuOffline.Dozwolone(f.DataWystawienia, komunikaty);
        if (dozwolone.IsFailure)
        {
            return dozwolone.Error;
        }

        if (dozwolone.Value.All(x => x.Tryb != tryb))
        {
            return Error.BusinessRule("ksef.offline_tryb", "Tego trybu nie można użyć w dniu wystawienia faktury — sprawdź komunikaty ministerstwa.");
        }

        var certyfikat = await obsluga.CertyfikatAsync(polaczenie.Srodowisko, cancellationToken).ConfigureAwait(false);
        var regula = await obsluga.RegulaAsync(f.DataWystawienia, cancellationToken).ConfigureAwait(false);
        if (certyfikat.IsFailure || regula.IsFailure)
        {
            return certyfikat.IsFailure ? certyfikat.Error : regula.Error;
        }

        var wysylka = await WysylkaAsync(f, polaczenie, cancellationToken).ConfigureAwait(false);
        if (wysylka.IsFailure)
        {
            return wysylka.Error;
        }

        var w = wysylka.Value;
        var adres = await obsluga.AdresCertyfikatuAsync(certyfikat.Value, w, polaczenie.Nip, cancellationToken).ConfigureAwait(false);
        var podstawa = dozwolone.Value.First(x => x.Tryb == tryb).Podstawa;
        var wystawiona = FakturaOffline.Wystaw(
            new FakturaOfflineId(ids.NewId()), w, new WystawienieOffline(tryb, podstawa?.Id, request.Dane.Uzasadnienie!, adres, user.UserId?.Value), time.GetUtcNow());
        obsluga.Odswiez(wystawiona, w, komunikaty, regula.Value);
        offline.Add(wystawiona);
        return FakturaOfflineDto.Z(wystawiona, w, options.Value);
    }

    /// <summary>Nowa wysyłka albo ta, która czeka w kolejce, bo KSeF nie odpowiada — wtedy plik zostaje bez zmian.</summary>
    private async Task<Result<WysylkaKsef>> WysylkaAsync(Faktura f, PolaczenieKsef polaczenie, CancellationToken ct)
    {
        if (await ksef.AktywnaAsync(polaczenie.Srodowisko, f.Id.Value, ct).ConfigureAwait(false) is not { Status: not StatusWysylkiKsef.Przyjeta } aktywna)
        {
            return await zlecanie.ZlecAsync(f, polaczenie, true, null, ct).ConfigureAwait(false);
        }

        if (await ksef.WysylkaAsync(aktywna.Id, ct).ConfigureAwait(false) is not { PrzedPrzeslaniem: true } w)
        {
            return Error.Conflict("ksef.offline_w_drodze", "Faktura mogła już trafić do KSeF — poczekaj na wynik wysyłki.");
        }

        w.OznaczOffline(time.GetUtcNow());
        return w;
    }
}

/// <summary>Wysyła poprawny plik w miejsce odrzuconego, z tą samą treścią faktury (<c>korekta-techniczna.md</c>).</summary>
[RequiresPermission("ksef.wysylka")]
public sealed record KorektaTechnicznaKsef(Guid Id) : ICommand<FakturaOfflineDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypFaktury;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Dosyła ten sam plik po odrzuceniu z powodu uprawnień albo zgody na załączniki.</summary>
[RequiresPermission("ksef.wysylka")]
public sealed record DoslijPonownieKsef(Guid Id) : ICommand<FakturaOfflineDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypFaktury;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class NastepneDoslanieHandler(
    IFakturaRepository faktury, IKsefRepository ksef, IKsefOfflineRepository offline, ZlecanieKsef zlecanie, ObslugaOffline obsluga, IOptions<KsefOptions> options)
    : IRequestHandler<KorektaTechnicznaKsef, Result<FakturaOfflineDto>>, IRequestHandler<DoslijPonownieKsef, Result<FakturaOfflineDto>>
{
    public Task<Result<FakturaOfflineDto>> Handle(KorektaTechnicznaKsef request, CancellationToken cancellationToken) => ZastapAsync(request.Id, true, cancellationToken);

    public Task<Result<FakturaOfflineDto>> Handle(DoslijPonownieKsef request, CancellationToken cancellationToken) => ZastapAsync(request.Id, false, cancellationToken);

    private async Task<Result<FakturaOfflineDto>> ZastapAsync(Guid id, bool korekta, CancellationToken ct)
    {
        if (await offline.FakturaAsync(new FakturaOfflineId(id), ct).ConfigureAwait(false) is not { } o || await ksef.WysylkaAsync(o.WysylkaId, ct).ConfigureAwait(false) is not { } odrzucona)
        {
            return KsefOfflineSupport.NieIstnieje;
        }

        if (o.Status == StatusFakturyOffline.Zwolniona || !(korekta ? FakturaOffline.DoKorektyTechnicznej(odrzucona) : FakturaOffline.DoPonownegoDoslania(odrzucona)))
        {
            return Error.BusinessRule("ksef.offline_stan", "Stan faktury w KSeF nie pozwala na tę operację.");
        }

        var gotowe = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(ct).ConfigureAwait(false), options.Value);
        if (gotowe.IsFailure)
        {
            return gotowe.Error;
        }

        if (gotowe.Value.Srodowisko != o.Srodowisko)
        {
            return Error.BusinessRule("ksef.inne_srodowisko", "Wysyłka dotyczy innego środowiska KSeF niż obecne połączenie.");
        }

        var regula = await obsluga.RegulaAsync(o.DataWystawienia, ct).ConfigureAwait(false);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        WysylkaKsef nowa;
        var adres = o.AdresCertyfikatu;
        if (korekta)
        {
            var certyfikat = await obsluga.CertyfikatAsync(o.Srodowisko, ct).ConfigureAwait(false);
            if (certyfikat.IsFailure)
            {
                return certyfikat.Error;
            }

            if (await faktury.GetAsync(new FakturaId(o.FakturaId), ct).ConfigureAwait(false) is not { } f)
            {
                return FakturySupport.NieIstnieje;
            }

            var plik = await ksef.PlikAsync(odrzucona.Id, RodzajPlikuKsef.Faktura, ct).ConfigureAwait(false) ?? throw new InvalidOperationException($"Brak pliku wysyłki {odrzucona.Id.Value}.");
            var zlecona = await zlecanie.ZlecAsync(f, gotowe.Value, true, new PlikZastepowanyKsef(o.SkrotPierwotny, plik.Tresc), ct).ConfigureAwait(false);
            if (zlecona.IsFailure)
            {
                return zlecona.Error;
            }

            nowa = zlecona.Value;
            adres = await obsluga.AdresCertyfikatuAsync(certyfikat.Value, nowa, gotowe.Value.Nip, ct).ConfigureAwait(false);
        }
        else
        {
            nowa = await zlecanie.PowtorzAsync(odrzucona, ct).ConfigureAwait(false);
        }

        o.ZastapWysylke(odrzucona, nowa, adres);
        obsluga.Odswiez(o, nowa, await offline.KomunikatyAsync(ct).ConfigureAwait(false), regula.Value);
        return FakturaOfflineDto.Z(o, nowa, options.Value);
    }
}

// ---------- Zapytania ----------

/// <summary>Tryby dozwolone dla faktury z terminami dosłania i przeszkody, zanim użytkownik ją wystawi offline.</summary>
[RequiresPermission("ksef.odczyt")]
public sealed record PropozycjaOffline(Guid FakturaId) : IQuery<PropozycjaOfflineDto>, ITenantScoped;

internal sealed class PropozycjaOfflineHandler(
    IFakturaRepository faktury, IKsefRepository ksef, IKsefOfflineRepository offline, ObslugaOffline obsluga, MetadaneOfflineService metadane, Tlumaczenia.ITranslator translator, IOptions<KsefOptions> options)
    : IRequestHandler<PropozycjaOffline, Result<PropozycjaOfflineDto>>
{
    public async Task<Result<PropozycjaOfflineDto>> Handle(PropozycjaOffline request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.FakturaId), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var (pola, uklad) = await metadane.WystawienieAsync(cancellationToken).ConfigureAwait(false);
        var gotowe = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (gotowe.IsFailure)
        {
            return Przeszkoda(null, gotowe.Error);
        }

        var srodowisko = gotowe.Value.Srodowisko;
        var regula = await obsluga.RegulaAsync(f.DataWystawienia, cancellationToken).ConfigureAwait(false);
        var komunikaty = await offline.KomunikatyAsync(cancellationToken).ConfigureAwait(false);
        var dozwolone = DoborTrybuOffline.Dozwolone(f.DataWystawienia, komunikaty);
        var certyfikat = await obsluga.CertyfikatAsync(srodowisko, cancellationToken).ConfigureAwait(false);
        if (regula.IsFailure || dozwolone.IsFailure)
        {
            return Przeszkoda(srodowisko, regula.IsFailure ? regula.Error : dozwolone.Error);
        }

        var tryby = dozwolone.Value.Select(x => new TrybOfflineDto(
            x.Tryb.ToString(), regula.Value.Dla(x.Tryb).Podstawa, obsluga.Termin(x.Tryb, f.DataWystawienia, x.Podstawa, komunikaty, regula.Value).Termin, x.Podstawa?.Podstawa)).ToList();
        pola = [.. pola.Select(p => p.Name == "tryb" ? p with { Options = [.. (p.Options ?? []).Where(o => tryby.Exists(t => t.Tryb == o.Value))] } : p)];
        return new PropozycjaOfflineDto(
            srodowisko.ToString(), certyfikat.IsFailure ? translator.Translate(certyfikat.Error) : null, certyfikat.IsFailure ? certyfikat.Error.Code : null, tryby[0].Tryb, tryby, pola, uklad);

        PropozycjaOfflineDto Przeszkoda(SrodowiskoKsef? s, Error blad) => new(s?.ToString(), translator.Translate(blad), blad.Code, null, [], pola, uklad);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record SzukajFakturOffline(string? Status, int? Limit, string? Kursor) : IQuery<CursorPage<FakturaOfflineDto>>, ITenantScoped;

public sealed class SzukajFakturOfflineValidator : AbstractValidator<SzukajFakturOffline>
{
    public SzukajFakturOfflineValidator() =>
        RuleFor(x => x.Status).Must(s => Enum.GetNames<StatusFakturyOffline>().Contains(s, StringComparer.OrdinalIgnoreCase)).When(x => !string.IsNullOrEmpty(x.Status))
            .WithErrorCode("ksef.nieznany_stan").WithMessage("Nieznany stan wysyłki.");
}

internal sealed class SzukajFakturOfflineHandler(IKsefOfflineRepository offline, ICursorCodec cursors, IOptions<KsefOptions> options)
    : IRequestHandler<SzukajFakturOffline, Result<CursorPage<FakturaOfflineDto>>>
{
    private const string Prefiks = "ksef-offline|";

    public async Task<Result<CursorPage<FakturaOfflineDto>>> Handle(SzukajFakturOffline request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null
            && (cursors.Decode(page.Cursor) is not { } kursor || !kursor.StartsWith(Prefiks, StringComparison.Ordinal)
                || !int.TryParse(kursor.AsSpan(Prefiks.Length), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie)))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        StatusFakturyOffline? status = Enum.TryParse<StatusFakturyOffline>(request.Status, true, out var s) ? s : null;
        var wiersze = await offline.SzukajAsync(new KryteriaFakturOffline(status, przesuniecie, page.Limit), cancellationToken).ConfigureAwait(false);
        return new CursorPage<FakturaOfflineDto>(
            [.. wiersze.Take(page.Limit).Select(x => FakturaOfflineDto.Z(x.Faktura, x.Wysylka, options.Value))],
            wiersze.Count > page.Limit ? cursors.Encode(Prefiks + (przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzFaktureOffline(Guid Id) : IQuery<FakturaOfflineDto>, ITenantScoped;

internal sealed class PobierzFaktureOfflineHandler(IKsefRepository ksef, IKsefOfflineRepository offline, IOptions<KsefOptions> options)
    : IRequestHandler<PobierzFaktureOffline, Result<FakturaOfflineDto>>
{
    public async Task<Result<FakturaOfflineDto>> Handle(PobierzFaktureOffline request, CancellationToken cancellationToken) =>
        await offline.FakturaAsync(new FakturaOfflineId(request.Id), cancellationToken).ConfigureAwait(false) is { } f
        && await ksef.WysylkaAsync(f.WysylkaId, cancellationToken).ConfigureAwait(false) is { } w
            ? FakturaOfflineDto.Z(f, w, options.Value) : KsefOfflineSupport.NieIstnieje;
}
