using System.Globalization;
using System.Security.Cryptography;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

/// <summary>Dane paczki. Pominięte: rachunek — domyślny w złotych, dzień — dziś, format — z ustawień.</summary>
public sealed record PaczkaDane(string? Nazwa, Guid? RachunekFirmyId, DateOnly? DataRealizacji, string? Format, IReadOnlyList<PozycjaPaczkiDane>? Pozycje);

public sealed record WynikPrzelewuDto(string Kod, string Poziom, string Komunikat, bool StepUp);

public sealed record AkceptacjaRyzykaDto(Guid UzytkownikId, DateTimeOffset O, string Uzasadnienie, IReadOnlyList<string> Kody);

public sealed record PozycjaPaczkiDto(
    Guid Id, int Lp, string Rodzaj, Guid? RozrachunekId, Guid? KontrahentId, Guid? RachunekKontrahentaId, string Odbiorca, string RachunekMaskowany, decimal Kwota, string? Tytul, bool Mpp,
    decimal? KwotaVat, string? NumerDokumentu, string? Symbol, string? Okres, IReadOnlyList<WynikPrzelewuDto> Wyniki, bool DoAkceptacji, bool Zablokowana, AkceptacjaRyzykaDto? Akceptacja,
    Guid? ZapisId, bool ZapisUtworzony);

public sealed record PaczkaPrzelewowDto(
    Guid Id, string? Nazwa, string Stan, Guid RachunekFirmyId, DateOnly DataRealizacji, string Format, int LiczbaPozycji, decimal Suma, DateOnly? DzienWeryfikacji, string? NazwaPliku,
    string? SkrotPliku, DateTimeOffset? WygenerowanoO, DateOnly? DataZaplaty, string? PowodAnulowania, DateTimeOffset UtworzonoO) : IAuditSubject
{
    /// <summary>Tylko w szczegółach.</summary>
    public IReadOnlyList<PozycjaPaczkiDto> Pozycje { get; init; } = [];

    /// <summary>Utworzenie pliku poprosi o ponowne potwierdzenie tożsamości.</summary>
    public bool WymagaPotwierdzenia { get; init; }

    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static PaczkaPrzelewowDto Z(PaczkaPrzelewow p) => new(
        p.Id.Value, p.Nazwa, p.Stan.ToString(), p.RachunekFirmyId, p.DataRealizacji, p.Format, p.LiczbaPozycji, p.Suma, p.DzienWeryfikacji, p.NazwaPliku, p.SkrotPliku, p.WygenerowanoO, p.DataZaplaty,
        p.PowodAnulowania, p.UtworzonoO);
}

public sealed record FormatPaczkiDto(string Kod, string Nazwa, string Rozszerzenie, int MaksymalniePrzelewow);

/// <summary>Zamiana paczki na odpowiedź i składanie pozycji z danych użytkownika.</summary>
public sealed class PaczkiPrzelewowSerwis(
    SilnikPrzelewow silnik, RejestrRodzajowPrzelewow rodzaje, RejestrFormatowPaczek formaty, IRachunekFirmyRepository rachunkiFirmy, IBusinessCalendar kalendarz, IIdGenerator ids,
    ITenantContext tenant, ITranslator translator)
{
    public async Task<PaczkaPrzelewowDto> DtoAsync(PaczkaPrzelewow p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        var ustawienia = await silnik.UstawieniaAsync(ct).ConfigureAwait(false);
        return PaczkaPrzelewowDto.Z(p) with
        {
            WymagaPotwierdzenia = p.Pozycje.Any(x => x.WymagaPotwierdzenia),
            Pozycje = [.. p.Pozycje.OrderBy(x => x.Lp).Select(x => Dto(x, ustawienia.WeryfikacjaObowiazkowa))],
        };
    }

    public async Task<Result<(DanePaczki Dane, IReadOnlyList<PozycjaPaczki> Pozycje)>> ZlozAsync(PaczkaDane d, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var bledy = new Dictionary<string, string[]>();
        var ustawienia = await silnik.UstawieniaAsync(ct).ConfigureAwait(false);
        var dzis = kalendarz.Today();
        var data = d.DataRealizacji ?? dzis;
        var format = string.IsNullOrEmpty(d.Format) ? ustawienia.DomyslnyFormat : d.Format;
        if (formaty.Znajdz(format) is null)
        {
            bledy["format"] = ["Nieznany format pliku."];
        }

        var wlasne = (await rachunkiFirmy.ListAsync(ct).ConfigureAwait(false)).Where(r => r.Waluta == Faktura.WalutaKrajowa && !r.RachunekVat).ToList();
        var rachunek = d.RachunekFirmyId is { } id ? wlasne.Find(r => r.Id.Value == id) : wlasne.Find(r => r.Domyslny) ?? (wlasne.Count > 0 ? wlasne[0] : null);
        if (rachunek is null)
        {
            bledy["rachunekFirmyId"] = ["Wybierz rachunek firmy w złotych, który nie jest rachunkiem VAT."];
        }

        var pozycje = new List<PozycjaPaczki>();
        for (var i = 0; i < (d.Pozycje?.Count ?? 0); i++)
        {
            var p = d.Pozycje![i];
            var wynik = rodzaje.Znajdz(p.Rodzaj) is { } rodzaj
                ? await rodzaj.UtworzAsync(new PozycjaPaczkiId(ids.NewId()), tenantId, p, data, ct).ConfigureAwait(false)
                : PrzelewySupport.Pole("rodzaj", "Nieznany rodzaj przelewu.");
            if (wynik.IsSuccess)
            {
                pozycje.Add(wynik.Value);
            }
            else if (wynik.Error.Details is { Count: > 0 } pola)
            {
                foreach (var (pole, opisy) in pola)
                {
                    bledy[$"pozycje[{i}].{pole}"] = opisy;
                }
            }
            else
            {
                return wynik.Error;
            }
        }

        return bledy.Count > 0
            ? Error.Validation("przelewy.nieprawidlowa", "Dane paczki przelewów są nieprawidłowe.", bledy)
            : (new DanePaczki(d.Nazwa, rachunek!.Id.Value, data, format), (IReadOnlyList<PozycjaPaczki>)pozycje);
    }

    private PozycjaPaczkiDto Dto(PozycjaPaczki p, bool obowiazkowa) => new(
        p.Id.Value, p.Lp, p.Rodzaj, p.RozrachunekId, p.KontrahentId, p.RachunekKontrahentaId, p.OdbiorcaNazwa, p.RachunekMaskowany, p.Kwota, p.Tytul, p.Mpp, p.KwotaVat, p.NumerDokumentu, p.Symbol,
        p.Okres,
        [.. p.Wyniki.Select(w => new WynikPrzelewuDto(
            w.Kod, w.Poziom.ToString(), translator.T($"przelewy.wynik.{w.Kod}", (w.Argumenty ?? new Dictionary<string, string>()).ToDictionary(a => a.Key, a => (object?)a.Value)), w.StepUp))],
        p.RyzykaDoAkceptacji.Count > 0, p.Zablokowana(obowiazkowa), p.Akceptacja is { } a ? new AkceptacjaRyzykaDto(a.UzytkownikId, a.O, a.Uzasadnienie, a.Kody) : null, p.ZapisId, p.ZapisUtworzony);
}

// ---------- Zapytania ----------

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record SzukajPaczekPrzelewow(string? Stan, DateOnly? Od, DateOnly? Do, string? Fraza, string? Sort, int? Limit, string? Kursor) : IQuery<CursorPage<PaczkaPrzelewowDto>>, ITenantScoped;

public sealed class SzukajPaczekPrzelewowValidator : AbstractValidator<SzukajPaczekPrzelewow>
{
    public SzukajPaczekPrzelewowValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Stan).Must(s => Enum.GetNames<StanPaczki>().Contains(s)).When(x => !string.IsNullOrEmpty(x.Stan)).WithMessage("Nieznany stan paczki.");
    }
}

internal sealed class SzukajPaczekPrzelewowHandler(IPaczkiPrzelewowRepository paczki, ICursorCodec cursors) : IRequestHandler<SzukajPaczekPrzelewow, Result<CursorPage<PaczkaPrzelewowDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["dataRealizacji", "suma", "utworzonoO"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<PaczkaPrzelewowDto>>> Handle(SzukajPaczekPrzelewow request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("utworzonoO", true), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var (pole, przesuniecie, s) = strona.Value;
        var wiersze = await paczki.SzukajAsync(
            new KryteriaPaczek(string.IsNullOrEmpty(request.Stan) ? null : request.Stan, request.Od, request.Do, request.Fraza?.Trim(), pole.Name, pole.Descending, przesuniecie, s.Limit), cancellationToken)
            .ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, PaczkaPrzelewowDto.Z);
    }
}

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record PobierzPaczkePrzelewow(Guid Id) : IQuery<PaczkaPrzelewowDto>, ITenantScoped;

internal sealed class PobierzPaczkePrzelewowHandler(IPaczkiPrzelewowRepository paczki, PaczkiPrzelewowSerwis serwis) : IRequestHandler<PobierzPaczkePrzelewow, Result<PaczkaPrzelewowDto>>
{
    public async Task<Result<PaczkaPrzelewowDto>> Handle(PobierzPaczkePrzelewow request, CancellationToken cancellationToken) =>
        await paczki.GetAsync(new PaczkaPrzelewowId(request.Id), cancellationToken).ConfigureAwait(false) is { } p
            ? await serwis.DtoAsync(p, cancellationToken).ConfigureAwait(false) : PrzelewySupport.NieIstnieje;
}

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record ListaFormatowPaczek : IQuery<IReadOnlyList<FormatPaczkiDto>>, ITenantScoped;

internal sealed class ListaFormatowPaczekHandler(RejestrFormatowPaczek formaty, ITranslator translator) : IRequestHandler<ListaFormatowPaczek, Result<IReadOnlyList<FormatPaczkiDto>>>
{
    public Task<Result<IReadOnlyList<FormatPaczkiDto>>> Handle(ListaFormatowPaczek request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<FormatPaczkiDto>>.Success(
            [.. formaty.Wszystkie.Select(f => new FormatPaczkiDto(f.Kod, translator.T($"przelewy.format.{f.Kod}"), f.Rozszerzenie, f.MaksymalniePrzelewow))]));
}

public sealed record PlikPaczkiDto(byte[] Tresc, string NazwaPliku, string Skrot);

/// <summary>Plik zawiera pełne numery rachunków, dlatego pobiera go tylko osoba, która może go utworzyć — nigdy klucz API. Komenda, bo każde pobranie ma ślad w audycie.</summary>
[RequiresPermission("przelewy.generuj")]
public sealed record PobierzPlikPaczki(Guid Id) : ICommand<PlikPaczkiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PobierzPlikPaczkiHandler(IPaczkiPrzelewowRepository paczki, IFieldEncryptor encryptor) : IRequestHandler<PobierzPlikPaczki, Result<PlikPaczkiDto>>
{
    public async Task<Result<PlikPaczkiDto>> Handle(PobierzPlikPaczki request, CancellationToken cancellationToken)
    {
        var id = new PaczkaPrzelewowId(request.Id);
        if (await paczki.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PrzelewySupport.NieIstnieje;
        }

        if (p.Stan == StanPaczki.Anulowana)
        {
            return Error.BusinessRule("przelewy.plik_anulowany", "Paczka jest anulowana — jej pliku nie należy wgrywać w banku.");
        }

        if (await paczki.PlikAsync(id, cancellationToken).ConfigureAwait(false) is not { } plik)
        {
            return BledyPaczki.BezPliku;
        }

        var tresc = Convert.FromBase64String(await encryptor.DecryptAsync(plik.TrescZaszyfrowana, PrzelewySupport.Plik(plik.TenantId, plik.Id.Value), cancellationToken).ConfigureAwait(false));
        return Convert.ToHexStringLower(SHA256.HashData(tresc)) == p.SkrotPliku
            ? new PlikPaczkiDto(tresc, p.NazwaPliku!, p.SkrotPliku)
            : Error.Failure("przelewy.plik_uszkodzony", "Skrót pliku się nie zgadza — nie wgrywaj go w banku i przygotuj paczkę od nowa.");
    }
}

// ---------- Komendy ----------

internal sealed class PaczkaDaneValidator : AbstractValidator<PaczkaDane>
{
    public PaczkaDaneValidator()
    {
        RuleFor(x => x.Nazwa).MaximumLength(PaczkaPrzelewow.MaksymalnaDlugoscNazwy).OverridePropertyName("nazwa");
        RuleFor(x => x.Pozycje).NotEmpty().Must(p => p is null || p.Count <= PaczkaPrzelewow.MaksymalnaLiczbaPozycji)
            .WithMessage($"Paczka musi mieć od 1 do {PaczkaPrzelewow.MaksymalnaLiczbaPozycji} przelewów.").OverridePropertyName("pozycje");
        RuleForEach(x => x.Pozycje).NotNull().OverridePropertyName("pozycje");
    }
}

[RequiresPermission("przelewy.przygotuj")]
[AllowApiKey]
public sealed record UtworzPaczkePrzelewow(PaczkaDane Dane) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzPaczkePrzelewowValidator : AbstractValidator<UtworzPaczkePrzelewow>
{
    public UtworzPaczkePrzelewowValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PaczkaDaneValidator()).OverridePropertyName(string.Empty);
}

internal sealed class UtworzPaczkePrzelewowHandler(
    IPaczkiPrzelewowRepository paczki, PaczkiPrzelewowSerwis serwis, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<UtworzPaczkePrzelewow, Result<PaczkaPrzelewowDto>>
{
    public async Task<Result<PaczkaPrzelewowDto>> Handle(UtworzPaczkePrzelewow request, CancellationToken cancellationToken)
    {
        var d = await serwis.ZlozAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (d.IsFailure)
        {
            return d.Error;
        }

        var p = PaczkaPrzelewow.Utworz(
            new PaczkaPrzelewowId(ids.NewId()), tenant.Current!.Value, d.Value.Dane, d.Value.Pozycje, kalendarz.Today(), user.UserId?.Value, time.GetUtcNow());
        if (p.IsFailure)
        {
            return p.Error;
        }

        paczki.Add(p.Value);
        return await serwis.DtoAsync(p.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zastępuje dane i pozycje paczki; wyniki sprawdzenia i akceptacje znikają.</summary>
[RequiresPermission("przelewy.przygotuj")]
[AllowApiKey]
public sealed record ZmienPaczkePrzelewow(Guid Id, PaczkaDane Dane) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienPaczkePrzelewowValidator : AbstractValidator<ZmienPaczkePrzelewow>
{
    public ZmienPaczkePrzelewowValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new PaczkaDaneValidator()).OverridePropertyName(string.Empty);
}

internal sealed class ZmienPaczkePrzelewowHandler(IPaczkiPrzelewowRepository paczki, PaczkiPrzelewowSerwis serwis, IBusinessCalendar kalendarz)
    : IRequestHandler<ZmienPaczkePrzelewow, Result<PaczkaPrzelewowDto>>
{
    public async Task<Result<PaczkaPrzelewowDto>> Handle(ZmienPaczkePrzelewow request, CancellationToken cancellationToken)
    {
        if (await paczki.DoZmianyAsync(new PaczkaPrzelewowId(request.Id), cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PrzelewySupport.NieIstnieje;
        }

        if (p.Stan is not (StanPaczki.Robocza or StanPaczki.Zweryfikowana))
        {
            return BledyPaczki.Niezmienna;
        }

        var d = await serwis.ZlozAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (d.IsFailure)
        {
            return d.Error;
        }

        var wynik = p.Zmien(d.Value.Dane, d.Value.Pozycje, kalendarz.Today());
        return wynik.IsFailure ? wynik.Error : await serwis.DtoAsync(p, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Sprawdza paczkę; może pytać wykaz podatników VAT, dlatego zleca to człowiek.</summary>
[RequiresPermission("przelewy.przygotuj")]
public sealed record ZweryfikujPaczkePrzelewow(Guid Id) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Bierze na siebie ryzyko jednej pozycji; blokad wynikających z danych nie da się w ten sposób obejść.</summary>
[RequiresPermission("przelewy.akceptuj-ryzyko")]
public sealed record AkceptujRyzykoPrzelewu(Guid Id, Guid PozycjaId, string? Uzasadnienie) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class AkceptujRyzykoPrzelewuValidator : AbstractValidator<AkceptujRyzykoPrzelewu>
{
    public AkceptujRyzykoPrzelewuValidator() => RuleFor(x => x.Uzasadnienie).NotEmpty().MinimumLength(PozycjaPaczki.MinimalnaDlugoscUzasadnienia).MaximumLength(PozycjaPaczki.MaksymalnaDlugoscUzasadnienia);
}

/// <summary>Tworzy niezmienny plik. Paczka jest sprawdzana jeszcze raz w tej samej transakcji, bo od sprawdzenia mogło przybyć zapłat, paczek albo zmian w kartotece.</summary>
[RequiresPermission("przelewy.generuj")]
public sealed record GenerujPlikPaczki(Guid Id) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Bank wykonał przelewy: zapisuje zapłaty (gdy firma tego chce) albo dołącza paczkę do zapłat, które już są.</summary>
[RequiresPermission("przelewy.przygotuj")]
public sealed record OznaczPaczkeZrealizowana(Guid Id, DateOnly? DataZaplaty) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

[RequiresPermission("przelewy.przygotuj")]
public sealed record AnulujPaczkePrzelewow(Guid Id, string? Powod) : ICommand<PaczkaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => PrzelewySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class AnulujPaczkePrzelewowValidator : AbstractValidator<AnulujPaczkePrzelewow>
{
    public AnulujPaczkePrzelewowValidator() => RuleFor(x => x.Powod).NotEmpty().MaximumLength(PaczkaPrzelewow.MaksymalnaDlugoscPowodu);
}

internal sealed class StanPaczkiHandler(
    IPaczkiPrzelewowRepository paczki, SilnikPrzelewow silnik, PaczkiPrzelewowSerwis serwis, RejestrRodzajowPrzelewow rodzaje, ICurrentPermissions uprawnienia, ICurrentUser user,
    IFieldEncryptor encryptor, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time, IOptions<SecurityOptions> bezpieczenstwo)
    : IRequestHandler<ZweryfikujPaczkePrzelewow, Result<PaczkaPrzelewowDto>>, IRequestHandler<AkceptujRyzykoPrzelewu, Result<PaczkaPrzelewowDto>>,
        IRequestHandler<GenerujPlikPaczki, Result<PaczkaPrzelewowDto>>, IRequestHandler<OznaczPaczkeZrealizowana, Result<PaczkaPrzelewowDto>>,
        IRequestHandler<AnulujPaczkePrzelewow, Result<PaczkaPrzelewowDto>>
{
    private static readonly Error WeryfikacjaZmieniona = Error.Conflict("przelewy.weryfikacja_zmieniona", "Od sprawdzenia coś się zmieniło i paczka ma nowe blokady — sprawdź ją ponownie.");

    private static readonly Error BrakUprawnienia = Error.Forbidden("przelewy.brak_uprawnienia_zapisu", "Zapisanie zapłat z tej paczki wymaga dodatkowego uprawnienia.");

    public Task<Result<PaczkaPrzelewowDto>> Handle(ZweryfikujPaczkePrzelewow request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, p => silnik.SprawdzAsync(p, cancellationToken), cancellationToken);

    public Task<Result<PaczkaPrzelewowDto>> Handle(AkceptujRyzykoPrzelewu request, CancellationToken cancellationToken) =>
        ZmienAsync(
            request.Id,
            async p => user.UserId is { } u && !user.IsApiKey
                ? p.AkceptujRyzyko(
                    new PozycjaPaczkiId(request.PozycjaId), request.Uzasadnienie, u.Value, (await silnik.UstawieniaAsync(cancellationToken).ConfigureAwait(false)).WeryfikacjaObowiazkowa, time.GetUtcNow())
                : BrakUprawnienia,
            cancellationToken);

    public Task<Result<PaczkaPrzelewowDto>> Handle(GenerujPlikPaczki request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, p => GenerujAsync(p, cancellationToken), cancellationToken);

    public Task<Result<PaczkaPrzelewowDto>> Handle(OznaczPaczkeZrealizowana request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, p => ZrealizujAsync(p, request.DataZaplaty, cancellationToken), cancellationToken);

    public Task<Result<PaczkaPrzelewowDto>> Handle(AnulujPaczkePrzelewow request, CancellationToken cancellationToken) =>
        ZmienAsync(request.Id, p => Task.FromResult(p.Anuluj(request.Powod, time.GetUtcNow())), cancellationToken);

    private async Task<Result<PaczkaPrzelewowDto>> ZmienAsync(Guid id, Func<PaczkaPrzelewow, Task<Result>> zmiana, CancellationToken ct)
    {
        if (await paczki.DoZmianyAsync(new PaczkaPrzelewowId(id), ct).ConfigureAwait(false) is not { } p)
        {
            return PrzelewySupport.NieIstnieje;
        }

        var wynik = await zmiana(p).ConfigureAwait(false);
        return wynik.IsFailure ? wynik.Error : await serwis.DtoAsync(p, ct).ConfigureAwait(false);
    }

    private async Task<Result> GenerujAsync(PaczkaPrzelewow p, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        if (p.MoznaWygenerowac(dzis) is { IsFailure: true } blad)
        {
            return blad;
        }

        await paczki.ZablokujRozrachunkiAsync([.. p.Pozycje.Select(x => x.RozrachunekId).OfType<Guid>().Distinct()], ct).ConfigureAwait(false);
        var sprawdzenie = await silnik.SprawdzAsync(p, ct).ConfigureAwait(false);
        if (sprawdzenie.IsFailure)
        {
            return sprawdzenie;
        }

        if (p.Stan != StanPaczki.Zweryfikowana)
        {
            return WeryfikacjaZmieniona;
        }

        // Świeżo zmieniony rachunek odbiorcy to typowy ślad oszustwa: przejęta sesja nie wystarczy, żeby utworzyć taki plik.
        if (p.Pozycje.Any(x => x.WymagaPotwierdzenia) && (user.IsApiKey || user.AuthTime is not { } potwierdzono || time.GetUtcNow() - potwierdzono > bezpieczenstwo.Value.StepUpWindow))
        {
            return Error.Forbidden("auth.step_up_wymagany", "Operacja wymaga ponownego potwierdzenia tożsamości.");
        }

        var plik = await silnik.ZlozPlikAsync(p, ct).ConfigureAwait(false);
        if (plik.IsFailure)
        {
            return plik.Error;
        }

        var id = new PlikPaczkiId(ids.NewId());
        var (tresc, rozszerzenie) = plik.Value;
        paczki.Add(new PlikPaczki(id, p.TenantId, p.Id, await encryptor.EncryptAsync(Convert.ToBase64String(tresc), PrzelewySupport.Plik(p.TenantId, id.Value), ct).ConfigureAwait(false)));
        var nazwa = $"przelewy-{p.DataRealizacji.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}-{p.Id.Value.ToString("N")[^8..]}{rozszerzenie}";
        return p.Wygeneruj(nazwa, Convert.ToHexStringLower(SHA256.HashData(tresc)), user.UserId?.Value, dzis, time.GetUtcNow());
    }

    private async Task<Result> ZrealizujAsync(PaczkaPrzelewow p, DateOnly? podana, CancellationToken ct)
    {
        var dzis = kalendarz.Today();
        var data = podana ?? p.DataRealizacji;
        var wynik = p.Zrealizuj(data, dzis);
        if (wynik.IsFailure || !(await silnik.UstawieniaAsync(ct).ConfigureAwait(false)).RejestrujPlatnosci)
        {
            return wynik;
        }

        var prawa = await uprawnienia.GetAsync(ct).ConfigureAwait(false);
        var wygenerowano = kalendarz.ToBusinessDate(p.WygenerowanoO!.Value);
        await paczki.ZablokujRozrachunkiAsync([.. p.Pozycje.Select(x => x.RozrachunekId).OfType<Guid>().Distinct()], ct).ConfigureAwait(false);
        var wykorzystane = new HashSet<Guid>();
        foreach (var pozycja in p.Pozycje.OrderBy(x => x.Lp))
        {
            if (rodzaje.Znajdz(pozycja.Rodzaj) is not { } rodzaj || await rodzaj.UprawnienieZapisuAsync(pozycja, data, ct).ConfigureAwait(false) is not { } wymagane)
            {
                continue;
            }

            if (prawa?.Has(wymagane) != true)
            {
                return BrakUprawnienia;
            }

            var zapis = await rodzaj.RozliczAsync(pozycja, new KontekstRozliczenia(wygenerowano, data, wykorzystane), ct).ConfigureAwait(false);
            if (zapis.IsFailure)
            {
                return zapis.Error;
            }

            if (zapis.Value is { } z)
            {
                wykorzystane.Add(z.Id);
                pozycja.PowiazZapis(z.Id, z.Utworzony);
            }
        }

        return Result.Success();
    }
}
