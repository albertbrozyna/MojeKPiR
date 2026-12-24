using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>
/// Wysyłka faktury do KSeF. <paramref name="Blad"/> — opis z KSeF (po polsku, bez tłumaczenia) albo powód ostatniej nieudanej próby;
/// <paramref name="AdresWeryfikacji"/> — adres z kodu QR faktury.
/// </summary>
public sealed record WysylkaKsefDto(
    Guid Id, Guid FakturaId, string NumerFaktury, DateOnly DataWystawienia, string Srodowisko, string Status, string? NumerKsef, DateTimeOffset? DataNadania, bool Offline, int Proby,
    DateTimeOffset? NastepnaProbaO, int? KodBledu, string? Blad, bool MaUpo, bool MoznaPonowic, DateTimeOffset ZleconoO, DateTimeOffset? PrzeslanoO, DateTimeOffset? ZakonczonoO, string? AdresWeryfikacji)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefWysylkaSupport.TypWysylki;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static WysylkaKsefDto Z(WysylkaKsef w, KsefOptions o) => new(
        w.Id.Value, w.FakturaId, w.NumerFaktury, w.DataWystawienia, w.Srodowisko.ToString(), w.Status.ToString(), w.NumerKsef, w.DataNadania, w.Offline, w.Proby, w.NastepnaProbaO, w.KodBledu,
        w.OpisBledu, w.MaUpo, w.Status == StatusWysylkiKsef.Wstrzymana || w is { Status: StatusWysylkiKsef.Przyjeta, MaUpo: false, NastepnaProbaO: null }, w.ZleconoO, w.PrzeslanoO, w.ZakonczonoO,
        w.Status == StatusWysylkiKsef.Przyjeta ? KodQrFaktury.Adres(w, o) : null);
}

public sealed record SesjaKsefDto(
    Guid Id, string Srodowisko, string Referencja, string Status, int? KodStatusu, string? OpisStatusu, DateTimeOffset OtwartaO, DateTimeOffset WaznaDo, DateTimeOffset? ZamknietaO)
{
    internal static SesjaKsefDto Z(SesjaKsef s) =>
        new(s.Id.Value, s.Srodowisko.ToString(), s.Referencja, s.Status.ToString(), s.KodStatusu, s.OpisStatusu, s.OtwartaO, s.WaznaDo, s.ZamknietaO);
}

/// <summary>KOD I na fakturze: adres weryfikacji z NIP sprzedawcy, datą wystawienia i skrótem przesłanego pliku (<c>kody-qr.md</c>, 2026-12-24, V-06).</summary>
public static class KodQrFaktury
{
    public static string Adres(WysylkaKsef w, KsefOptions o)
    {
        ArgumentNullException.ThrowIfNull(w);
        ArgumentNullException.ThrowIfNull(o);
        return $"{o.Dla(w.Srodowisko).AdresQr.TrimEnd('/')}/invoice/{w.NipSprzedawcy}/{w.DataWystawienia.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}/{SkrotBase64Url(w)}";
    }

    internal static string SkrotBase64Url(WysylkaKsef w) => System.Buffers.Text.Base64Url.EncodeToString(Convert.FromBase64String(w.Skrot));
}

/// <summary>Odrzucony plik faktury offline; <paramref name="SkrotPierwotny"/> — skrót pliku, który dostał nabywca.</summary>
internal sealed record PlikZastepowanyKsef(string SkrotPierwotny, byte[] Tresc);

/// <summary>Tworzy zlecenie wysyłki z niezmienną kopią pliku. Samą komunikację prowadzi zadanie w tle (<see cref="KsefProcesor"/>).</summary>
internal sealed class ZlecanieKsef(
    IKsefRepository ksef, IKsefOfflineRepository offline, PlikFakturyKsef plik, NumeryKsefFaktur numery, IBusinessCalendar kalendarz, ITenantContext tenant, ICurrentUser user, IIdGenerator ids,
    TimeProvider time)
{
    public async Task<Result<WysylkaKsef>> ZlecAsync(Faktura f, PolaczenieKsef polaczenie, CancellationToken ct) =>
        // Odrzuconą fakturę offline poprawia korekta techniczna — zwykła wysyłka zerwałaby jej związek z kodem, który ma nabywca.
        await offline.PoFakturzeAsync(polaczenie.Srodowisko, f.Id.Value, ct).ConfigureAwait(false) is null
            ? await ZlecAsync(f, polaczenie, false, null, ct).ConfigureAwait(false)
            : Error.Conflict("ksef.wystawiona_offline", "Faktura jest wystawiona offline — jej dosłanie prowadzi ekran „Faktury offline”.");

    /// <summary>Wysyłka z niezmienną kopią pliku; <paramref name="zastepowany"/> — odrzucony plik, który zastępuje korekta techniczna.</summary>
    public async Task<Result<WysylkaKsef>> ZlecAsync(Faktura f, PolaczenieKsef polaczenie, bool wTrybieOffline, PlikZastepowanyKsef? zastepowany, CancellationToken ct)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (f.Rodzaj == RodzajFaktury.Proforma)
        {
            return Error.BusinessRule("ksef.proforma", "Proforma nie jest fakturą — nie wysyła się jej do KSeF.");
        }

        if (f is not { Status: StatusFaktury.Wystawiona, Numer: { } numer })
        {
            return Error.BusinessRule("ksef.szkic", "Do KSeF można wysłać tylko wystawioną fakturę.");
        }

        if (f.DataWystawienia > kalendarz.Today())
        {
            return Error.BusinessRule("ksef.data_przyszla", "KSeF nie przyjmie faktury z przyszłą datą wystawienia — wyślij ją w dniu wystawienia.");
        }

        if (await ksef.AktywnaAsync(polaczenie.Srodowisko, f.Id.Value, ct).ConfigureAwait(false) is { } istniejaca)
        {
            return istniejaca.Status == StatusWysylkiKsef.Przyjeta
                ? Error.Conflict("ksef.juz_przyjeta", "Faktura ma już numer KSeF.")
                : Error.Conflict("ksef.juz_zlecona", "Faktura jest już przekazana do wysyłki.");
        }

        if (f.Sprzedawca?.Nip is not { } nip || nip != polaczenie.Nip)
        {
            return Error.BusinessRule("ksef.inny_nip", "NIP sprzedawcy na fakturze różni się od NIP połączenia z KSeF.");
        }

        // Korekta i faktura końcowa muszą zawierać numer KSeF dokumentu, który jest w KSeF — czekamy, aż go dostanie.
        if ((await numery.OdwolaniaAsync(f, polaczenie.Srodowisko, ct).ConfigureAwait(false)).Any(w => w.Status != StatusWysylkiKsef.Przyjeta))
        {
            return Error.BusinessRule("ksef.odwolanie_bez_numeru", "Dokument, do którego odwołuje się faktura, czeka jeszcze na numer KSeF. Wyślij tę fakturę, gdy go otrzyma.");
        }

        var przygotowany = await plik.PrzygotujAsync(f, polaczenie.Srodowisko, ct).ConfigureAwait(false);
        if (przygotowany.IsFailure)
        {
            return przygotowany.Error;
        }

        if (przygotowany.Value is not { Sprawdzenie.Gotowa: true, Tresc: { } tresc, Regula: var regula })
        {
            return Error.BusinessRule("ksef.nie_gotowa", "Faktura nie spełnia wymogów KSeF — sprawdź listę braków.");
        }

        if (zastepowany is { } z)
        {
            if (tresc.AsSpan().SequenceEqual(z.Tresc))
            {
                return Error.BusinessRule("ksef.korekta_bez_zmian", "Plik faktury jest taki sam jak odrzucony — najpierw usuń przyczynę odrzucenia.");
            }

            if (!TrescFaktury.TaSama(z.Tresc, tresc))
            {
                return Error.BusinessRule("ksef.korekta_inna_tresc", "Dane faktury zmieniły się od jej wystawienia, a korekta techniczna nie może zmieniać treści. Przywróć te dane albo wystaw korektę faktury.");
            }
        }

        return Zapisz(
            tenantId,
            skrot => new ZlecenieKsef(
                f.Id.Value, numer, f.DataWystawienia, nip, polaczenie.Srodowisko, new FormularzKsef(regula.KodSystemowy, regula.WersjaSchemy, regula.KodFormularza), skrot,
                tresc.Length, user.UserId?.Value, wTrybieOffline, zastepowany?.SkrotPierwotny),
            tresc);
    }

    /// <summary>Nowa wysyłka tych samych bajtów co odrzucona.</summary>
    public async Task<WysylkaKsef> PowtorzAsync(WysylkaKsef odrzucona, CancellationToken ct)
    {
        var plik = await ksef.PlikAsync(odrzucona.Id, RodzajPlikuKsef.Faktura, ct).ConfigureAwait(false) ?? throw new InvalidOperationException($"Brak pliku wysyłki {odrzucona.Id.Value}.");
        return Zapisz(
            odrzucona.TenantId,
            skrot => new ZlecenieKsef(
                odrzucona.FakturaId, odrzucona.NumerFaktury, odrzucona.DataWystawienia, odrzucona.NipSprzedawcy, odrzucona.Srodowisko, odrzucona.Formularz, skrot, plik.Tresc.Length,
                user.UserId?.Value, odrzucona.ZadeklarowanaOffline, odrzucona.SkrotKorygowanej),
            plik.Tresc);
    }

    private WysylkaKsef Zapisz(TenantId tenantId, Func<string, ZlecenieKsef> zlecenie, byte[] tresc)
    {
        var teraz = time.GetUtcNow();
        var archiwum = new PlikKsef(new PlikKsefId(ids.NewId()), tenantId, new WysylkaKsefId(ids.NewId()), RodzajPlikuKsef.Faktura, tresc, teraz);
        var wysylka = WysylkaKsef.Zlec(archiwum.WysylkaId, tenantId, zlecenie(archiwum.Skrot), teraz);
        ksef.Add(wysylka);
        ksef.Add(archiwum);
        return wysylka;
    }
}

// ---------- Komendy ----------

/// <summary>
/// Zleca wysłanie wystawionej faktury do KSeF. Bez <c>[AllowApiKey]</c> i poza narzędziami agenta: o przekazaniu faktury do systemu państwowego decyduje człowiek.
/// </summary>
[RequiresPermission("ksef.wysylka")]
public sealed record WyslijDoKsef(Guid Id) : ICommand<WysylkaKsefDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WyslijDoKsefHandler(IFakturaRepository faktury, IKsefRepository ksef, ZlecanieKsef zlecanie, IOptions<KsefOptions> options)
    : IRequestHandler<WyslijDoKsef, Result<WysylkaKsefDto>>
{
    public async Task<Result<WysylkaKsefDto>> Handle(WyslijDoKsef request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var polaczenie = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (polaczenie.IsFailure)
        {
            return polaczenie.Error;
        }

        var wynik = await zlecanie.ZlecAsync(f, polaczenie.Value, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : WysylkaKsefDto.Z(wynik.Value, options.Value);
    }
}

public sealed record PominietaFakturaKsefDto(Guid FakturaId, string Numer, string Kod, string Powod);

public sealed record WynikWysylkiZbiorczejKsefDto(int Zlecone, IReadOnlyList<PominietaFakturaKsefDto> Pominiete, bool Wiecej);

/// <summary>
/// Zleca wysłanie wystawionych faktur z podanego przedziału dat, których nie ma jeszcze w KSeF. Zakres podaje człowiek — program sam nie dosyła starszych dokumentów.
/// Fakturę, której nie da się wysłać, pomija z podaniem powodu.
/// </summary>
[RequiresPermission("ksef.wysylka")]
public sealed record WyslijOczekujaceDoKsef(DateOnly Od, DateOnly Do) : ICommand<WynikWysylkiZbiorczejKsefDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class WyslijOczekujaceDoKsefValidator : AbstractValidator<WyslijOczekujaceDoKsef>
{
    public WyslijOczekujaceDoKsefValidator()
    {
        RuleFor(x => x.Od).NotEqual(default(DateOnly)).WithErrorCode("ksef.zakres_dat").WithMessage("Podaj zakres dat: od i do.");
        RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithErrorCode("ksef.zakres_dat").WithMessage("Podaj zakres dat: od i do.");
    }
}

internal sealed class WyslijOczekujaceDoKsefHandler(IFakturaRepository faktury, IKsefRepository ksef, ZlecanieKsef zlecanie, IOptions<KsefOptions> options)
    : IRequestHandler<WyslijOczekujaceDoKsef, Result<WynikWysylkiZbiorczejKsefDto>>
{
    /// <summary>Najwięcej zleceń naraz; resztę zleca kolejne wywołanie.</summary>
    internal const int Limit = 100;

    private const int Strona = 100;

    public async Task<Result<WynikWysylkiZbiorczejKsefDto>> Handle(WyslijOczekujaceDoKsef request, CancellationToken cancellationToken)
    {
        var polaczenie = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (polaczenie.IsFailure)
        {
            return polaczenie.Error;
        }

        var zlecone = 0;
        List<PominietaFakturaKsefDto> pominiete = [];
        for (var pominiecie = 0; ; pominiecie += Strona)
        {
            var strona = await faktury.SearchAsync(
                new KryteriaFaktur(null, StatusFaktury.Wystawiona, null, request.Od, request.Do, null, "dataWystawienia", false, pominiecie, Strona), cancellationToken).ConfigureAwait(false);
            foreach (var f in strona.Take(Strona).Where(f => f.Rodzaj != RodzajFaktury.Proforma))
            {
                if (await ksef.AktywnaAsync(polaczenie.Value.Srodowisko, f.Id.Value, cancellationToken).ConfigureAwait(false) is not null)
                {
                    continue;
                }

                if (zlecone + pominiete.Count >= Limit)
                {
                    return new WynikWysylkiZbiorczejKsefDto(zlecone, pominiete, true);
                }

                var wynik = await zlecanie.ZlecAsync(f, polaczenie.Value, cancellationToken).ConfigureAwait(false);
                if (wynik.IsFailure)
                {
                    pominiete.Add(new PominietaFakturaKsefDto(f.Id.Value, f.Numer!, wynik.Error.Code, wynik.Error.Message));
                }
                else
                {
                    zlecone++;
                }
            }

            if (strona.Count <= Strona)
            {
                return new WynikWysylkiZbiorczejKsefDto(zlecone, pominiete, false);
            }
        }
    }
}

/// <summary>Wznawia wstrzymaną wysyłkę. Jeżeli faktura mogła trafić do KSeF, program najpierw to sprawdzi.</summary>
[RequiresPermission("ksef.wysylka")]
public sealed record PonowWysylkeKsef(Guid Id) : ICommand<WysylkaKsefDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsefWysylkaSupport.TypWysylki;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PonowWysylkeKsefHandler(IKsefRepository ksef, IKsefOfflineRepository offline, TimeProvider time, IOptions<KsefOptions> options) : IRequestHandler<PonowWysylkeKsef, Result<WysylkaKsefDto>>
{
    public async Task<Result<WysylkaKsefDto>> Handle(PonowWysylkeKsef request, CancellationToken cancellationToken)
    {
        if (await ksef.WysylkaAsync(new WysylkaKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } w)
        {
            return KsefWysylkaSupport.NieIstnieje;
        }

        var polaczenie = KsefWysylkaSupport.Gotowe(await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false), options.Value);
        if (polaczenie.IsFailure)
        {
            return polaczenie.Error;
        }

        if (polaczenie.Value.Srodowisko != w.Srodowisko)
        {
            return Error.BusinessRule("ksef.inne_srodowisko", "Wysyłka dotyczy innego środowiska KSeF niż obecne połączenie.");
        }

        if (w.ZadeklarowanaOffline && await offline.PoFakturzeAsync(w.Srodowisko, w.FakturaId, cancellationToken).ConfigureAwait(false) is { Status: StatusFakturyOffline.Zwolniona })
        {
            return Error.BusinessRule("ksef.offline_zwolniona", "Ogłoszono awarię całkowitą — tej faktury nie przesyła się do KSeF.");
        }

        var wynik = w.Ponow(time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : WysylkaKsefDto.Z(w, options.Value);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record SzukajWysylekKsef(string? Status, Guid? FakturaId, int? Limit, string? Kursor) : IQuery<CursorPage<WysylkaKsefDto>>, ITenantScoped;

public sealed class SzukajWysylekKsefValidator : AbstractValidator<SzukajWysylekKsef>
{
    public SzukajWysylekKsefValidator() =>
        RuleFor(x => x.Status).Must(s => Enum.GetNames<StatusWysylkiKsef>().Contains(s, StringComparer.OrdinalIgnoreCase)).When(x => !string.IsNullOrEmpty(x.Status)).WithErrorCode("ksef.nieznany_stan").WithMessage("Nieznany stan wysyłki.");
}

internal sealed class SzukajWysylekKsefHandler(IKsefRepository ksef, ICursorCodec cursors, IOptions<KsefOptions> options)
    : IRequestHandler<SzukajWysylekKsef, Result<CursorPage<WysylkaKsefDto>>>
{
    private const string Prefiks = "ksef|";

    public async Task<Result<CursorPage<WysylkaKsefDto>>> Handle(SzukajWysylekKsef request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null
            && (cursors.Decode(page.Cursor) is not { } kursor || !kursor.StartsWith(Prefiks, StringComparison.Ordinal)
                || !int.TryParse(kursor.AsSpan(Prefiks.Length), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie)))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        StatusWysylkiKsef? status = Enum.TryParse<StatusWysylkiKsef>(request.Status, true, out var s) ? s : null;
        var wiersze = await ksef.SzukajAsync(new KryteriaWysylekKsef(status, request.FakturaId, przesuniecie, page.Limit), cancellationToken).ConfigureAwait(false);
        return new CursorPage<WysylkaKsefDto>(
            [.. wiersze.Take(page.Limit).Select(w => WysylkaKsefDto.Z(w, options.Value))],
            wiersze.Count > page.Limit ? cursors.Encode(Prefiks + (przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzWysylkeKsef(Guid Id) : IQuery<WysylkaKsefDto>, ITenantScoped;

internal sealed class PobierzWysylkeKsefHandler(IKsefRepository ksef, IOptions<KsefOptions> options) : IRequestHandler<PobierzWysylkeKsef, Result<WysylkaKsefDto>>
{
    public async Task<Result<WysylkaKsefDto>> Handle(PobierzWysylkeKsef request, CancellationToken cancellationToken) =>
        await ksef.WysylkaAsync(new WysylkaKsefId(request.Id), cancellationToken).ConfigureAwait(false) is { } w ? WysylkaKsefDto.Z(w, options.Value) : KsefWysylkaSupport.NieIstnieje;
}

/// <summary>Archiwalny plik wysyłki: wysłany XML albo UPO — dokładnie te same bajty.</summary>
[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record PobierzPlikWysylkiKsef(Guid Id, RodzajPlikuKsef Rodzaj) : IQuery<PlikKsefDto>, ITenantScoped;

internal sealed class PobierzPlikWysylkiKsefHandler(IKsefRepository ksef) : IRequestHandler<PobierzPlikWysylkiKsef, Result<PlikKsefDto>>
{
    public async Task<Result<PlikKsefDto>> Handle(PobierzPlikWysylkiKsef request, CancellationToken cancellationToken)
    {
        var id = new WysylkaKsefId(request.Id);
        if (await ksef.WysylkaAsync(id, cancellationToken).ConfigureAwait(false) is not { } w)
        {
            return KsefWysylkaSupport.NieIstnieje;
        }

        if (await ksef.PlikAsync(id, request.Rodzaj, cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return Error.NotFound("ksef.brak_upo", "UPO nie zostało jeszcze pobrane z KSeF.");
        }

        var nazwa = w.NumerKsef ?? new string([.. w.NumerFaktury.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]);
        return new PlikKsefDto(plik.Tresc, $"{(request.Rodzaj == RodzajPlikuKsef.Upo ? "UPO-" : string.Empty)}{nazwa}.xml");
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record ListaSesjiKsef(int? Limit) : IQuery<IReadOnlyList<SesjaKsefDto>>, ITenantScoped;

internal sealed class ListaSesjiKsefHandler(IKsefRepository ksef) : IRequestHandler<ListaSesjiKsef, Result<IReadOnlyList<SesjaKsefDto>>>
{
    public async Task<Result<IReadOnlyList<SesjaKsefDto>>> Handle(ListaSesjiKsef request, CancellationToken cancellationToken) =>
        (await ksef.SesjeAsync(Math.Clamp(request.Limit ?? 50, 1, 200), cancellationToken).ConfigureAwait(false)).Select(SesjaKsefDto.Z).ToList();
}

/// <summary>Wizualizacja faktury: wydruk PDF z numerem KSeF i kodem QR, a dla faktury offline przed nadaniem numeru — z KODEM I i KODEM II.</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record WizualizacjaKsef(Guid Id, string? Jezyk = null) : IQuery<PlikPdfDto>, ITenantScoped;

public sealed class WizualizacjaKsefValidator : AbstractValidator<WizualizacjaKsef>
{
    public WizualizacjaKsefValidator() => RuleFor(x => x.Jezyk).MaximumLength(16);
}

internal sealed class WizualizacjaKsefHandler(IFakturaRepository faktury, IKsefRepository ksef, IKsefOfflineRepository offline, PlikFakturyKsef plik, PdfFakturyService pdf)
    : IRequestHandler<WizualizacjaKsef, Result<PlikPdfDto>>
{
    public async Task<Result<PlikPdfDto>> Handle(WizualizacjaKsef request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        if (request.Jezyk is not null && !pdf.JezykObslugiwany(request.Jezyk))
        {
            return WydrukiSupport.NieznanyJezyk;
        }

        var srodowisko = await plik.SrodowiskoAsync(cancellationToken).ConfigureAwait(false);
        if (await ksef.AktywnaAsync(srodowisko, request.Id, cancellationToken).ConfigureAwait(false) is { Status: StatusWysylkiKsef.Przyjeta } w)
        {
            return await pdf.GenerujAsync(f, request.Jezyk, null, new WydrukKsef(w), cancellationToken).ConfigureAwait(false);
        }

        // Przed nadaniem numeru wydruk faktury offline ma dwa kody: do weryfikacji faktury i certyfikatu wystawcy.
        return await offline.PoFakturzeAsync(srodowisko, request.Id, cancellationToken).ConfigureAwait(false) is { } wystawiona
            && await ksef.WysylkaAsync(wystawiona.WysylkaId, cancellationToken).ConfigureAwait(false) is { } biezaca
            ? await pdf.GenerujAsync(f, request.Jezyk, null, new WydrukKsef(biezaca, wystawiona), cancellationToken).ConfigureAwait(false)
            : Error.BusinessRule("ksef.brak_numeru", "Faktura nie ma jeszcze numeru KSeF.");
    }
}
