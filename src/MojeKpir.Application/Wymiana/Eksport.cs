using System.Globalization;
using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

/// <summary>Kryteria eksportu: encja, format, filtry encji (nazwa → wartość tekstowa) i opcjonalny wybór kolumn (klucze pól).</summary>
public sealed record KryteriaEksportu(string Encja, string Format, IReadOnlyDictionary<string, string?>? Filtry, IReadOnlyList<string>? Kolumny);

public sealed class KryteriaEksportuValidator : AbstractValidator<KryteriaEksportu>
{
    public KryteriaEksportuValidator()
    {
        RuleFor(x => x.Encja).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Format).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Filtry).Must(f => f is null || f.Count <= 20).WithMessage("Zbyt wiele filtrów.");
        RuleFor(x => x.Kolumny).Must(k => k is null || k.Count <= ReguliWymiany.MaksKolumn).WithMessage("Zbyt wiele kolumn.");
    }
}

internal static class EksportSupport
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record Zlecenie(int V, Dictionary<string, string?>? Filtry, List<string>? Kolumny);

    public static string Serializuj(KryteriaEksportu k) => JsonSerializer.Serialize(new Zlecenie(1, k.Filtry?.ToDictionary(p => p.Key, p => p.Value), k.Kolumny?.ToList()), Json);

    public static Zlecenie? Wczytaj(string json) => JsonSerializer.Deserialize<Zlecenie>(json, Json);

    public static string NazwaPliku(string encja, IDataExchangeFormat format, DateTimeOffset teraz) => $"{encja}-{teraz:yyyyMMdd-HHmmss}.{format.FileExtension}";

    public static Result<IDataExchangeFormat> FormatZapisu(RejestrFormatowWymiany formaty, string kod)
    {
        var format = formaty.Find(kod.Trim());
        if (format is null)
        {
            return WymianaSupport.FormatNieIstnieje;
        }

        return format.CanWrite ? Result<IDataExchangeFormat>.Success(format) : Error.Validation("wymiana.format_bez_eksportu", $"Format „{format.Code}” nie obsługuje eksportu.");
    }

    public static async Task<Result<(byte[] Tresc, int Wiersze, bool Obciete)>> WykonajAsync(
        IExchangeEntity encja, IDataExchangeFormat format, KryteriaEksportu kryteria, int maksWierszy, long maksBajtow, CancellationToken cancellationToken)
    {
        var dane = await encja.ExportAsync(new ExchangeExportRequest(kryteria.Filtry ?? new Dictionary<string, string?>(), kryteria.Kolumny, maksWierszy), cancellationToken).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        using var bufor = new MemoryStream();
        var zapis = format.Write(dane.Value, bufor);
        if (zapis.IsFailure)
        {
            return zapis.Error;
        }

        return bufor.Length > maksBajtow
            ? Error.BusinessRule("wymiana.eksport.za_duzy_plik", $"Plik wynikowy przekracza {maksBajtow} bajtów — zawęź filtry albo wybierz mniej kolumn.")
            : (bufor.ToArray(), dane.Value.Rows.Count, dane.Value.Truncated);
    }
}

// ---------- Eksport synchroniczny ----------

/// <summary>Eksport filtrowanego zbioru do pliku (CSV/JSON/XLSX) w odpowiedzi HTTP, do <c>MaksWierszyEksportuSynchronicznego</c> wierszy; większe zbiory przez zadanie asynchroniczne.</summary>
[RequiresPermission("wymiana.eksport")]
public sealed record EksportujWymiane(KryteriaEksportu Kryteria) : ICommand<PlikEksportuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "eksport-wymiany";

    string IAuditSubject.ResourceId => Kryteria.Encja;
}

public sealed class EksportujWymianeValidator : AbstractValidator<EksportujWymiane>
{
    public EksportujWymianeValidator() => RuleFor(x => x.Kryteria).NotNull().SetValidator(new KryteriaEksportuValidator());
}

internal sealed class EksportujWymianeHandler(RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions, IOptions<WymianaOptions> options, TimeProvider time)
    : IRequestHandler<EksportujWymiane, Result<PlikEksportuDto>>
{
    public async Task<Result<PlikEksportuDto>> Handle(EksportujWymiane request, CancellationToken cancellationToken)
    {
        var k = request.Kryteria;
        var encja = WymianaSupport.ZnajdzDoEksportu(encje, k.Encja, await permissions.GetAsync(cancellationToken).ConfigureAwait(false));
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var format = EksportSupport.FormatZapisu(formaty, k.Format);
        if (format.IsFailure)
        {
            return format.Error;
        }

        var o = options.Value;
        var wynik = await EksportSupport.WykonajAsync(encja.Value, format.Value, k, o.MaksWierszyEksportuSynchronicznego + 1, o.MaksRozmiarEksportuBajtow, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (wynik.Value.Wiersze > o.MaksWierszyEksportuSynchronicznego || wynik.Value.Obciete)
        {
            return Error.BusinessRule("wymiana.eksport.za_duzy", $"Zbiór przekracza {o.MaksWierszyEksportuSynchronicznego} wierszy — zleć eksport asynchroniczny (POST /wymiana/eksport/zadania).");
        }

        return new PlikEksportuDto(EksportSupport.NazwaPliku(encja.Value.Code, format.Value, time.GetUtcNow()), format.Value.ContentType, wynik.Value.Tresc, wynik.Value.Wiersze, encja.Value.Code);
    }
}

// ---------- Eksport asynchroniczny ----------

[RequiresPermission("wymiana.eksport")]
public sealed record ZlecEksportWymiany(KryteriaEksportu Kryteria) : ICommand<ZadanieEksportuDto>, ITenantScoped;

public sealed class ZlecEksportWymianyValidator : AbstractValidator<ZlecEksportWymiany>
{
    public ZlecEksportWymianyValidator() => RuleFor(x => x.Kryteria).NotNull().SetValidator(new KryteriaEksportuValidator());
}

internal sealed class ZlecEksportWymianyHandler(
    RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions, IZadanieEksportuRepository zadania, ITenantContext tenant, ICurrentUser user,
    IIdGenerator ids, TimeProvider time, IOptions<WymianaOptions> options) : IRequestHandler<ZlecEksportWymiany, Result<ZadanieEksportuDto>>
{
    public async Task<Result<ZadanieEksportuDto>> Handle(ZlecEksportWymiany request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var k = request.Kryteria;
        var encja = WymianaSupport.ZnajdzDoEksportu(encje, k.Encja, await permissions.GetAsync(cancellationToken).ConfigureAwait(false));
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var format = EksportSupport.FormatZapisu(formaty, k.Format);
        if (format.IsFailure)
        {
            return format.Error;
        }

        if (await zadania.CountActiveAsync(cancellationToken).ConfigureAwait(false) >= options.Value.MaksAktywnychZadan)
        {
            return Error.BusinessRule("wymiana.eksport.limit_zadan", $"Najwyżej {options.Value.MaksAktywnychZadan} aktywnych zadań eksportu — poczekaj na zakończenie poprzednich.");
        }

        var zadanie = ZadanieEksportu.Utworz(new ZadanieEksportuId(ids.NewId()), tenantId, encja.Value.Code, format.Value.Code, EksportSupport.Serializuj(k), user.UserId?.Value, time.GetUtcNow());
        zadania.Add(zadanie);
        return ZadanieEksportuDto.Z(zadanie);
    }
}

[RequiresPermission("wymiana.eksport")]
public sealed record ListaZadanEksportu(int? Limit, string? Kursor) : IQuery<CursorPage<ZadanieEksportuDto>>, ITenantScoped;

internal sealed class ListaZadanEksportuHandler(IZadanieEksportuRepository zadania, ICursorCodec cursors) : IRequestHandler<ListaZadanEksportu, Result<CursorPage<ZadanieEksportuDto>>>
{
    public async Task<Result<CursorPage<ZadanieEksportuDto>>> Handle(ListaZadanEksportu request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var wiersze = await zadania.ListAsync(przesuniecie, page.Limit + 1, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<ZadanieEksportuDto>([.. wiersze.Take(page.Limit)], next);
    }
}

[RequiresPermission("wymiana.eksport")]
public sealed record PobierzZadanieEksportu(Guid Id) : IQuery<ZadanieEksportuDto>, ITenantScoped;

internal sealed class PobierzZadanieEksportuHandler(IZadanieEksportuRepository zadania) : IRequestHandler<PobierzZadanieEksportu, Result<ZadanieEksportuDto>>
{
    public async Task<Result<ZadanieEksportuDto>> Handle(PobierzZadanieEksportu request, CancellationToken cancellationToken) =>
        await zadania.GetSummaryAsync(new ZadanieEksportuId(request.Id), cancellationToken).ConfigureAwait(false) is { } z ? z : WymianaSupport.ZadanieNieIstnieje;
}

/// <summary>Pobranie wyniku zadania (komenda — pobranie danych eksportu trafia do audytu).</summary>
[RequiresPermission("wymiana.eksport")]
public sealed record PobierzPlikZadaniaEksportu(Guid Id) : ICommand<PlikEksportuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "zadanie-eksportu";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PobierzPlikZadaniaEksportuHandler(IZadanieEksportuRepository zadania, RejestrFormatowWymiany formaty)
    : IRequestHandler<PobierzPlikZadaniaEksportu, Result<PlikEksportuDto>>
{
    public async Task<Result<PlikEksportuDto>> Handle(PobierzPlikZadaniaEksportu request, CancellationToken cancellationToken)
    {
        if (await zadania.GetAsync(new ZadanieEksportuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return WymianaSupport.ZadanieNieIstnieje;
        }

        return z.Status == StatusZadaniaEksportu.Gotowy && z.Tresc is { } tresc
            ? new PlikEksportuDto(z.NazwaPliku ?? $"{z.Encja}.{formaty.Find(z.Format)?.FileExtension ?? "dat"}", z.TypTresci ?? "application/octet-stream", tresc, z.Wiersze ?? 0, z.Encja)
            : Error.BusinessRule("wymiana.zadanie.niegotowe", "Zadanie eksportu nie jest gotowe (albo zakończyło się błędem lub wygasło).");
    }
}

[RequiresPermission("wymiana.eksport")]
public sealed record UsunZadanieEksportu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "zadanie-eksportu";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunZadanieEksportuHandler(IZadanieEksportuRepository zadania) : IRequestHandler<UsunZadanieEksportu, Result>
{
    public async Task<Result> Handle(UsunZadanieEksportu request, CancellationToken cancellationToken)
    {
        if (await zadania.GetAsync(new ZadanieEksportuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return WymianaSupport.ZadanieNieIstnieje;
        }

        zadania.Remove(z);
        return Result.Success();
    }
}

/// <summary>
/// Wykonuje oczekujące zadania eksportu bieżącego tenanta (kontekst i transakcję ustawia <see cref="WymianaJobRunner"/>). Uprawnienia zostały sprawdzone przy zleceniu;
/// zadanie działa na danych tenanta (filtry EF + RLS). Błąd jednego zadania nie zatrzymuje kolejnych — kończy je statusem „blad” z kodem bez treści danych.
/// </summary>
internal sealed partial class ZadaniaEksportuFirmyRunner(
    IZadanieEksportuRepository zadania, RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, IAuditLog audit, ITenantContext tenant, TimeProvider time,
    IOptions<WymianaOptions> options, ILogger<ZadaniaEksportuFirmyRunner> logger)
{
    private const int ZadanNaPrzebieg = 3;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var o = options.Value;
        var teraz = time.GetUtcNow();
        await zadania.RemoveExpiredAsync(teraz, cancellationToken).ConfigureAwait(false);
        var wykonane = 0;
        foreach (var z in await zadania.PendingAsync(ZadanNaPrzebieg, cancellationToken).ConfigureAwait(false))
        {
            z.RozpocznijWToku();
            var wygasa = teraz.AddHours(o.WaznoscEksportuGodzin);
            try
            {
                var encja = encje.Find(z.Encja);
                var format = formaty.Find(z.Format);
                var zlecenie = EksportSupport.Wczytaj(z.ZleceniaJson);
                if (encja is null || format is not { CanWrite: true } || zlecenie is null)
                {
                    z.Niepowodzenie("wymiana.zadanie.konfiguracja", teraz, wygasa);
                    continue;
                }

                var kryteria = new KryteriaEksportu(z.Encja, z.Format, zlecenie.Filtry, zlecenie.Kolumny);
                var wynik = await EksportSupport.WykonajAsync(encja, format, kryteria, o.MaksWierszyEksportu, o.MaksRozmiarEksportuBajtow, cancellationToken).ConfigureAwait(false);
                if (wynik.IsFailure)
                {
                    z.Niepowodzenie(wynik.Error.Code, teraz, wygasa);
                }
                else
                {
                    z.Zakoncz(EksportSupport.NazwaPliku(z.Encja, format, teraz), format.ContentType, wynik.Value.Tresc, wynik.Value.Wiersze, teraz, wygasa);
                    await audit.AppendIndependentAsync(
                        new AuditRecord(AuditActorType.System, null, "wymiana.eksport.zakonczono", "zadanie-eksportu", z.Id.Value.ToString(), AuditOutcome.Success, wynik.Value.Obciete ? "obcieto" : null, null, null),
                        tenant.Current, z.UtworzylId, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex, z.Id.Value);
                z.Niepowodzenie("wymiana.blad_wewnetrzny", teraz, wygasa);
            }

            wykonane++;
        }

        return wykonane;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Zadanie eksportu wymiany {ZadanieId} nie powiodło się")]
    private partial void LogFailed(Exception ex, Guid zadanieId);
}
