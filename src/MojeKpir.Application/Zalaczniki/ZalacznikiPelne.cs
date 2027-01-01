using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Zalaczniki;

internal static class ZalacznikiPermissions
{
    public const string UsunPoRetencji = "zalaczniki.usun-po-retencji";
}

/// <summary>
/// Retencja załączników wg <see cref="PolitykaRetencji"/>: koniec okresu = koniec roku dokumentu + liczba lat z konfiguracji (najdłuższy z powiązanych dokumentów).
/// Bez skonfigurowanej liczby lat (V-16) nie ma automatycznej retencji — pozostaje ręczna (<c>UstawRetencjeZalacznika</c>).
/// </summary>
internal sealed class RetencjaZalacznikow(IOptions<ZalacznikiOptions> options)
{
    public PolitykaRetencji? Polityka => PolitykaRetencji.Z(options.Value.Retencja.Lata);

    public async Task<DateOnly?> KoniecAsync(IWlascicielZalacznika wlasciciel, Guid wlascicielId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wlasciciel);
        if (Polityka is not { } polityka)
        {
            return null;
        }

        return polityka.KoniecRetencji(await wlasciciel.DatyDokumentowAsync(wlascicielId, cancellationToken).ConfigureAwait(false));
    }
}

// ---------- Tagi i opis ----------

/// <summary>Zastępuje tagi (i opis) załącznika; <c>null</c>/pusty opis czyści opis.</summary>
[RequiresPermission("zalaczniki.dodaj")]
[AllowApiKey]
public sealed record OtagujZalacznik(Guid Id, IReadOnlyList<string>? Tagi, string? Opis) : ICommand<ZalacznikDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class OtagujZalacznikValidator : AbstractValidator<OtagujZalacznik>
{
    public OtagujZalacznikValidator()
    {
        RuleFor(x => x.Tagi).NotNull().WithMessage("Lista tagów jest wymagana (może być pusta).");
        RuleFor(x => x.Tagi!.Count).LessThanOrEqualTo(Zalacznik.MaksymalnaLiczbaTagow).When(x => x.Tagi is not null)
            .WithMessage($"Załącznik może mieć do {Zalacznik.MaksymalnaLiczbaTagow} tagów.");
        RuleForEach(x => x.Tagi).NotEmpty().MaximumLength(TagZalacznika.MaksymalnaDlugosc);
        RuleFor(x => x.Opis).MaximumLength(Zalacznik.MaksymalnaDlugoscOpisu);
    }
}

internal sealed class OtagujZalacznikHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, IIdGenerator ids)
    : IRequestHandler<OtagujZalacznik, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(OtagujZalacznik request, CancellationToken cancellationToken)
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

        if (zalacznik.Usuniety)
        {
            return Error.BusinessRule("zalaczniki.usuniety", "Załącznik jest usunięty — najpierw go przywróć.");
        }

        var zmiana = zalacznik.UstawTagi(request.Tagi ?? [], () => new TagZalacznikaId(ids.NewId()));
        if (zmiana.IsFailure)
        {
            return zmiana.Error;
        }

        var etykieta = await wlasciciel.Value.EtykietaAsync(zalacznik.WlascicielId, cancellationToken).ConfigureAwait(false);
        var opis = zalacznik.UstawOpis(request.Opis, etykieta);
        if (opis.IsFailure)
        {
            return opis.Error;
        }

        zalaczniki.ZapiszZmianeTagow(zmiana.Value);
        return ZalacznikDto.Z(zalacznik, true);
    }
}

// ---------- Historia wersji ----------

[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record HistoriaWersjiZalacznika(Guid Id) : IQuery<IReadOnlyList<WersjaZalacznikaDto>>, ITenantScoped;

internal sealed class HistoriaWersjiZalacznikaHandler(IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions)
    : IRequestHandler<HistoriaWersjiZalacznika, Result<IReadOnlyList<WersjaZalacznikaDto>>>
{
    public async Task<Result<IReadOnlyList<WersjaZalacznikaDto>>> Handle(HistoriaWersjiZalacznika request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wlasciciel = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, false, cancellationToken).ConfigureAwait(false);
        return wlasciciel.IsFailure
            ? wlasciciel.Error
            : Result<IReadOnlyList<WersjaZalacznikaDto>>.Success([.. zalacznik.Wersje.OrderByDescending(w => w.Numer).Select(WersjaZalacznikaDto.Z)]);
    }
}

// ---------- Ponowny skan ----------

/// <summary>
/// Ponowny skan antywirusowy wersji (domyślnie bieżącej). Wykrycie zagrożenia przenosi wersję (i każdą wersję o tej samej treści) do kwarantanny:
/// treść przestaje być serwowana. Niedostępny skaner → błąd, status bez zmian.
/// </summary>
[RequiresPermission("zalaczniki.dodaj")]
public sealed record PrzeskanujZalacznik(Guid Id, int? Wersja) : ICommand<ZalacznikDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "zalacznik";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzeskanujZalacznikHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ZalacznikiContent tresci, TimeProvider time)
    : IRequestHandler<PrzeskanujZalacznik, Result<ZalacznikDto>>
{
    public async Task<Result<ZalacznikDto>> Handle(PrzeskanujZalacznik request, CancellationToken cancellationToken)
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

        var numer = request.Wersja ?? zalacznik.AktualnaWersja;
        if (zalacznik.Wersje.FirstOrDefault(w => w.Numer == numer) is not { } wersja)
        {
            return ZalacznikiSupport.WersjaNieIstnieje;
        }

        var wynik = await tresci.SkanujPonownieAsync(wersja, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var teraz = time.GetUtcNow();
        var zapis = zalacznik.ZapiszWynikSkanu(numer, wynik.Value, teraz);
        if (zapis.IsFailure)
        {
            return zapis.Error;
        }

        // Ta sama treść bywa współdzielona (deduplikacja w tenancie): wynik skanu dotyczy każdej wersji o tej sumie SHA-256.
        foreach (var inna in await zalaczniki.ListVersionsBySha256Async(wersja.Sha256, cancellationToken).ConfigureAwait(false))
        {
            if (inna.Id == wersja.Id || wynik.Value == StatusSkanu.Nieprzeskanowany)
            {
                continue;
            }

            if (inna.ZalacznikId == zalacznik.Id)
            {
                zalacznik.ZapiszWynikSkanu(inna.Numer, wynik.Value, teraz);
            }
            else if (await zalaczniki.GetAsync(inna.ZalacznikId, cancellationToken).ConfigureAwait(false) is { } sasiad)
            {
                sasiad.ZapiszWynikSkanu(inna.Numer, wynik.Value, teraz);
            }
        }

        return ZalacznikDto.Z(zalacznik, true);
    }
}

// ---------- Kandydaci do usunięcia ----------

/// <summary>Załącznik, którego retencja wygasła — kandydat do usunięcia (usunięcie wymaga decyzji użytkownika: <c>DELETE /zalaczniki/{id}</c>).</summary>
public sealed record KandydatDoUsunieciaDto(Guid Id, string WlascicielTyp, Guid WlascicielId, string Nazwa, DateOnly RetencjaDo, string? Opis, IReadOnlyList<string> Tagi);

[RequiresPermission("zalaczniki.usun")]
public sealed record KandydaciDoUsunieciaZalacznikow(int? Limit, string? Kursor) : IQuery<CursorPage<KandydatDoUsunieciaDto>>, ITenantScoped;

internal sealed class KandydaciDoUsunieciaZalacznikowHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, ICursorCodec cursors, TimeProvider time)
    : IRequestHandler<KandydaciDoUsunieciaZalacznikow, Result<CursorPage<KandydatDoUsunieciaDto>>>
{
    public async Task<Result<CursorPage<KandydatDoUsunieciaDto>>> Handle(KandydaciDoUsunieciaZalacznikow request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var dzis = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

        // Nazwa, opis i tagi pliku należą do właściciela, więc obowiązuje też uprawnienie odczytu jego typu (jak na liście załączników).
        string[] typy = [.. ZalacznikiSupport.Dostepne(wlasciciele, await permissions.GetAsync(cancellationToken).ConfigureAwait(false)).Select(w => w.Typ)];
        var wiersze = await zalaczniki.KandydaciDoUsunieciaAsync(typy, dzis, przesuniecie, page.Limit, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<KandydatDoUsunieciaDto>(
            [.. wiersze.Take(page.Limit).Select(z => new KandydatDoUsunieciaDto(
                z.Id.Value, z.WlascicielTyp, z.WlascicielId, z.Nazwa, z.RetencjaDo!.Value, z.Opis, [.. z.Tagi.Select(t => t.Tag).Order(StringComparer.Ordinal)]))],
            next);
    }
}

// ---------- Job retencji ----------

/// <summary>Wynik przebiegu jobu retencji: liczba firm i łączna liczba kandydatów do usunięcia (bez usuwania czegokolwiek).</summary>
public sealed record WynikRetencji(int Firmy, int Kandydaci);

/// <summary>
/// Raport kandydatów do usunięcia po wygaśnięciu retencji: zapis w logu i audycie firmy oraz powiadomienie osób, które mogą je usunąć. Niczego nie usuwa — decyzja należy do użytkownika
/// (<c>DELETE /api/v1/zalaczniki/{id}</c> po upływie retencji, uprawnienie dla właściciela).
/// </summary>
public sealed partial class RetencjaZalacznikowRaport(IServiceScopeFactory scopes, TimeProvider time, ILogger<RetencjaZalacznikowRaport> logger)
{
    public async Task<WynikRetencji> RunOnceAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> firmy;
        using (var scope = scopes.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(null, null);
            firmy = [.. await scope.ServiceProvider.GetRequiredService<ITenantRepository>().ListIdsAsync(cancellationToken).ConfigureAwait(false)];
        }

        var dzis = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var razem = 0;
        foreach (var firma in firmy)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var tenant = new TenantId(firma);
            sp.GetRequiredService<ITenantContext>().Set(tenant, null);
            var liczba = await sp.GetRequiredService<IZalacznikRepository>().PoliczKandydatowAsync(dzis, cancellationToken).ConfigureAwait(false);
            if (liczba == 0)
            {
                continue;
            }

            razem += liczba;
            LogFirma(firma, liczba);
            await sp.GetRequiredService<IAuditLog>().AppendIndependentAsync(
                new AuditRecord(AuditActorType.System, null, "zalaczniki.retencja-kandydaci", "kandydaci-do-usuniecia", liczba.ToString(CultureInfo.InvariantCulture), AuditOutcome.Success, null, null, null),
                tenant, null, cancellationToken).ConfigureAwait(false);
            await PowiadomAsync(sp, firma, dzis, cancellationToken).ConfigureAwait(false);
        }

        return new WynikRetencji(firmy.Count, razem);
    }

    /// <summary>Błąd powiadomienia jednej firmy nie zatrzymuje pozostałych.</summary>
    private async Task PowiadomAsync(IServiceProvider sp, Guid firma, DateOnly dzis, CancellationToken cancellationToken)
    {
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.BeginAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await sp.GetRequiredService<PowiadomieniaRetencji>().WyslijAsync(dzis, cancellationToken).ConfigureAwait(false);
            await uow.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await uow.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            LogPowiadomienie(ex, firma);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Powiadomienie o załącznikach po retencji firmy {TenantId} zakończyło się błędem")]
    private partial void LogPowiadomienie(Exception ex, Guid tenantId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Firma {TenantId}: {Liczba} załączników po upływie retencji czeka na decyzję o usunięciu")]
    private partial void LogFirma(Guid tenantId, int liczba);
}

internal sealed class RetencjaZalacznikowJob(RetencjaZalacznikowRaport raport, IOptions<ZalacznikiOptions> options) : IRecurringJob
{
    public string Name => "zalaczniki-retencja";

    public string CronExpression => options.Value.Retencja.Cron;

    public Task ExecuteAsync(CancellationToken cancellationToken) => raport.RunOnceAsync(cancellationToken);
}
