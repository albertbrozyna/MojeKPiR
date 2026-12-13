using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.UkladyUI;

namespace MojeKpir.Application.UkladyUI;

public interface IUkladInterfejsuRepository
{
    void Add(UkladInterfejsu uklad);

    void AddWersja(UkladInterfejsuWersja wersja);

    void Remove(UkladInterfejsu uklad);

    void RemoveWersje(IEnumerable<UkladInterfejsuWersja> wersje);

    Task<UkladInterfejsu?> GetAsync(UkladInterfejsuId id, CancellationToken cancellationToken);

    /// <summary>Układy firmy oraz (gdy podano) użytkownika; opcjonalnie dla jednego zasobu.</summary>
    Task<IReadOnlyList<UkladInterfejsu>> ListAsync(Guid? uzytkownikId, string? zasob, CancellationToken cancellationToken);

    /// <summary>Układy dokładnie jednego zakresu (firma = <c>null</c>) dla zasobu.</summary>
    Task<IReadOnlyList<UkladInterfejsu>> ListZakresAsync(Guid? uzytkownikId, string zasob, CancellationToken cancellationToken);

    /// <summary>Aktywne układy firmy i (gdy podano) użytkownika dla zasobu — do rozwiązywania (użytkownik &gt; firma).</summary>
    Task<IReadOnlyList<UkladInterfejsu>> ListAktywneAsync(Guid? uzytkownikId, string zasob, CancellationToken cancellationToken);

    Task<IReadOnlyList<UkladInterfejsuWersja>> ListWersjeAsync(UkladInterfejsuId id, CancellationToken cancellationToken);
}

internal static class UkladySupport
{
    public const string ZakresFirma = "firma";
    public const string ZakresOsobisty = "ja";
    public const string ZrodloDomyslny = "domyslny";
    public const string UprawnienieOdczyt = "uklady.odczyt";
    public const string UprawnieniePreferencje = "uklady.preferencje";
    public const string UprawnienieFirma = "uklady.firma";

    public static readonly Error NieIstnieje = Error.NotFound("uklady.nie_istnieje", "Układ nie istnieje.");
    public static readonly Error WersjaNieIstnieje = Error.NotFound("uklady.wersja_nie_istnieje", "Wersja układu nie istnieje.");
    public static readonly Error ZasobNieznany = Error.NotFound("uklady.zasob_nieznany", "Nieznany zasób układu.");
    public static readonly Error BrakUzytkownika = Error.Forbidden("uklady.brak_uzytkownika", "Układy osobiste wymagają zalogowanego użytkownika.");
    public static readonly Error BrakUprawnieniaFirmy = Error.Forbidden("uklady.brak_uprawnienia_firmy", "Układ firmy wymaga uprawnienia uklady.firma.");
    public static readonly Error BrakUprawnieniaZasobu = Error.Forbidden("uklady.brak_uprawnienia_zasobu", "Brak uprawnienia do zasobu, którego dotyczy układ.");

    public static string Zrodlo(UkladInterfejsu u) => u.UzytkownikId is null ? ZakresFirma : "uzytkownik";

    public static string Zakres(UkladInterfejsu u) => u.UzytkownikId is null ? ZakresFirma : ZakresOsobisty;

    public static async Task<ActionContext> KontekstAsync(ICurrentPermissions permissions, CancellationToken cancellationToken) =>
        new((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());

    /// <summary>Kontekst z wszystkimi uprawnieniami katalogu — do walidacji kluczy pól (układ firmowy może dotyczyć pól niewidocznych dla edytującego).</summary>
    public static ActionContext PelnyKontekst(PermissionCatalog katalog) => new(katalog.All.Select(p => p.Kod).ToHashSet(StringComparer.Ordinal));

    /// <summary>Wyznacza właściciela układu: <c>null</c> dla firmy (wymaga <c>uklady.firma</c>), id użytkownika dla zakresu osobistego.</summary>
    public static async Task<Result<Guid?>> WlascicielAsync(string zakres, ICurrentPermissions permissions, ITenantContext tenant, CancellationToken cancellationToken)
    {
        if (zakres == ZakresFirma)
        {
            return (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Has(UprawnienieFirma) == true
                ? Result<Guid?>.Success(null)
                : BrakUprawnieniaFirmy;
        }

        return zakres == ZakresOsobisty && tenant.User is { } user ? Result<Guid?>.Success(user.Value) : BrakUzytkownika;
    }

    /// <summary>Ładuje układ, który bieżący użytkownik może zmieniać (własny albo firmowy z uprawnieniem); cudze osobiste = 404.</summary>
    public static async Task<Result<UkladInterfejsu>> ZaladujDoZmianyAsync(
        IUkladInterfejsuRepository repo, UkladZasoby zasoby, Guid id, ICurrentPermissions permissions, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var u = await repo.GetAsync(new UkladInterfejsuId(id), cancellationToken).ConfigureAwait(false);
        if (u is null || (u.UzytkownikId is { } wlasciciel && wlasciciel != tenant.User?.Value))
        {
            return NieIstnieje;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        if (u.UzytkownikId is null && efektywne?.Has(UprawnienieFirma) != true)
        {
            return BrakUprawnieniaFirmy;
        }

        if (zasoby.Find(u.Zasob) is { } zasob && efektywne?.Has(zasob.WymaganeUprawnienie) != true)
        {
            return BrakUprawnieniaZasobu;
        }

        return u;
    }

    /// <summary>Ładuje układ do odczytu: własny albo firmowy; cudze osobiste = 404.</summary>
    public static async Task<Result<UkladInterfejsu>> ZaladujDoOdczytuAsync(IUkladInterfejsuRepository repo, Guid id, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var u = await repo.GetAsync(new UkladInterfejsuId(id), cancellationToken).ConfigureAwait(false);
        return u is null || (u.UzytkownikId is { } wlasciciel && wlasciciel != tenant.User?.Value) ? NieIstnieje : u;
    }

    public static UkladDto Dto(UkladInterfejsu u, IUkladSerializer serializer) =>
        new(u.Id.Value, u.Zasob, Zakres(u), u.Nazwa, u.Aktywny, u.Wersja, u.WersjaSchematu, UkladJson.Parse(serializer, u.Tresc), u.UtworzonoO, u.ZmienionoO);

    /// <summary>Ogranicza historię wersji do <see cref="ReguliUkladow.MaksWersjiHistorii"/> (najstarsze są usuwane).</summary>
    public static async Task DodajDoHistoriiAsync(IUkladInterfejsuRepository repo, UkladInterfejsu u, UkladInterfejsuWersja nowa, CancellationToken cancellationToken)
    {
        repo.AddWersja(nowa);
        var istniejace = await repo.ListWersjeAsync(u.Id, cancellationToken).ConfigureAwait(false);
        var nadmiar = istniejace.Count + 1 - ReguliUkladow.MaksWersjiHistorii;
        if (nadmiar > 0)
        {
            repo.RemoveWersje(istniejace.OrderBy(w => w.Numer).Take(nadmiar));
        }
    }
}

internal sealed class UkladyPermissionProvider : IPermissionProvider
{
    public string Modul => "UkladyUI";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("uklady", "odczyt", "Podgląd układów interfejsu (formularze i listy) oraz katalogu pól"),
        new("uklady", "preferencje", "Własne układy interfejsu (widoczne tylko dla użytkownika)"),
        new("uklady", "firma", "Układy interfejsu całej firmy (udostępnianie, aktywacja, przywracanie)", PermissionTags.TylkoWlasciciel),
    ];
}

/// <summary>Czyszczenie i stosowanie układu względem bieżącego katalogu pól (czyste funkcje; testowalne bez bazy).</summary>
public static class UkladOczyszczanie
{
    /// <summary>
    /// Zwraca model zgodny z katalogiem: usuwa nieznane pola, wymusza widoczność pól, których nie można ukryć, dopisuje brakujące pola na końcu
    /// i zeruje odwołania do nieistniejących sekcji/zakładek. Dzięki temu nowe pola własne i pola z pluginów nigdy nie „znikają” z formularza.
    /// </summary>
    public static UkladModel Formularz(UkladModel model, IReadOnlyList<UkladPoleKatalogDto> katalog)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(katalog);
        var znane = katalog.ToDictionary(k => k.Klucz, StringComparer.Ordinal);
        var zakladki = model.Zakladki.Select(z => z.Id).ToHashSet(StringComparer.Ordinal);
        var sekcje = model.Sekcje.Select(z => z.Id).ToHashSet(StringComparer.Ordinal);
        var pola = new List<UkladPole>();
        var widziane = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in model.Pola)
        {
            if (p.Klucz is null || !znane.TryGetValue(p.Klucz, out var wpis) || !widziane.Add(p.Klucz))
            {
                continue;
            }

            pola.Add(p with
            {
                Widoczne = p.Widoczne || !wpis.MoznaUkryc,
                Sekcja = p.Sekcja is not null && sekcje.Contains(p.Sekcja) ? p.Sekcja : null,
            });
        }

        var kolejnosc = pola.Count == 0 ? 0 : pola.Max(p => p.Kolejnosc);
        foreach (var wpis in katalog.Where(k => !widziane.Contains(k.Klucz)))
        {
            kolejnosc += 10;
            pola.Add(new UkladPole(wpis.Klucz, true, Kolejnosc: kolejnosc));
        }

        return model with
        {
            Pola = pola,
            Kolumny = [],
            Sortowanie = null,
            Sekcje = [.. model.Sekcje.Select(s => s with { Zakladka = s.Zakladka is not null && zakladki.Contains(s.Zakladka) ? s.Zakladka : null })],
        };
    }

    /// <summary>Jak <see cref="Formularz"/> dla list: nieznane kolumny usuwane, brakujące dopisywane, co najmniej jedna kolumna widoczna.</summary>
    public static UkladModel Lista(UkladModel model, IReadOnlyList<UkladPoleKatalogDto> katalog)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(katalog);
        var znane = katalog.ToDictionary(k => k.Klucz, StringComparer.Ordinal);
        var kolumny = new List<UkladKolumna>();
        var widziane = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in model.Kolumny)
        {
            if (c.Klucz is not null && znane.ContainsKey(c.Klucz) && widziane.Add(c.Klucz))
            {
                kolumny.Add(c);
            }
        }

        var kolejnosc = kolumny.Count == 0 ? 0 : kolumny.Max(c => c.Kolejnosc);
        foreach (var wpis in katalog.Where(k => !widziane.Contains(k.Klucz)))
        {
            kolejnosc += 10;
            kolumny.Add(new UkladKolumna(wpis.Klucz, true, Kolejnosc: kolejnosc));
        }

        if (kolumny.Count > 0 && kolumny.All(c => !c.Widoczna))
        {
            kolumny = [.. kolumny.Select(c => c with { Widoczna = true })];
        }

        var sortowanie = model.Sortowanie is { } s && znane.TryGetValue(s.Klucz ?? string.Empty, out var w) && w.Sortowalne && s.Kierunek is "asc" or "desc" ? model.Sortowanie : null;
        return model with { Kolumny = kolumny, Pola = [], Sekcje = [], Zakladki = [], Sortowanie = sortowanie };
    }
}

/// <summary>Stosuje rozwiązany układ (użytkownik &gt; firma &gt; domyślny) do metadanych zasobu. Wołane przez handlery <c>metadane-*</c>.</summary>
public interface IUkladyUiApplier
{
    Task<(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad)> ZastosujFormularzAsync(string zasob, IReadOnlyList<FieldMetadata> pola, CancellationToken cancellationToken);

    Task<ListMetadata> ZastosujListeAsync(string zasob, ListMetadata lista, CancellationToken cancellationToken);

    /// <summary>Aktywny układ zasobu dla bieżącego użytkownika (użytkownik &gt; firma) bez stosowania do metadanych; <c>null</c> = domyślny.</summary>
    Task<(UkladInterfejsu Uklad, UkladModel Model)?> RozwiazAsync(string zasob, CancellationToken cancellationToken);
}

internal sealed class UkladyUiApplier(IUkladInterfejsuRepository repo, IUkladSerializer serializer, ITenantContext tenant) : IUkladyUiApplier
{
    public async Task<(UkladInterfejsu Uklad, UkladModel Model)?> RozwiazAsync(string zasob, CancellationToken cancellationToken)
    {
        if (tenant.Current is null)
        {
            return null;
        }

        var aktywne = await repo.ListAktywneAsync(tenant.User?.Value, zasob, cancellationToken).ConfigureAwait(false);
        var wybrany = aktywne.FirstOrDefault(u => u.UzytkownikId is not null && u.UzytkownikId == tenant.User?.Value) ?? aktywne.FirstOrDefault(u => u.UzytkownikId is null);
        if (wybrany is null)
        {
            return null;
        }

        return serializer.Deserialize(wybrany.Tresc) is { } model ? (wybrany, model) : null;
    }

    public async Task<(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad)> ZastosujFormularzAsync(
        string zasob, IReadOnlyList<FieldMetadata> pola, CancellationToken cancellationToken)
    {
        if (await RozwiazAsync(zasob, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return (pola, null);
        }

        // Pola niewidoczne dla użytkownika (Visible = false) nie trafiają do układu: układ nigdy nie ujawnia ani nie nadaje dostępu.
        var katalog = pola.Where(f => f.Visible).Select(f => new UkladPoleKatalogDto(f.Name, f.Label, f.Type, f.Required || f.RequiredWhen is not null, f.HasDefault || (!f.Required && f.RequiredWhen is null), false, false)).ToList();
        var model = UkladOczyszczanie.Formularz(r.Model, katalog);
        var wg = model.Pola.ToDictionary(p => p.Klucz, StringComparer.Ordinal);
        var sekcje = model.Sekcje.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var wynik = pola.Select(f =>
        {
            if (!wg.TryGetValue(f.Name, out var p))
            {
                return f;
            }

            return f with
            {
                Label = p.Etykieta ?? f.Label,
                Order = p.Kolejnosc,
                Section = p.Sekcja is not null && sekcje.TryGetValue(p.Sekcja, out var s) && s.Etykieta is not null ? s.Etykieta : f.Section,
                Editable = f.Editable && p.TylkoDoOdczytu != true,
            };
        }).OrderBy(f => f.Order).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();
        return (wynik, new UkladZastosowanyDto(r.Uklad.Id.Value, UkladySupport.Zrodlo(r.Uklad), r.Uklad.Wersja, r.Uklad.Nazwa, model));
    }

    public async Task<ListMetadata> ZastosujListeAsync(string zasob, ListMetadata lista, CancellationToken cancellationToken)
    {
        if (await RozwiazAsync(zasob, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return lista;
        }

        var katalog = lista.Columns.Select(c => new UkladPoleKatalogDto(c.Name, c.Label, c.Type, false, true, c.Sortable, false)).ToList();
        var model = UkladOczyszczanie.Lista(r.Model, katalog);
        var wg = model.Kolumny.ToDictionary(c => c.Klucz, StringComparer.Ordinal);
        var kolumny = lista.Columns
            .Where(c => !wg.TryGetValue(c.Name, out var k) || k.Widoczna)
            .Select(c => wg.TryGetValue(c.Name, out var k) ? c with { Label = k.Etykieta ?? c.Label, Order = k.Kolejnosc } : c)
            .OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();
        return lista with { Columns = kolumny, Uklad = new UkladZastosowanyDto(r.Uklad.Id.Value, UkladySupport.Zrodlo(r.Uklad), r.Uklad.Wersja, r.Uklad.Nazwa, model) };
    }
}
