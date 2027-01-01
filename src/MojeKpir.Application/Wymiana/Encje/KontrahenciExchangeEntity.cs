using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Wymiana.Encje;

/// <summary>
/// Kontrahenci w wymianie danych (wzorzec dla kolejnych encji — docs/WYMIANA-DANYCH.md). Zapis idzie przez te same handlery co API
/// (<c>UtworzKontrahenta</c>/<c>ZmienKontrahenta</c>), więc obowiązują identyczne reguły domeny, walidacja NIP, duplikaty i pola własne.
/// Tożsamość rekordu to NIP (kontrahent bez NIP jest zawsze tworzony). Pola własne (<c>pw.klucz</c>) są kolumnami; wrażliwe i referencje są pominięte.
/// </summary>
internal sealed class KontrahenciExchangeEntity(
    IKontrahentRepository kontrahenci, ICustomFieldsService poleWlasne, ICustomFieldsAccessor accessor, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IExchangeEntity
{
    private const string PolaWlasneEntityType = "kontrahent";
    private static readonly string[] AddressKeys = ["adres.ulica", "adres.nrBudynku", "adres.nrLokalu", "adres.kodPocztowy", "adres.miejscowosc"];
    private static readonly string[] RodzajeOpcje = [.. Enum.GetNames<RodzajKontrahenta>()];
    private static readonly string[] IdentyfikatoryOpcje = [.. Enum.GetNames<RodzajIdentyfikatora>()];

    public string Code => "kontrahenci";

    public string Name => "Kontrahenci";

    public string ReadPermission => "kontrahenci.odczyt";

    public string WritePermission => "kontrahenci.edycja";

    public IReadOnlyList<ExchangeFilter> Filters { get; } =
    [
        new("q", "Szukaj (nazwa, NIP)", ExchangeFieldType.Text),
        new("oznaczenie", "Oznaczenie", ExchangeFieldType.Choice, ["dostawca", "odbiorca"]),
        new("kraj", "Kraj (ISO)", ExchangeFieldType.Text),
        new("zarchiwizowani", "Zarchiwizowani", ExchangeFieldType.Bool),
    ];

    private static readonly ExchangeField[] Core =
    [
        new("nazwa", "Nazwa", ExchangeFieldType.Text, Required: true, Aliases: ["nazwa kontrahenta", "nazwa firmy", "firma", "kontrahent", "name", "company", "company name"]),
        new("rodzaj", "Rodzaj kontrahenta", ExchangeFieldType.Choice, Options: RodzajeOpcje, Aliases: ["typ", "typ kontrahenta", "rodzaj kontrahenta", "type"], Hint: "Domyślnie Firma."),
        new("rodzajIdentyfikatora", "Rodzaj identyfikatora", ExchangeFieldType.Choice, Options: IdentyfikatoryOpcje, Aliases: ["typ identyfikatora"],
            Hint: "Gdy brak kolumny: 10 cyfr = Nip, dwie litery na początku = NumerVatUe, inaczej Zagraniczny."),
        new("identyfikator", "Identyfikator (NIP)", ExchangeFieldType.Text, IsIdentity: true, Aliases: ["nip", "numer nip", "nip kontrahenta", "identyfikator podatkowy", "tax id", "vat id", "vat number"],
            Hint: "Tożsamość rekordu: duplikaty wykrywane po NIP."),
        new("krajIdentyfikatora", "Kraj identyfikatora (ISO)", ExchangeFieldType.Text, Aliases: ["kraj nip"]),
        new("kraj", "Kraj (ISO)", ExchangeFieldType.Text, Aliases: ["country", "kod kraju", "panstwo"], Hint: "Domyślnie PL."),
        new("adres.ulica", "Ulica", ExchangeFieldType.Text, Aliases: ["ulica", "street", "adres", "ulica i numer"]),
        new("adres.nrBudynku", "Numer budynku", ExchangeFieldType.Text, Aliases: ["numer domu", "nr domu", "nr budynku", "building number"]),
        new("adres.nrLokalu", "Numer lokalu", ExchangeFieldType.Text, Aliases: ["nr lokalu", "numer mieszkania", "nr mieszkania", "apartment"]),
        new("adres.kodPocztowy", "Kod pocztowy", ExchangeFieldType.Text, Aliases: ["kod", "kod poczt", "zip", "zip code", "postal code", "postcode"]),
        new("adres.miejscowosc", "Miejscowość", ExchangeFieldType.Text, Aliases: ["miasto", "city", "town"]),
        new("email", "E-mail", ExchangeFieldType.Text, Aliases: ["e-mail", "mail", "adres email", "adres e-mail"]),
        new("telefon", "Telefon", ExchangeFieldType.Text, Aliases: ["tel", "nr telefonu", "numer telefonu", "phone", "telephone"]),
        new("dostawca", "Dostawca", ExchangeFieldType.Bool, Aliases: ["supplier", "vendor"]),
        new("odbiorca", "Odbiorca", ExchangeFieldType.Bool, Aliases: ["klient", "nabywca", "customer", "client"]),
        new("domyslnyTerminPlatnosciDni", "Domyślny termin płatności (dni)", ExchangeFieldType.Number, Aliases: ["termin platnosci", "termin płatności", "termin", "payment term"]),
        new("notatki", "Notatki", ExchangeFieldType.Text, Aliases: ["uwagi", "notatka", "komentarz", "notes", "comment"]),
    ];

    public async Task<IReadOnlyList<ExchangeField>> FieldsAsync(CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(PolaWlasneEntityType, cancellationToken).ConfigureAwait(false);
        return [.. Core, .. PolaWlasneWymiany.Kolumny(poleWlasne.Loaded(PolaWlasneEntityType))];
    }

    // ---------- Import ----------

    /// <summary>Zinterpretowany wiersz: dane do zapisu (kompletne przy tworzeniu, nałożone na istniejące przy aktualizacji) albo problemy.</summary>
    private sealed record Prepared(KontrahentDane Dane, IReadOnlyDictionary<string, FieldNode> Custom, IReadOnlyList<ExchangeIssue> Issues, string? Nip);

    private Prepared Prepare(IReadOnlyDictionary<string, string?> v, ExchangeRowContext ctx, KontrahentDto? existing)
    {
        var issues = new List<ExchangeIssue>();
        string? T(string key) => v.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        bool Has(string key) => T(key) is not null;

        var nazwa = Has("nazwa") ? T("nazwa") : existing?.Nazwa;
        if (string.IsNullOrWhiteSpace(nazwa))
        {
            issues.Add(new("nazwa", "wymiana.wymagane", "Nazwa jest wymagana."));
        }

        var rodzaj = Enum.TryParse<RodzajKontrahenta>(existing?.Rodzaj, out var er) ? er : RodzajKontrahenta.Firma;
        if (Has("rodzaj"))
        {
            if (ParseEnum<RodzajKontrahenta>(T("rodzaj")!) is { } r)
            {
                rodzaj = r;
            }
            else
            {
                issues.Add(new("rodzaj", "wymiana.wartosc", $"Nieznany rodzaj kontrahenta „{T("rodzaj")}” (dozwolone: {string.Join(", ", RodzajeOpcje)})."));
            }
        }

        var identyfikator = Has("identyfikator") ? T("identyfikator") : existing?.Identyfikator;
        var rodzajId = Enum.TryParse<RodzajIdentyfikatora>(existing?.RodzajIdentyfikatora, out var ei) ? ei : RodzajIdentyfikatora.Brak;
        if (Has("rodzajIdentyfikatora"))
        {
            if (ParseEnum<RodzajIdentyfikatora>(T("rodzajIdentyfikatora")!) is { } ri)
            {
                rodzajId = ri;
            }
            else
            {
                issues.Add(new("rodzajIdentyfikatora", "wymiana.wartosc", $"Nieznany rodzaj identyfikatora „{T("rodzajIdentyfikatora")}” (dozwolone: {string.Join(", ", IdentyfikatoryOpcje)})."));
            }
        }
        else if (Has("identyfikator"))
        {
            rodzajId = InferIdentifier(identyfikator!);
        }
        else if (existing is null)
        {
            rodzajId = RodzajIdentyfikatora.Brak;
        }

        var kraj = Has("kraj") ? T("kraj")!.ToUpperInvariant() : existing?.Kraj ?? "PL";
        var krajId = Has("krajIdentyfikatora") ? T("krajIdentyfikatora")!.ToUpperInvariant() : existing?.KrajIdentyfikatora;
        if (rodzajId == RodzajIdentyfikatora.Zagraniczny && krajId is null && Has("identyfikator"))
        {
            krajId = kraj;
        }

        AdresDto? adres = existing?.Adres;
        var hasAddress = AddressKeys.Any(Has);
        if (hasAddress)
        {
            adres = new AdresDto(
                Has("adres.ulica") ? T("adres.ulica") : existing?.Adres?.Ulica,
                Has("adres.nrBudynku") ? T("adres.nrBudynku") : existing?.Adres?.NrBudynku,
                Has("adres.nrLokalu") ? T("adres.nrLokalu") : existing?.Adres?.NrLokalu,
                Has("adres.kodPocztowy") ? T("adres.kodPocztowy") : existing?.Adres?.KodPocztowy,
                Has("adres.miejscowosc") ? T("adres.miejscowosc") : existing?.Adres?.Miejscowosc,
                existing?.Adres?.Kraj ?? kraj);
        }

        bool Flag(string key, bool current)
        {
            if (!Has(key))
            {
                return current;
            }

            if (ExchangeValues.ParseBool(T(key)) is { } b)
            {
                return b;
            }

            issues.Add(new(key, "wymiana.wartosc", $"Oczekiwano tak/nie (true/false, 1/0), otrzymano „{T(key)}”."));
            return current;
        }

        var dostawca = Flag("dostawca", existing?.Dostawca ?? false);
        var odbiorca = Flag("odbiorca", existing?.Odbiorca ?? false);
        if (existing is null && !dostawca && !odbiorca && !Has("dostawca") && !Has("odbiorca"))
        {
            odbiorca = true; // domyślne oznaczenie nowego kontrahenta bez kolumn dostawca/odbiorca (udokumentowane w WYMIANA-DANYCH.md)
        }

        var termin = existing?.DomyslnyTerminPlatnosciDni;
        if (Has("domyslnyTerminPlatnosciDni"))
        {
            if (ExchangeValues.ParseDecimal(T("domyslnyTerminPlatnosciDni"), ctx.Options) is { } d && d == decimal.Truncate(d) && d is >= 0 and <= Kontrahent.MaksymalnyTermin)
            {
                termin = (int)d;
            }
            else
            {
                issues.Add(new("domyslnyTerminPlatnosciDni", "wymiana.wartosc", $"Termin płatności: liczba całkowita 0–{Kontrahent.MaksymalnyTermin}."));
            }
        }

        var custom = PolaWlasneWymiany.Czytaj(poleWlasne.Loaded(PolaWlasneEntityType), v, ctx.Options, issues);
        var dane = new KontrahentDane(
            rodzaj, rodzajId, identyfikator, krajId, nazwa, adres, kraj, Has("email") ? T("email") : existing?.Email, Has("telefon") ? T("telefon") : existing?.Telefon,
            dostawca, odbiorca, termin, Has("notatki") ? T("notatki") : existing?.Notatki);
        var nip = rodzajId == RodzajIdentyfikatora.Nip && identyfikator is not null && Nip.Create(identyfikator) is { IsSuccess: true } n ? n.Value.Value : null;
        return new Prepared(dane, custom, issues, nip);
    }

    private static T? ParseEnum<T>(string text)
        where T : struct, Enum
    {
        var n = WymianaSupport.NormalizeHeader(text);
        foreach (var value in Enum.GetValues<T>())
        {
            if (WymianaSupport.NormalizeHeader(value.ToString()) == n || WymianaSupport.NormalizeHeader(Label(value)) == n)
            {
                return value;
            }
        }

        return null;
    }

    private static string Label<T>(T value)
        where T : struct, Enum => value switch
    {
        RodzajKontrahenta.Firma => "Firma",
        RodzajKontrahenta.OsobaFizycznaNieprowadzacaDzialalnosci => "Osoba fizyczna (bez działalności)",
        RodzajKontrahenta.PodmiotZagraniczny => "Podmiot zagraniczny",
        RodzajKontrahenta.JednostkaPubliczna => "Jednostka publiczna",
        RodzajIdentyfikatora.Nip => "NIP",
        RodzajIdentyfikatora.NumerVatUe => "Numer VAT UE",
        RodzajIdentyfikatora.Zagraniczny => "Identyfikator zagraniczny",
        _ => value.ToString(),
    };

    private static RodzajIdentyfikatora InferIdentifier(string text)
    {
        var n = Nip.Normalize(text);
        if (n.Length == 10 && n.All(char.IsAsciiDigit))
        {
            return RodzajIdentyfikatora.Nip;
        }

        var t = text.Trim();
        return t.Length > 2 && char.IsAsciiLetter(t[0]) && char.IsAsciiLetter(t[1]) ? RodzajIdentyfikatora.NumerVatUe : RodzajIdentyfikatora.Zagraniczny;
    }

    public async Task<ExchangeRowCheck> CheckAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(PolaWlasneEntityType, cancellationToken).ConfigureAwait(false);
        var first = Prepare(values, context, null);
        var existing = first.Nip is { } nip ? await kontrahenci.FindActiveByNipAsync(nip, null, cancellationToken).ConfigureAwait(false) : null;
        var prepared = first;
        if (existing is not null && context.Mode == ExchangeImportMode.Update)
        {
            prepared = Prepare(values, context, KontrahentDto.Z(existing));
        }

        var issues = new List<ExchangeIssue>(prepared.Issues);
        if (tenant.Current is not { } tenantId)
        {
            issues.Add(new(null, "wymiana.brak_tenanta", "Brak kontekstu firmy."));
            return ExchangeRowCheck.Invalid(issues);
        }

        var mapped = prepared.Dane.DoDomeny();
        if (mapped.IsFailure)
        {
            issues.Add(new(null, mapped.Error.Code, mapped.Error.Message));
        }
        else
        {
            // Walidacja domenowa na obiekcie jednorazowym (nie trafia do repozytorium): te same reguły co UtworzKontrahenta/ZmienKontrahenta.
            var probe = Kontrahent.Utworz(new KontrahentId(ids.NewId()), tenantId, mapped.Value, time.GetUtcNow());
            if (probe.IsFailure)
            {
                var szczegoly = probe.Error.Details is { Count: > 0 } d ? string.Join(' ', d.Values.SelectMany(v => v is IEnumerable<string> xs ? xs : [v?.ToString() ?? string.Empty])) : null;
                issues.Add(new(FieldOf(probe.Error.Code), probe.Error.Code, szczegoly is { Length: > 0 } ? $"{probe.Error.Message} {szczegoly}" : probe.Error.Message));
            }
            else
            {
                if (existing is not null)
                {
                    accessor.Set(probe.Value, accessor.Get(existing));
                }

                var custom = await poleWlasne.ApplyAsync(PolaWlasneEntityType, probe.Value, probe.Value.Id.Value, prepared.Custom.Count == 0 && existing is not null ? null : prepared.Custom, existing is null, cancellationToken).ConfigureAwait(false);
                if (custom.IsFailure)
                {
                    if (custom.Error.Details is { Count: > 0 } details)
                    {
                        issues.AddRange(details.SelectMany(d => d.Value.Select(m => new ExchangeIssue(d.Key, custom.Error.Code, m))));
                    }
                    else
                    {
                        issues.Add(new(null, custom.Error.Code, custom.Error.Message));
                    }
                }
            }
        }

        if (issues.Count > 0)
        {
            return new ExchangeRowCheck(ExchangeRowAction.Error, probeKey(prepared, existing), issues);
        }

        if (existing is null)
        {
            return new ExchangeRowCheck(ExchangeRowAction.Create, prepared.Nip, []);
        }

        return context.Mode == ExchangeImportMode.Update
            ? new ExchangeRowCheck(ExchangeRowAction.Update, prepared.Nip, [], $"aktualizacja kontrahenta {existing.Id.Value}")
            : new ExchangeRowCheck(ExchangeRowAction.Skip, prepared.Nip, [], $"istnieje (id: {existing.Id.Value})");

        static string? probeKey(Prepared p, Kontrahent? e) => p.Nip ?? e?.Nip;
    }

    private static string? FieldOf(string code) => code switch
    {
        var c when c.Contains("nip", StringComparison.OrdinalIgnoreCase) => "identyfikator",
        var c when c.Contains("nazw", StringComparison.OrdinalIgnoreCase) => "nazwa",
        var c when c.Contains("email", StringComparison.OrdinalIgnoreCase) => "email",
        _ => null,
    };

    public async Task<Result<ExchangeRowAction>> ApplyAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        await poleWlasne.PreloadAsync(PolaWlasneEntityType, cancellationToken).ConfigureAwait(false);
        var first = Prepare(values, context, null);
        var existing = first.Nip is { } nip ? await kontrahenci.FindActiveByNipAsync(nip, null, cancellationToken).ConfigureAwait(false) : null;
        if (existing is not null && context.Mode == ExchangeImportMode.Skip)
        {
            return ExchangeRowAction.Skip;
        }

        if (existing is null)
        {
            var created = await new UtworzKontrahentaHandler(kontrahenci, tenant, ids, time, poleWlasne)
                .Handle(new UtworzKontrahenta(first.Dane with { PolaWlasne = first.Custom.Count == 0 ? null : first.Custom }), cancellationToken).ConfigureAwait(false);
            return created.IsFailure ? created.Error : ExchangeRowAction.Create;
        }

        var merged = Prepare(values, context, KontrahentDto.Z(existing));
        var updated = await new ZmienKontrahentaHandler(kontrahenci, poleWlasne)
            .Handle(new ZmienKontrahenta(existing.Id.Value, merged.Dane with { PolaWlasne = merged.Custom.Count == 0 ? null : merged.Custom }), cancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error : ExchangeRowAction.Update;
    }

    // ---------- Eksport ----------

    public async Task<Result<ExchangeExportData>> ExportAsync(ExchangeExportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var fields = await FieldsAsync(cancellationToken).ConfigureAwait(false);
        var columns = fields;
        if (request.Columns is { Count: > 0 } wanted)
        {
            var unknown = wanted.Where(c => fields.All(f => f.Key != c)).ToList();
            if (unknown.Count > 0)
            {
                return Error.Validation("wymiana.eksport.kolumny", $"Nieznane kolumny: {string.Join(", ", unknown)}.");
            }

            columns = [.. fields.Where(f => wanted.Contains(f.Key))];
        }

        string? Filter(string name) => request.Filters.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
        var oznaczenie = Filter("oznaczenie");
        if (oznaczenie is not (null or "dostawca" or "odbiorca"))
        {
            return Error.Validation("wymiana.eksport.filtr", "Oznaczenie: dostawca lub odbiorca.");
        }

        var kraj = Filter("kraj");
        if (kraj is { Length: not 2 })
        {
            return Error.Validation("wymiana.eksport.filtr", "Kraj: dwuliterowy kod ISO.");
        }

        var fraza = Filter("q");
        if (fraza is { Length: < 2 or > 100 })
        {
            return Error.Validation("wymiana.eksport.filtr", "Fraza: 2–100 znaków.");
        }

        var zarchiwizowani = ExchangeValues.ParseBool(Filter("zarchiwizowani")) ?? false;
        var rows = new List<IReadOnlyList<object?>>();
        var truncated = false;
        const int pageSize = 500;
        for (var skip = 0; ; skip += pageSize)
        {
            var page = await kontrahenci.SearchAsync(
                new KryteriaKontrahentow(fraza, oznaczenie == "dostawca" ? true : null, oznaczenie == "odbiorca" ? true : null, kraj?.ToUpperInvariant(), zarchiwizowani, "nazwa", false, skip, pageSize),
                cancellationToken).ConfigureAwait(false);
            foreach (var k in page.Take(pageSize))
            {
                if (rows.Count >= request.MaxRows)
                {
                    truncated = true;
                    break;
                }

                var pw = await poleWlasne.ReadAsync(PolaWlasneEntityType, k, k.Id.Value, false, cancellationToken).ConfigureAwait(false);
                rows.Add([.. columns.Select(c => Value(k, pw, c))]);
            }

            if (truncated || page.Count <= pageSize)
            {
                break;
            }
        }

        return new ExchangeExportData(Code, Name, columns, rows, time.GetUtcNow(), truncated);
    }

    private static object? Value(Kontrahent k, IReadOnlyDictionary<string, FieldNode>? pw, ExchangeField column)
    {
        if (column.Custom)
        {
            return PolaWlasneWymiany.Wartosc(pw, column);
        }

        return column.Key switch
        {
            "nazwa" => k.Nazwa,
            "rodzaj" => k.Rodzaj.ToString(),
            "rodzajIdentyfikatora" => k.RodzajIdentyfikatora.ToString(),
            "identyfikator" => k.Identyfikator,
            "krajIdentyfikatora" => k.KrajIdentyfikatora,
            "kraj" => k.Kraj,
            "adres.ulica" => k.Adres?.Ulica,
            "adres.nrBudynku" => k.Adres?.NrBudynku,
            "adres.nrLokalu" => k.Adres?.NrLokalu,
            "adres.kodPocztowy" => k.Adres?.KodPocztowy,
            "adres.miejscowosc" => k.Adres?.Miejscowosc,
            "email" => k.Email,
            "telefon" => k.Telefon,
            "dostawca" => k.Dostawca,
            "odbiorca" => k.Odbiorca,
            "domyslnyTerminPlatnosciDni" => k.DomyslnyTerminPlatnosciDni is { } t ? (object)t : null,
            "notatki" => k.Notatki,
            _ => null,
        };
    }
}
