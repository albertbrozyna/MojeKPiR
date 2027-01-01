using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Zalaczniki;

public sealed record WersjaZalacznikaDto(
    int Numer, string Nazwa, string TypTresci, long Rozmiar, string Sha256, string StatusSkanu, Guid? DodanyPrzez, DateTimeOffset DodanoO,
    DateTimeOffset? SkanowanoO = null, bool WKwarantannie = false)
{
    internal static WersjaZalacznikaDto Z(WersjaZalacznika w) =>
        new(w.Numer, w.Nazwa, w.TypTresci, w.Rozmiar, w.Sha256, w.StatusSkanu.ToString(), w.DodanyPrzez, w.DodanoO, w.SkanowanoO, w.WKwarantannie);
}

/// <summary>Metadane załącznika (bez kluczy magazynu). <c>Wersje</c> tylko w szczegółach.</summary>
public sealed record ZalacznikDto(
    Guid Id, string WlascicielTyp, Guid WlascicielId, string Nazwa, int AktualnaWersja, string TypTresci, long Rozmiar, string Sha256, string StatusSkanu,
    bool Usuniety, DateOnly? RetencjaDo, DateTimeOffset UtworzonoO, IReadOnlyList<WersjaZalacznikaDto>? Wersje = null,
    string? Opis = null, IReadOnlyList<string>? Tagi = null)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static ZalacznikDto Z(Zalacznik z, bool zWersjami)
    {
        var b = z.Biezaca;
        return new ZalacznikDto(
            z.Id.Value, z.WlascicielTyp, z.WlascicielId, z.Nazwa, z.AktualnaWersja, b?.TypTresci ?? string.Empty, b?.Rozmiar ?? 0, b?.Sha256 ?? string.Empty,
            (b?.StatusSkanu ?? Domain.Zalaczniki.StatusSkanu.Nieprzeskanowany).ToString(), z.Usuniety, z.RetencjaDo, z.UtworzonoO,
            zWersjami ? [.. z.Wersje.OrderByDescending(w => w.Numer).Select(WersjaZalacznikaDto.Z)] : null,
            z.Opis, [.. z.Tagi.Select(t => t.Tag).Order(StringComparer.Ordinal)]);
    }
}

/// <summary>Treść do pobrania: strumień jawnej treści (weryfikowany SHA-256) i metadane nagłówków; wywołujący zwalnia strumień.</summary>
public sealed record TrescZalacznikaDto(Stream Tresc, string Nazwa, string TypTresci, long Rozmiar, string Sha256);

internal static class ZalacznikiSupport
{
    public static readonly Error NieIstnieje = Error.NotFound("zalaczniki.nie_istnieje", "Załącznik nie istnieje.");
    public static readonly Error WersjaNieIstnieje = Error.NotFound("zalaczniki.wersja_nie_istnieje", "Wersja załącznika nie istnieje.");
    public static readonly Error WlascicielNieIstnieje = Error.NotFound("zalaczniki.wlasciciel_nie_istnieje", "Właściciel załącznika nie istnieje.");
    public static readonly Error NieznanyWlasciciel = Error.Validation("zalaczniki.nieznany_typ_wlasciciela", "Nieznany typ właściciela załącznika.");
    public static readonly Error BrakPliku = Error.Validation("zalaczniki.brak_pliku", "Brak pliku w żądaniu.");
    public static readonly Error Kwarantanna = Error.BusinessRule("zalaczniki.kwarantanna", "Plik jest w kwarantannie (wykryto zagrożenie) — treść nie jest udostępniana.");
    public static readonly Error NiedozwolonyTyp = Error.Validation("zalaczniki.niedozwolony_typ", "Typ pliku (rozpoznany po zawartości) nie jest dozwolony.");

    public static Error ZaDuzy(long limit) => Error.Validation("zalaczniki.za_duzy", $"Plik przekracza maksymalny rozmiar {limit} bajtów.");

    public static Error BrakUprawnienia(string kod) => Error.Forbidden("zalaczniki.brak_uprawnienia", $"Brak uprawnienia {kod} do załączników tego typu.");

    public static async Task<bool> MaAsync(ICurrentPermissions permissions, string kod, CancellationToken cancellationToken) =>
        (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Has(kod) == true;

    /// <summary>Typy właścicieli, których załączniki użytkownik może przeglądać.</summary>
    public static IEnumerable<IWlascicielZalacznika> Dostepne(WlascicieleZalacznikow rejestr, EffectivePermissions? permissions) =>
        rejestr.All.Where(w => permissions?.Has(w.UprawnienieOdczytu) == true);

    /// <summary>Typ właściciela z rejestru + uprawnienie właściciela (odczyt/zapis); obce uprawnienie → 403.</summary>
    public static async Task<Result<IWlascicielZalacznika>> WlascicielAsync(
        WlascicieleZalacznikow rejestr, ICurrentPermissions permissions, string? typ, bool zapis, CancellationToken cancellationToken)
    {
        if (rejestr.Find(typ) is not { } wlasciciel)
        {
            return NieznanyWlasciciel;
        }

        var kod = zapis ? wlasciciel.UprawnienieZapisu : wlasciciel.UprawnienieOdczytu;
        return await MaAsync(permissions, kod, cancellationToken).ConfigureAwait(false) ? Result<IWlascicielZalacznika>.Success(wlasciciel) : BrakUprawnienia(kod);
    }

    public static DaneWersjiZalacznika Dane(string? nazwaPliku, ZapisanaTresc t) =>
        new(NazwaPliku.Sanityzuj(nazwaPliku), t.KluczObiektu, t.KluczPlikuZaszyfrowany, t.TypTresci, t.Rozmiar, t.Sha256, t.StatusSkanu);
}

// ---------- Dodawanie ----------

/// <summary>Upload nowego załącznika do właściciela. <c>Tresc</c> to strumień z żądania (zwalnia go wywołujący).</summary>
[RequiresPermission("zalaczniki.dodaj")]
[AllowApiKey]
public sealed record DodajZalacznik(string? WlascicielTyp, Guid WlascicielId, string? NazwaPliku, Stream? Tresc) : ICommand<ZalacznikDto>, ITenantScoped;

public sealed class DodajZalacznikValidator : AbstractValidator<DodajZalacznik>
{
    public DodajZalacznikValidator()
    {
        RuleFor(x => x.WlascicielTyp).NotEmpty().MaximumLength(Zalacznik.MaksymalnaDlugoscTypuWlasciciela);
        RuleFor(x => x.WlascicielId).NotEmpty();
        RuleFor(x => x.NazwaPliku).MaximumLength(1000);
        RuleFor(x => x.Tresc).NotNull().WithMessage("Brak pliku w żądaniu.");
    }
}

internal sealed class DodajZalacznikHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ZalacznikiContent tresci,
    ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, RetencjaZalacznikow retencja)
    : IRequestHandler<DodajZalacznik, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(DodajZalacznik request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, request.WlascicielTyp, true, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        if (!await wlasciciel.Value.IstniejeAsync(request.WlascicielId, cancellationToken).ConfigureAwait(false))
        {
            return ZalacznikiSupport.WlascicielNieIstnieje;
        }

        var zapisana = await tresci.ZapiszAsync(tenantId, request.Tresc!, wlasciciel.Value, cancellationToken).ConfigureAwait(false);
        if (zapisana.IsFailure)
        {
            return zapisana.Error;
        }

        var nowy = Zalacznik.Utworz(
            new ZalacznikId(ids.NewId()), new WersjaZalacznikaId(ids.NewId()), tenantId, wlasciciel.Value.Typ, request.WlascicielId,
            ZalacznikiSupport.Dane(request.NazwaPliku, zapisana.Value), user.UserId?.Value, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        nowy.Value.OdswiezEtykiete(await wlasciciel.Value.EtykietaAsync(request.WlascicielId, cancellationToken).ConfigureAwait(false));
        nowy.Value.PodniesRetencje(await retencja.KoniecAsync(wlasciciel.Value, request.WlascicielId, cancellationToken).ConfigureAwait(false));
        zalaczniki.Add(nowy.Value);
        return ZalacznikDto.Z(nowy.Value, true);
    }
}

[RequiresPermission("zalaczniki.dodaj")]
[AllowApiKey]
public sealed record DodajWersjeZalacznika(Guid Id, string? NazwaPliku, Stream? Tresc) : ICommand<ZalacznikDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class DodajWersjeZalacznikaValidator : AbstractValidator<DodajWersjeZalacznika>
{
    public DodajWersjeZalacznikaValidator() => RuleFor(x => x.NazwaPliku).MaximumLength(1000);
}

internal sealed class DodajWersjeZalacznikaHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ZalacznikiContent tresci,
    ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, RetencjaZalacznikow retencja)
    : IRequestHandler<DodajWersjeZalacznika, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(DodajWersjeZalacznika request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, true, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        if (request.Tresc is null)
        {
            return ZalacznikiSupport.BrakPliku;
        }

        var zapisana = await tresci.ZapiszAsync(tenantId, request.Tresc, wlasciciel.Value, cancellationToken).ConfigureAwait(false);
        if (zapisana.IsFailure)
        {
            return zapisana.Error;
        }

        var wersja = zalacznik.DodajWersje(new WersjaZalacznikaId(ids.NewId()), ZalacznikiSupport.Dane(request.NazwaPliku, zapisana.Value), user.UserId?.Value, time.GetUtcNow());
        if (wersja.IsFailure)
        {
            return wersja.Error;
        }

        zalacznik.OdswiezEtykiete(await wlasciciel.Value.EtykietaAsync(zalacznik.WlascicielId, cancellationToken).ConfigureAwait(false));
        zalacznik.PodniesRetencje(await retencja.KoniecAsync(wlasciciel.Value, zalacznik.WlascicielId, cancellationToken).ConfigureAwait(false));
        zalaczniki.Attach(wersja.Value);
        return ZalacznikDto.Z(zalacznik, true);
    }
}

// ---------- Usuwanie, przywracanie, retencja ----------

[RequiresPermission("zalaczniki.usun")]
[AllowApiKey]
public sealed record UsunZalacznik(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunZalacznikHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ICurrentUser user, TimeProvider time, RetencjaZalacznikow retencja)
    : IRequestHandler<UsunZalacznik, Result>
{
    public async Task<Result> Handle(UsunZalacznik request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, true, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var teraz = time.GetUtcNow();
        var dzis = DateOnly.FromDateTime(teraz.UtcDateTime);

        // Retencja z polityki liczona także w chwili usuwania (dokument mógł zyskać datę po wgraniu pliku); retencji nigdy nie skracamy.
        zalacznik.PodniesRetencje(await retencja.KoniecAsync(wlasciciel.Value, zalacznik.WlascicielId, cancellationToken).ConfigureAwait(false));

        // Załącznik, który miał retencję (już wygasłą), usuwa wyłącznie właściciel firmy; w trakcie retencji odmawia reguła domeny.
        if (zalacznik.RetencjaDo is { } koniec && dzis > koniec
            && !await ZalacznikiSupport.MaAsync(permissions, ZalacznikiPermissions.UsunPoRetencji, cancellationToken).ConfigureAwait(false))
        {
            return ZalacznikiSupport.BrakUprawnienia(ZalacznikiPermissions.UsunPoRetencji);
        }

        return zalacznik.Usun(dzis, user.UserId?.Value, teraz);
    }
}

[RequiresPermission("zalaczniki.usun")]
[AllowApiKey]
public sealed record PrzywrocZalacznik(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocZalacznikHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions)
    : IRequestHandler<PrzywrocZalacznik, Result>
{
    public async Task<Result> Handle(PrzywrocZalacznik request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, true, cancellationToken).ConfigureAwait(false);
        return wlasciciel.IsFailure ? wlasciciel.Error : zalacznik.Przywroc();
    }
}

/// <summary>Ustawia koniec okresu retencji (do tego dnia włącznie załącznika nie można usunąć); <c>null</c> zdejmuje wygasłą lub nieustawioną retencję.</summary>
[RequiresPermission("zalaczniki.retencja")]
public sealed record UstawRetencjeZalacznika(Guid Id, DateOnly? RetencjaDo) : ICommand<ZalacznikDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UstawRetencjeZalacznikaHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, TimeProvider time)
    : IRequestHandler<UstawRetencjeZalacznika, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(UstawRetencjeZalacznika request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, true, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var wynik = zalacznik.UstawRetencje(request.RetencjaDo, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        return wynik.IsFailure ? wynik.Error : ZalacznikDto.Z(zalacznik, true);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record PobierzZalacznik(Guid Id) : IQuery<ZalacznikDto>, ITenantScoped;

internal sealed class PobierzZalacznikHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions)
    : IRequestHandler<PobierzZalacznik, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(PobierzZalacznik request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, false, cancellationToken).ConfigureAwait(false);
        return wlasciciel.IsFailure ? wlasciciel.Error : ZalacznikDto.Z(zalacznik, true);
    }
}

/// <summary>Lista/wyszukiwanie: po właścicielu (typ + id), fragmencie nazwy i typie treści; bez typu — tylko typy, które użytkownik może przeglądać.</summary>
[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record ListaZalacznikow(
    string? WlascicielTyp, Guid? WlascicielId, string? Fraza, string? TypTresci, bool Usuniete, int? Limit, string? Kursor, string? Tag = null, Guid? DokumentId = null,
    bool Kwarantanna = false)
    : IQuery<CursorPage<ZalacznikDto>>, ITenantScoped;

public sealed class ListaZalacznikowValidator : AbstractValidator<ListaZalacznikow>
{
    public ListaZalacznikowValidator()
    {
        RuleFor(x => x.WlascicielTyp).MaximumLength(Zalacznik.MaksymalnaDlugoscTypuWlasciciela);
        RuleFor(x => x.WlascicielId).Empty().When(x => string.IsNullOrEmpty(x.WlascicielTyp)).WithMessage("Identyfikator właściciela wymaga typu właściciela.");
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.TypTresci).MaximumLength(100);
        RuleFor(x => x.Tag).MaximumLength(TagZalacznika.MaksymalnaDlugosc);
        RuleFor(x => x.DokumentId).Empty().When(x => x.WlascicielId is not null).WithMessage("Podaj albo identyfikator właściciela, albo dokumentu.");
    }
}

internal sealed class ListaZalacznikowHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ICursorCodec cursors)
    : IRequestHandler<ListaZalacznikow, Result<CursorPage<ZalacznikDto>>>
{
    public async Task<Result<CursorPage<ZalacznikDto>>> Handle(ListaZalacznikow request, CancellationToken cancellationToken)
    {
        string[] typy;
        if (!string.IsNullOrEmpty(request.WlascicielTyp))
        {
            var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, request.WlascicielTyp, false, cancellationToken).ConfigureAwait(false);
            if (wlasciciel.IsFailure)
            {
                return wlasciciel.Error;
            }

            typy = [wlasciciel.Value.Typ];
        }
        else
        {
            var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
            typy = [.. ZalacznikiSupport.Dostepne(wlasciciele, efektywne).Select(w => w.Typ)];
        }

        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var kryteria = new KryteriaZalacznikow(
            typy, request.WlascicielId ?? request.DokumentId, request.Fraza?.Trim(), request.TypTresci?.Trim().ToLowerInvariant(), request.Usuniete, przesuniecie, page.Limit,
            string.IsNullOrWhiteSpace(request.Tag) ? null : TagZalacznika.Normalizuj(request.Tag), request.Kwarantanna);
        var wiersze = await zalaczniki.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
        return new CursorPage<ZalacznikDto>([.. wiersze.Take(page.Limit).Select(z => ZalacznikDto.Z(z, false))], next);
    }
}

/// <summary>Treść wersji (domyślnie bieżącej) do pobrania. Integralność (SHA-256) jest weryfikowana strumieniowo.</summary>
[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record PobierzTrescZalacznika(Guid Id, int? Wersja) : IQuery<TrescZalacznikaDto>, ITenantScoped;

internal sealed class PobierzTrescZalacznikaHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ZalacznikiContent tresci)
    : IRequestHandler<PobierzTrescZalacznika, Result<TrescZalacznikaDto>>
{
    public async Task<Result<TrescZalacznikaDto>> Handle(PobierzTrescZalacznika request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, false, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var numer = request.Wersja ?? zalacznik.AktualnaWersja;
        if (zalacznik.Wersje.FirstOrDefault(w => w.Numer == numer) is not { } wersja)
        {
            return ZalacznikiSupport.WersjaNieIstnieje;
        }

        if (!zalacznik.CzyMoznaSerwowac(numer))
        {
            return ZalacznikiSupport.Kwarantanna;
        }

        var strumien = await tresci.OtworzAsync(wersja, cancellationToken).ConfigureAwait(false);
        return strumien.IsFailure ? strumien.Error : new TrescZalacznikaDto(strumien.Value, wersja.Nazwa, wersja.TypTresci, wersja.Rozmiar, wersja.Sha256);
    }
}

internal sealed class ZalacznikiPermissionProvider : IPermissionProvider
{
    public string Modul => "Zalaczniki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("zalaczniki", "odczyt", "Podgląd i pobieranie załączników"),
        new("zalaczniki", "dodaj", "Dodawanie załączników i nowych wersji"),
        new("zalaczniki", "usun", "Usuwanie i przywracanie załączników"),
        new("zalaczniki", "retencja", "Ustawianie okresu retencji załączników", PermissionTags.TylkoWlasciciel),
        new("zalaczniki", "usun-po-retencji", "Usuwanie załączników po upływie retencji", PermissionTags.TylkoWlasciciel),
    ];
}
