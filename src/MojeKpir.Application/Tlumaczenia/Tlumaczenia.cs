using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tlumaczenia;

namespace MojeKpir.Application.Tlumaczenia;

// ---------- Porty (implementacja w Infrastructure) ----------

public interface INadpisaniaTlumaczenRepository
{
    void Add(NadpisanieTlumaczenia nadpisanie);

    void Remove(NadpisanieTlumaczenia nadpisanie);

    Task<NadpisanieTlumaczenia?> GetAsync(string jezyk, string klucz, CancellationToken cancellationToken);

    Task<IReadOnlyList<NadpisanieTlumaczenia>> ListAsync(string? jezyk, CancellationToken cancellationToken);
}

public interface IJezykiRepository
{
    Task<JezykFirmy?> GetFirmaAsync(CancellationToken cancellationToken);

    void AddFirma(JezykFirmy jezyk);

    Task<JezykUzytkownika?> GetUzytkownikAsync(UserId user, CancellationToken cancellationToken);

    void AddUzytkownik(JezykUzytkownika jezyk);

    void RemoveUzytkownik(JezykUzytkownika jezyk);
}

// ---------- DTO ----------

/// <summary>Katalog dla frontendu: scalone komunikaty (język domyślny jako baza, język żądany, nadpisania firmy) i wersja (ETag).</summary>
public sealed record KatalogDto(string Jezyk, string Wersja, IReadOnlyDictionary<string, string> Komunikaty);

public sealed record JezykDto(string Kod, string Nazwa, bool Domyslny, int Kluczy, int DoPrzetlumaczenia);

public sealed record UstawieniaJezykaDto(string? Uzytkownik, string? Firma, string Domyslny, string Biezacy, string Zrodlo);

public sealed record NadpisanieDto(string Jezyk, string Klucz, string Tekst, DateTimeOffset ZmienionoO)
{
    internal static NadpisanieDto Z(NadpisanieTlumaczenia n) => new(n.Jezyk, n.Klucz, n.Tekst, n.ZmienionoO);
}

public sealed record JezykBody(string? Jezyk);

public sealed record NadpisanieBody(string Jezyk, string Klucz, string Tekst);

public sealed record ImportNadpisanBody(CatalogFile Plik, bool Zastap = false);

public sealed record WynikImportuDto(int Dodano, int Zmieniono, int Usunieto, int Pominieto);

// ---------- Błędy ----------

internal static class TlumaczeniaErrors
{
    public static readonly Error JezykNieznany = Error.NotFound("tlumaczenia.jezyk_nieznany", "Nieznany język.");

    public static readonly Error KluczNieznany = Error.Validation("tlumaczenia.klucz_nieznany", "Nieznany klucz tłumaczenia (brak w katalogach modułów).");

    public static readonly Error LimitNadpisan = Error.BusinessRule("tlumaczenia.limit", $"Najwyżej {ReguliTlumaczen.MaksNadpisanWFirmie} nadpisań tłumaczeń w firmie.").WithArgs(("max", ReguliTlumaczen.MaksNadpisanWFirmie));
}

// ---------- Katalog dla frontendu (publiczny) ----------

public sealed record PobierzKatalogTlumaczen(string Jezyk) : IQuery<KatalogDto>;

internal sealed class PobierzKatalogTlumaczenHandler(
    TranslationCatalog catalog, ITenantContext tenant, ITenantTranslationOverrides overrides, ICurrentPermissions permissions)
    : IRequestHandler<PobierzKatalogTlumaczen, Result<KatalogDto>>
{
    public async Task<Result<KatalogDto>> Handle(PobierzKatalogTlumaczen request, CancellationToken cancellationToken)
    {
        var language = catalog.Resolve(request.Jezyk);
        if (language is null)
        {
            return TlumaczeniaErrors.JezykNieznany;
        }

        // Nadpisania firmy tylko dla aktywnego członka (kontekst tenanta z tokenu sam nie dowodzi członkostwa).
        var tenantId = tenant.Current;
        var include = tenantId is not null && await permissions.GetAsync(cancellationToken).ConfigureAwait(false) is not null;
        if (include)
        {
            await overrides.EnsureLoadedAsync(tenantId!.Value, cancellationToken).ConfigureAwait(false);
        }

        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        var tenantLayer = new Dictionary<string, string>(StringComparer.Ordinal);
        var layers = new List<string> { catalog.DefaultLanguage };
        if (!string.Equals(language, catalog.DefaultLanguage, StringComparison.OrdinalIgnoreCase))
        {
            layers.Add(language);
        }

        foreach (var layer in layers)
        {
            foreach (var (key, text) in catalog.Messages(layer))
            {
                merged[key] = text;
            }

            if (include)
            {
                foreach (var (key, text) in overrides.Snapshot(tenantId!.Value, layer))
                {
                    merged[key] = text;
                    tenantLayer[layer + ":" + key] = text;
                }
            }
        }

        return new KatalogDto(language, catalog.Fingerprint(language, tenantLayer), merged);
    }
}

public sealed record ListaJezykowTlumaczen : IQuery<IReadOnlyList<JezykDto>>;

internal sealed class ListaJezykowTlumaczenHandler(TranslationCatalog catalog) : IRequestHandler<ListaJezykowTlumaczen, Result<IReadOnlyList<JezykDto>>>
{
    public Task<Result<IReadOnlyList<JezykDto>>> Handle(ListaJezykowTlumaczen request, CancellationToken cancellationToken)
    {
        var source = catalog.Messages(catalog.DefaultLanguage).Keys.ToHashSet(StringComparer.Ordinal);
        var list = catalog.Languages.Select(l =>
        {
            var messages = catalog.Messages(l.Code);
            var missing = source.Count(k => !messages.ContainsKey(k)) + messages.Keys.Count(k => catalog.NeedsTranslation(l.Code, k));
            return new JezykDto(l.Code, l.Name, l.IsDefault, messages.Count, l.IsDefault ? 0 : missing);
        }).ToList();
        return Task.FromResult(Result<IReadOnlyList<JezykDto>>.Success(list));
    }
}

// ---------- Ustawienia języka ----------

public sealed record PobierzUstawieniaJezyka : IQuery<UstawieniaJezykaDto>;

internal sealed class PobierzUstawieniaJezykaHandler(
    ICurrentUser user, ICurrentLanguage current, ILanguagePreferences preferences, ICurrentPermissions permissions, ITenantContext tenant, IOptions<TlumaczeniaOptions> options)
    : IRequestHandler<PobierzUstawieniaJezyka, Result<UstawieniaJezykaDto>>
{
    public async Task<Result<UstawieniaJezykaDto>> Handle(PobierzUstawieniaJezyka request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var own = await preferences.GetUserLanguageAsync(userId, cancellationToken).ConfigureAwait(false);
        string? firm = null;
        if (tenant.Current is { } tenantId && await permissions.GetAsync(cancellationToken).ConfigureAwait(false) is not null)
        {
            firm = await preferences.GetFirmLanguageAsync(tenantId, cancellationToken).ConfigureAwait(false);
        }

        return new UstawieniaJezykaDto(own, firm, options.Value.JezykDomyslny, current.Code, current.Source.ToString());
    }
}

public sealed record UstawJezykUzytkownika(string? Jezyk) : ICommand;

public sealed class UstawJezykUzytkownikaValidator : AbstractValidator<UstawJezykUzytkownika>
{
    public UstawJezykUzytkownikaValidator() =>
        RuleFor(x => x.Jezyk).Must(j => j is null || j.Length == 0 || ReguliTlumaczen.PoprawnyKodJezyka(j)).WithMessage("Niepoprawny kod języka (np. pl, en, pt-BR).");
}

/// <summary>Ustawia (lub czyści, gdy puste) preferencję języka konta. Język musi być dostępny w katalogach.</summary>
internal sealed class UstawJezykUzytkownikaHandler(
    ICurrentUser user, IJezykiRepository repo, TranslationCatalog catalog, ILanguagePreferences preferences, IIdGenerator ids)
    : IRequestHandler<UstawJezykUzytkownika, Result>
{
    public async Task<Result> Handle(UstawJezykUzytkownika request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var existing = await repo.GetUzytkownikAsync(userId, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(request.Jezyk))
        {
            if (existing is not null)
            {
                repo.RemoveUzytkownik(existing);
            }
        }
        else
        {
            var language = catalog.Resolve(request.Jezyk);
            if (language is null)
            {
                return TlumaczeniaErrors.JezykNieznany;
            }

            if (existing is null)
            {
                var created = JezykUzytkownika.Utworz(new JezykUzytkownikaId(ids.NewId()), userId, language);
                if (created.IsFailure)
                {
                    return created.Error;
                }

                repo.AddUzytkownik(created.Value);
            }
            else
            {
                var changed = existing.Zmien(language);
                if (changed.IsFailure)
                {
                    return changed.Error;
                }
            }
        }

        preferences.InvalidateUser(userId);
        return Result.Success();
    }
}

[RequiresPermission("tlumaczenia.zarzadzanie")]
public sealed record UstawJezykFirmy(string? Jezyk) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "jezyk-firmy";

    string IAuditSubject.ResourceId => "firma";
}

public sealed class UstawJezykFirmyValidator : AbstractValidator<UstawJezykFirmy>
{
    public UstawJezykFirmyValidator() =>
        RuleFor(x => x.Jezyk).NotEmpty().Must(j => ReguliTlumaczen.PoprawnyKodJezyka(j)).WithMessage("Niepoprawny kod języka (np. pl, en, pt-BR).");
}

internal sealed class UstawJezykFirmyHandler(
    ITenantContext tenant, IJezykiRepository repo, TranslationCatalog catalog, ILanguagePreferences preferences, IIdGenerator ids)
    : IRequestHandler<UstawJezykFirmy, Result>
{
    public async Task<Result> Handle(UstawJezykFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        var language = catalog.Resolve(request.Jezyk);
        if (language is null)
        {
            return TlumaczeniaErrors.JezykNieznany;
        }

        var existing = await repo.GetFirmaAsync(cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var created = JezykFirmy.Utworz(new JezykFirmyId(ids.NewId()), tenantId, language);
            if (created.IsFailure)
            {
                return created.Error;
            }

            repo.AddFirma(created.Value);
        }
        else
        {
            var changed = existing.Zmien(language);
            if (changed.IsFailure)
            {
                return changed.Error;
            }
        }

        preferences.InvalidateFirm(tenantId);
        return Result.Success();
    }
}

// ---------- Nadpisania firmy ----------

[RequiresPermission("tlumaczenia.odczyt")]
public sealed record ListaNadpisanTlumaczen(string? Jezyk) : IQuery<IReadOnlyList<NadpisanieDto>>, ITenantScoped;

internal sealed class ListaNadpisanTlumaczenHandler(INadpisaniaTlumaczenRepository repo)
    : IRequestHandler<ListaNadpisanTlumaczen, Result<IReadOnlyList<NadpisanieDto>>>
{
    public async Task<Result<IReadOnlyList<NadpisanieDto>>> Handle(ListaNadpisanTlumaczen request, CancellationToken cancellationToken)
    {
        var jezyk = string.IsNullOrWhiteSpace(request.Jezyk) ? null : ReguliTlumaczen.Normalizuj(request.Jezyk);
        var list = await repo.ListAsync(jezyk, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<NadpisanieDto>>.Success(list.Select(NadpisanieDto.Z).ToList());
    }
}

[RequiresPermission("tlumaczenia.zarzadzanie")]
public sealed record UstawNadpisanieTlumaczenia(NadpisanieBody Dane) : ICommand<NadpisanieDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "tlumaczenie";

    string IAuditSubject.ResourceId => $"{Dane?.Jezyk}:{Dane?.Klucz}";
}

public sealed class UstawNadpisanieTlumaczeniaValidator : AbstractValidator<UstawNadpisanieTlumaczenia>
{
    public UstawNadpisanieTlumaczeniaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Jezyk).NotEmpty().Must(j => ReguliTlumaczen.PoprawnyKodJezyka(j)).WithMessage("Niepoprawny kod języka (np. pl, en, pt-BR).");
            RuleFor(x => x.Dane.Klucz).NotEmpty().Must(k => ReguliTlumaczen.PoprawnyKlucz(k)).WithMessage("Niepoprawny klucz tłumaczenia.");
            RuleFor(x => x.Dane.Tekst).NotEmpty().MaximumLength(ReguliTlumaczen.MaksTekst);
        });
    }
}

internal sealed class UstawNadpisanieTlumaczeniaHandler(
    ITenantContext tenant, INadpisaniaTlumaczenRepository repo, TranslationCatalog catalog, ITenantTranslationOverrides overrides, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UstawNadpisanieTlumaczenia, Result<NadpisanieDto>>
{
    public async Task<Result<NadpisanieDto>> Handle(UstawNadpisanieTlumaczenia request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        var d = request.Dane;
        var language = catalog.Resolve(d.Jezyk);
        if (language is null)
        {
            return TlumaczeniaErrors.JezykNieznany;
        }

        if (!catalog.AllKeys().Contains(d.Klucz, StringComparer.Ordinal))
        {
            return TlumaczeniaErrors.KluczNieznany;
        }

        var existing = await repo.GetAsync(language, d.Klucz, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            if ((await repo.ListAsync(null, cancellationToken).ConfigureAwait(false)).Count >= ReguliTlumaczen.MaksNadpisanWFirmie)
            {
                return TlumaczeniaErrors.LimitNadpisan;
            }

            var created = NadpisanieTlumaczenia.Utworz(new NadpisanieTlumaczeniaId(ids.NewId()), tenantId, language, d.Klucz, d.Tekst, time.GetUtcNow());
            if (created.IsFailure)
            {
                return created.Error;
            }

            repo.Add(created.Value);
            overrides.Invalidate(tenantId);
            return NadpisanieDto.Z(created.Value);
        }

        var changed = existing.ZmienTekst(d.Tekst, time.GetUtcNow());
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        overrides.Invalidate(tenantId);
        return NadpisanieDto.Z(existing);
    }
}

[RequiresPermission("tlumaczenia.zarzadzanie")]
public sealed record UsunNadpisanieTlumaczenia(string Jezyk, string Klucz) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "tlumaczenie";

    string IAuditSubject.ResourceId => $"{Jezyk}:{Klucz}";
}

public sealed class UsunNadpisanieTlumaczeniaValidator : AbstractValidator<UsunNadpisanieTlumaczenia>
{
    public UsunNadpisanieTlumaczeniaValidator()
    {
        RuleFor(x => x.Jezyk).NotEmpty().Must(j => ReguliTlumaczen.PoprawnyKodJezyka(j)).WithMessage("Niepoprawny kod języka (np. pl, en, pt-BR).");
        RuleFor(x => x.Klucz).NotEmpty().Must(k => ReguliTlumaczen.PoprawnyKlucz(k)).WithMessage("Niepoprawny klucz tłumaczenia.");
    }
}

internal sealed class UsunNadpisanieTlumaczeniaHandler(ITenantContext tenant, INadpisaniaTlumaczenRepository repo, ITenantTranslationOverrides overrides)
    : IRequestHandler<UsunNadpisanieTlumaczenia, Result>
{
    public async Task<Result> Handle(UsunNadpisanieTlumaczenia request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        var existing = await repo.GetAsync(ReguliTlumaczen.Normalizuj(request.Jezyk), request.Klucz, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return Error.NotFound("tlumaczenia.nadpisanie_nie_znaleziono", "Nie znaleziono nadpisania tłumaczenia.");
        }

        repo.Remove(existing);
        overrides.Invalidate(tenantId);
        return Result.Success();
    }
}

// ---------- Eksport / import ----------

/// <summary>Eksport JSON: <c>nadpisania</c> (nadpisania firmy, do ponownego importu) lub <c>katalog</c> (komunikaty modułów języka, np. jako baza do tłumaczenia).</summary>
[RequiresPermission("tlumaczenia.odczyt")]
public sealed record EksportujTlumaczenia(string Jezyk, bool Katalog) : IQuery<CatalogFile>, ITenantScoped;

internal sealed class EksportujTlumaczeniaHandler(TranslationCatalog catalog, INadpisaniaTlumaczenRepository repo)
    : IRequestHandler<EksportujTlumaczenia, Result<CatalogFile>>
{
    public async Task<Result<CatalogFile>> Handle(EksportujTlumaczenia request, CancellationToken cancellationToken)
    {
        var language = catalog.Resolve(request.Jezyk);
        if (language is null)
        {
            return TlumaczeniaErrors.JezykNieznany;
        }

        if (request.Katalog)
        {
            var messages = catalog.Messages(language);
            return new CatalogFile
            {
                Language = language,
                Module = "export",
                LanguageName = catalog.Languages.FirstOrDefault(l => l.Code == language)?.Name,
                Messages = messages.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
                NeedsTranslation = messages.Keys.Where(k => catalog.NeedsTranslation(language, k)).Order(StringComparer.Ordinal).ToList(),
            };
        }

        var list = await repo.ListAsync(language, cancellationToken).ConfigureAwait(false);
        return new CatalogFile
        {
            Language = language,
            Module = "tenant",
            Messages = list.OrderBy(n => n.Klucz, StringComparer.Ordinal).ToDictionary(n => n.Klucz, n => n.Tekst, StringComparer.Ordinal),
        };
    }
}

/// <summary>Import nadpisań z pliku katalogu; <c>Zastap</c> usuwa wcześniejsze nadpisania tego języka nieobecne w pliku.</summary>
[RequiresPermission("tlumaczenia.zarzadzanie")]
public sealed record ImportujNadpisaniaTlumaczen(ImportNadpisanBody Dane) : ICommand<WynikImportuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "tlumaczenie";

    string IAuditSubject.ResourceId => $"import:{Dane?.Plik?.Language}";
}

public sealed class ImportujNadpisaniaTlumaczenValidator : AbstractValidator<ImportujNadpisaniaTlumaczen>
{
    public ImportujNadpisaniaTlumaczenValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Plik).NotNull();
            When(x => x.Dane.Plik is not null, () =>
            {
                RuleFor(x => x.Dane.Plik.Language).NotEmpty().Must(j => ReguliTlumaczen.PoprawnyKodJezyka(j)).WithMessage("Niepoprawny kod języka (np. pl, en, pt-BR).");
                RuleFor(x => x.Dane.Plik.Messages).NotNull().Must(m => m is { Count: <= ReguliTlumaczen.MaksNadpisanWFirmie }).WithMessage($"Najwyżej {ReguliTlumaczen.MaksNadpisanWFirmie} wpisów.");
            });
        });
    }
}

internal sealed class ImportujNadpisaniaTlumaczenHandler(
    ITenantContext tenant, INadpisaniaTlumaczenRepository repo, TranslationCatalog catalog, ITenantTranslationOverrides overrides, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ImportujNadpisaniaTlumaczen, Result<WynikImportuDto>>
{
    public async Task<Result<WynikImportuDto>> Handle(ImportujNadpisaniaTlumaczen request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");
        }

        var file = request.Dane.Plik;
        var language = catalog.Resolve(file.Language);
        if (language is null)
        {
            return TlumaczeniaErrors.JezykNieznany;
        }

        var known = catalog.AllKeys().ToHashSet(StringComparer.Ordinal);
        var existing = (await repo.ListAsync(language, cancellationToken).ConfigureAwait(false)).ToDictionary(n => n.Klucz, StringComparer.Ordinal);
        var all = await repo.ListAsync(null, cancellationToken).ConfigureAwait(false);
        int added = 0, changed = 0, removed = 0, skipped = 0;
        var now = time.GetUtcNow();
        foreach (var (key, text) in file.Messages)
        {
            if (!known.Contains(key) || string.IsNullOrWhiteSpace(text) || text.Length > ReguliTlumaczen.MaksTekst)
            {
                skipped++;
                continue;
            }

            if (existing.Remove(key, out var current))
            {
                if (current.Tekst != text)
                {
                    changed += current.ZmienTekst(text, now).IsSuccess ? 1 : 0;
                }

                continue;
            }

            if (all.Count + added >= ReguliTlumaczen.MaksNadpisanWFirmie)
            {
                return TlumaczeniaErrors.LimitNadpisan;
            }

            var created = NadpisanieTlumaczenia.Utworz(new NadpisanieTlumaczeniaId(ids.NewId()), tenantId, language, key, text, now);
            if (created.IsFailure)
            {
                skipped++;
                continue;
            }

            repo.Add(created.Value);
            added++;
        }

        if (request.Dane.Zastap)
        {
            foreach (var leftover in existing.Values)
            {
                repo.Remove(leftover);
                removed++;
            }
        }

        overrides.Invalidate(tenantId);
        return new WynikImportuDto(added, changed, removed, skipped);
    }
}

// ---------- Uprawnienia ----------

internal sealed class TlumaczeniaPermissionProvider : IPermissionProvider
{
    public string Modul => "Tlumaczenia";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("tlumaczenia", "odczyt", "Podgląd i eksport nadpisań tłumaczeń firmy"),
        new("tlumaczenia", "zarzadzanie", "Zmiana języka firmy oraz własnego brzmienia komunikatów (nadpisania, import)", PermissionTags.TylkoWlasciciel),
    ];
}
