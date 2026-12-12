using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Wymiana.Formaty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

public sealed class ZadanieImportuValidator : AbstractValidator<ZadanieImportu>
{
    public ZadanieImportuValidator()
    {
        RuleFor(x => x.Encja).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Format).MaximumLength(40);
        RuleFor(x => x.Plik).NotNull();
        RuleFor(x => x.Tryb).MaximumLength(20);
        RuleFor(x => x.Mapowanie).Must(m => m is null || m.Count <= ReguliWymiany.MaksKolumn).WithMessage($"Mapowanie: najwyżej {ReguliWymiany.MaksKolumn} kolumn.");
    }
}

internal static class ImportSupport
{
    public static RaportImportuDto Raport(AnalizaImportu a, int maksBledow, int wierszyProbki, Guid? poprzedni, TabularData dane, string? kodowanie)
    {
        var bledy = new List<WierszBleduDto>();
        var obciete = false;
        foreach (var w in a.Wiersze.Where(w => w.Akcja == ExchangeRowAction.Error))
        {
            foreach (var issue in w.Check.Issues)
            {
                if (bledy.Count >= maksBledow)
                {
                    obciete = true;
                    break;
                }

                bledy.Add(new WierszBleduDto(w.Nr, issue.Field, issue.Code, issue.Message));
            }

            if (obciete)
            {
                break;
            }
        }

        var probka = a.Wiersze.Take(wierszyProbki)
            .Select(w => new WierszPodgladuDto(w.Nr, w.Akcja.ToString().ToLowerInvariant(), w.Uwaga, w.Wartosci))
            .ToList();
        var ostrzezenia = new List<string>();
        if (poprzedni is not null)
        {
            ostrzezenia.Add("Ten sam plik z tym samym mapowaniem i trybem został już zaimportowany — zatwierdzenie zwróci istniejący import.");
        }

        if (a.Puste > 0)
        {
            ostrzezenia.Add($"Pominięto {a.Puste} pustych wierszy.");
        }

        return new RaportImportuDto(
            a.Encja.Code, a.Format.Code, kodowanie, a.TrybKod, dane.Headers, a.Mapowanie, a.Wiersze.Count, a.Nowe, a.Aktualizacje, a.DuplikatyWBazie, a.DuplikatyWPliku, a.Bledne, a.Puste,
            bledy, obciete, probka, ostrzezenia, poprzedni, a.Bledne == 0);
    }

    public static string? Kodowanie(IDataExchangeFormat format, byte[] tresc) => format.Code == "csv" ? TextDecoding.Detect(tresc) : null;
}

// ---------- Rozpoznanie pliku (krok „kolumny”) ----------

/// <summary>Rozpoznaje plik: format, kodowanie, nagłówki, próbka i propozycja mapowania (z uwzględnieniem aliasów pól); nic nie zapisuje.</summary>
[RequiresPermission("wymiana.import")]
[AllowApiKey]
public sealed record RozpoznajPlikWymiany(string Encja, string? Format, PlikWymiany Plik, Guid? ProfilId, OpcjeFormatu? Opcje) : IQuery<RozpoznanyPlikDto>, ITenantScoped;

public sealed class RozpoznajPlikWymianyValidator : AbstractValidator<RozpoznajPlikWymiany>
{
    public RozpoznajPlikWymianyValidator()
    {
        RuleFor(x => x.Encja).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Format).MaximumLength(40);
        RuleFor(x => x.Plik).NotNull();
    }
}

internal sealed class RozpoznajPlikWymianyHandler(ImportAnalyzer analyzer, RejestrEncjiWymiany encje, ICurrentPermissions permissions, IOptions<WymianaOptions> options)
    : IRequestHandler<RozpoznajPlikWymiany, Result<RozpoznanyPlikDto>>
{
    public async Task<Result<RozpoznanyPlikDto>> Handle(RozpoznajPlikWymiany request, CancellationToken cancellationToken)
    {
        var encja = WymianaSupport.Znajdz(encje, request.Encja, await permissions.GetAsync(cancellationToken).ConfigureAwait(false), wymagajZapisu: true);
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var odczyt = await analyzer.OdczytajAsync(request.Encja, request.Format, request.Plik, request.ProfilId, request.Opcje, cancellationToken).ConfigureAwait(false);
        if (odczyt.IsFailure)
        {
            return odczyt.Error;
        }

        var (format, opcje, profil, dane) = odczyt.Value;
        var pola = await encja.Value.FieldsAsync(cancellationToken).ConfigureAwait(false);
        var sugestie = dane.Headers.Count > 0 ? WymianaSupport.Suggest(dane.Headers, pola) : new Dictionary<string, string>();
        var probka = dane.Rows.Take(options.Value.WierszyPodgladu).ToList();
        _ = profil;
        _ = opcje;
        return new RozpoznanyPlikDto(format.Code, ImportSupport.Kodowanie(format, request.Plik.Tresc), dane.Headers, dane.ColumnCount, dane.Rows.Count, probka, sugestie, dane.EntityCode);
    }
}

// ---------- Podgląd (dry-run) ----------

/// <summary>Podgląd importu bez zapisu: raport z liczbami (nowe, aktualizacje, duplikaty w bazie i w pliku, błędne), błędami wierszy i próbką.</summary>
[RequiresPermission("wymiana.import")]
[AllowApiKey]
public sealed record PodgladImportuWymiany(ZadanieImportu Zadanie) : IQuery<RaportImportuDto>, ITenantScoped;

public sealed class PodgladImportuWymianyValidator : AbstractValidator<PodgladImportuWymiany>
{
    public PodgladImportuWymianyValidator() => RuleFor(x => x.Zadanie).NotNull().SetValidator(new ZadanieImportuValidator());
}

internal sealed class PodgladImportuWymianyHandler(
    ImportAnalyzer analyzer, RejestrEncjiWymiany encje, ICurrentPermissions permissions, IImportWymianyRepository importy, IOptions<WymianaOptions> options)
    : IRequestHandler<PodgladImportuWymiany, Result<RaportImportuDto>>
{
    public async Task<Result<RaportImportuDto>> Handle(PodgladImportuWymiany request, CancellationToken cancellationToken)
    {
        var z = request.Zadanie;
        var encja = WymianaSupport.Znajdz(encje, z.Encja, await permissions.GetAsync(cancellationToken).ConfigureAwait(false), wymagajZapisu: true);
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var analiza = await analyzer.AnalizujAsync(encja.Value, z, cancellationToken).ConfigureAwait(false);
        if (analiza.IsFailure)
        {
            return analiza.Error;
        }

        var a = analiza.Value;
        var odcisk = WymianaSupport.Odcisk(z.Plik.Sha256, a.Encja.Code, a.Format.Code, a.Mapowanie, a.TrybKod, a.Opcje);
        var poprzedni = await importy.FindByOdciskAsync(a.Encja.Code, odcisk, cancellationToken).ConfigureAwait(false);
        return ImportSupport.Raport(a, options.Value.MaksBledowWRaporcie, options.Value.WierszyPodgladu, poprzedni?.Id.Value, a.Dane, ImportSupport.Kodowanie(a.Format, z.Plik.Tresc));
    }
}

// ---------- Zatwierdzenie ----------

/// <summary>
/// Zatwierdzenie importu w jednej transakcji (wszystko albo nic): ta sama analiza co podgląd, potem zapis wierszy przez reguły domeny encji. Błędne wiersze blokują
/// zatwierdzenie, chyba że <c>PominBledne</c>. Idempotencja: nagłówek <c>Idempotency-Key</c> oraz odcisk (plik + mapowanie + tryb) — powtórzenie zwraca istniejący import.
/// </summary>
[RequiresPermission("wymiana.import")]
public sealed record ZatwierdzImportWymiany(ZadanieImportu Zadanie) : ICommand<ZatwierdzonyImportWymianyDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class ZatwierdzImportWymianyValidator : AbstractValidator<ZatwierdzImportWymiany>
{
    public ZatwierdzImportWymianyValidator() => RuleFor(x => x.Zadanie).NotNull().SetValidator(new ZadanieImportuValidator());
}

internal sealed class ZatwierdzImportWymianyHandler(
    ImportAnalyzer analyzer, RejestrEncjiWymiany encje, ICurrentPermissions permissions, IImportWymianyRepository importy, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZatwierdzImportWymiany, Result<ZatwierdzonyImportWymianyDto>>
{
    public async Task<Result<ZatwierdzonyImportWymianyDto>> Handle(ZatwierdzImportWymiany request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var z = request.Zadanie;
        var encja = WymianaSupport.Znajdz(encje, z.Encja, await permissions.GetAsync(cancellationToken).ConfigureAwait(false), wymagajZapisu: true);
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var analiza = await analyzer.AnalizujAsync(encja.Value, z, cancellationToken).ConfigureAwait(false);
        if (analiza.IsFailure)
        {
            return analiza.Error;
        }

        var a = analiza.Value;
        var odcisk = WymianaSupport.Odcisk(z.Plik.Sha256, a.Encja.Code, a.Format.Code, a.Mapowanie, a.TrybKod, a.Opcje);
        if (await importy.FindByOdciskAsync(a.Encja.Code, odcisk, cancellationToken).ConfigureAwait(false) is { } istniejacy)
        {
            return new ZatwierdzonyImportWymianyDto(ImportWymianyDto.Z(istniejacy), true);
        }

        if (a.Bledne > 0 && !z.PominBledne)
        {
            var przyklady = a.Wiersze.Where(w => w.Akcja == ExchangeRowAction.Error).Take(5)
                .ToDictionary(w => $"wiersz.{w.Nr}", w => w.Check.Issues.Select(i => i.Message).ToArray());
            return Error.BusinessRule("wymiana.bledy", $"Plik ma {a.Bledne} błędnych wierszy — popraw plik albo zatwierdź z pominięciem błędnych (pominBledne=true). Szczegóły w podglądzie.") with { Details = przyklady };
        }

        var ctx = new ExchangeRowContext(a.Tryb, a.Opcje);
        int utworzono = 0, zaktualizowano = 0, pominieto = a.Bledne + a.DuplikatyWPliku;
        foreach (var w in a.Wiersze)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (w.Akcja is not (ExchangeRowAction.Create or ExchangeRowAction.Update))
            {
                if (w.Akcja == ExchangeRowAction.Skip && w.Uwaga?.StartsWith("duplikat w pliku", StringComparison.Ordinal) != true)
                {
                    pominieto++;
                }

                continue;
            }

            var wynik = await encja.Value.ApplyAsync(w.Wartosci, ctx, cancellationToken).ConfigureAwait(false);
            if (wynik.IsFailure)
            {
                return wynik.Error with { Message = $"Wiersz {w.Nr}: {wynik.Error.Message}" };
            }

            switch (wynik.Value)
            {
                case ExchangeRowAction.Create:
                    utworzono++;
                    break;
                case ExchangeRowAction.Update:
                    zaktualizowano++;
                    break;
                default:
                    pominieto++;
                    break;
            }
        }

        var dane = new DaneImportuWymiany(
            a.Encja.Code, a.Format.Code, z.Plik.Nazwa ?? "plik", odcisk, a.Profil?.Id.Value, a.TrybKod, a.Wiersze.Count + a.Puste, utworzono, zaktualizowano, pominieto, a.Bledne);
        var import = ImportWymiany.Utworz(new ImportWymianyId(ids.NewId()), tenantId, dane, user.UserId?.Value, time.GetUtcNow());
        if (import.IsFailure)
        {
            return import.Error;
        }

        importy.Add(import.Value);
        return new ZatwierdzonyImportWymianyDto(ImportWymianyDto.Z(import.Value), false);
    }
}

// ---------- Historia ----------

[RequiresPermission("wymiana.odczyt")]
[AllowApiKey]
public sealed record ListaImportowWymiany(int? Limit, string? Kursor) : IQuery<CursorPage<ImportWymianyDto>>, ITenantScoped;

internal sealed class ListaImportowWymianyHandler(IImportWymianyRepository importy, ICursorCodec cursors) : IRequestHandler<ListaImportowWymiany, Result<CursorPage<ImportWymianyDto>>>
{
    public async Task<Result<CursorPage<ImportWymianyDto>>> Handle(ListaImportowWymiany request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var wiersze = await importy.ListAsync(przesuniecie, page.Limit + 1, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<ImportWymianyDto>([.. wiersze.Take(page.Limit).Select(ImportWymianyDto.Z)], next);
    }
}

[RequiresPermission("wymiana.odczyt")]
[AllowApiKey]
public sealed record PobierzImportWymiany(Guid Id) : IQuery<ImportWymianyDto>, ITenantScoped;

internal sealed class PobierzImportWymianyHandler(IImportWymianyRepository importy) : IRequestHandler<PobierzImportWymiany, Result<ImportWymianyDto>>
{
    public async Task<Result<ImportWymianyDto>> Handle(PobierzImportWymiany request, CancellationToken cancellationToken) =>
        await importy.GetAsync(new ImportWymianyId(request.Id), cancellationToken).ConfigureAwait(false) is { } i ? ImportWymianyDto.Z(i) : WymianaSupport.ImportNieIstnieje;
}
