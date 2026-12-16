using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

// ---------- DTO ----------

public sealed record ZrodloRemanentuDto(Guid? SpisId, string? Przyczyna, DateOnly? DataSpisu, decimal Wartosc);

/// <summary>
/// Dochód roczny wg objaśnienia 22 wzoru. Remanenty pochodzą z zatwierdzonych spisów (brak spisu = 0 i ostrzeżenie <see cref="BrakSpisuPoczatkowego"/>/<see cref="BrakSpisuKoncowego"/>);
/// <see cref="WynagrodzeniaWNaturze"/> to wartość podana przez użytkownika (ujęta już w innych kolumnach księgi — nie da się jej wyliczyć z zapisów).
/// </summary>
public sealed record DochodRocznyKpirDto(
    int Rok, string WersjaWzoru, int LiczbaZapisow, decimal Przychod, ZrodloRemanentuDto RemanentPoczatkowy, decimal ZakupTowarow, decimal KosztyUboczne,
    ZrodloRemanentuDto RemanentKoncowy, decimal Wydatki, decimal WynagrodzeniaWNaturze, decimal KosztyUzyskaniaPrzychodu, decimal Dochod,
    decimal? WskaznikKosztowUbocznychProc, bool BrakSpisuPoczatkowego, bool BrakSpisuKoncowego);

public sealed record WskaznikKosztowUbocznychKpirDto(int Rok, int? DoMiesiaca, decimal ZakupTowarow, decimal KosztyUboczne, decimal? WskaznikProc);

public sealed record ZamkniecieRokuKpirDto(int Rok, IReadOnlyList<OkresKpirDto> Okresy, DochodRocznyKpirDto Dochod);

// ---------- Wsparcie ----------

internal static class RozliczenieRoczneKpirSupport
{
    public const string TypZasobu = "rok-kpir";

    public static async Task<Result<(WzorKpir Wzor, RozliczenieRoczneKpir Regula)>> RegulyAsync(IRuleSetResolver reguly, int rok, CancellationToken ct)
    {
        var dzien = new DateOnly(rok, 12, 31);
        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, dzien, ct).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var zestaw = await reguly.ForAsync(dzien, ct).ConfigureAwait(false);
        var regula = zestaw.Get(KpirSpisRuleKeys.RozliczenieRoczne);
        var przyczyny = zestaw.Get(KpirRuleKeys.PrzyczynySpisuZNatury);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        if (przyczyny.IsFailure)
        {
            return przyczyny.Error;
        }

        var poprawna = regula.Value.Waliduj(wzor.Value, przyczyny.Value);
        return poprawna.IsFailure ? poprawna.Error : (wzor.Value, regula.Value);
    }

    /// <summary>Pierwszy zatwierdzony spis spełniający źródła remanentu w kolejności pierwszeństwa (reguła) — albo brak.</summary>
    public static SpisZNatury? Wybierz(IReadOnlyList<ZrodloRemanentuKpir> zrodla, IReadOnlyList<SpisZNatury> spisy, int rok)
    {
        foreach (var zrodlo in zrodla)
        {
            var spis = spisy
                .Where(s => s.Status == StatusSpisuZNatury.Zatwierdzony && s.Przyczyna == zrodlo.Przyczyna && s.Rok == rok + zrodlo.RokWzgledny)
                .OrderByDescending(s => s.DataSpisu).ThenByDescending(s => s.ZatwierdzonoO)
                .FirstOrDefault();
            if (spis is not null)
            {
                return spis;
            }
        }

        return null;
    }

    public static ZrodloRemanentuDto Zrodlo(SpisZNatury? spis) =>
        spis is null ? new ZrodloRemanentuDto(null, null, null, 0m) : new ZrodloRemanentuDto(spis.Id.Value, spis.Przyczyna, spis.DataSpisu, spis.WartoscSpisu);

    public static async Task<Result<DochodRocznyKpirDto>> DochodAsync(
        IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IRuleSetResolver reguly, int rok, decimal wynagrodzeniaWNaturze, CancellationToken ct)
    {
        var reg = await RegulyAsync(reguly, rok, ct).ConfigureAwait(false);
        if (reg.IsFailure)
        {
            return reg.Error;
        }

        var zapisy = await wpisy.ZaksiegowaneAsync(rok, 12, ct).ConfigureAwait(false);
        var kandydaci = await spisy.ZatwierdzoneAsync(rok - 1, rok, ct).ConfigureAwait(false);
        var poczatkowy = Wybierz(reg.Value.Regula.RemanentPoczatkowy, kandydaci, rok);
        var koncowy = Wybierz(reg.Value.Regula.RemanentKoncowy, kandydaci, rok);

        decimal Suma(string kod) => zapisy.Sum(z => z.Kwoty.GetValueOrDefault(kod));
        var przychod = Suma(reg.Value.Regula.PolePrzychodu);
        var zakup = Suma(reg.Value.Regula.PoleZakupuTowarow);
        var uboczne = Suma(reg.Value.Regula.PoleKosztowUbocznych);
        var wydatki = Suma(reg.Value.Regula.PoleWydatkow);
        var wynik = RozliczenieRoczne.ObliczDochod(
            przychod, poczatkowy?.WartoscSpisu ?? 0m, zakup, uboczne, koncowy?.WartoscSpisu ?? 0m, wydatki, wynagrodzeniaWNaturze);
        return new DochodRocznyKpirDto(
            rok, reg.Value.Wzor.Wersja, zapisy.Count, wynik.Przychod, Zrodlo(poczatkowy), wynik.ZakupTowarow, wynik.KosztyUboczne, Zrodlo(koncowy), wynik.Wydatki,
            wynik.WynagrodzeniaWNaturze, wynik.KosztyUzyskaniaPrzychodu, wynik.Dochod, RozliczenieRoczne.WskaznikKosztowUbocznych(uboczne, zakup),
            poczatkowy is null, koncowy is null);
    }
}

// ---------- Zapytania ----------

/// <summary>Dochód roczny wg objaśnienia 22 (przykład z objaśnienia 24 — 70 335,74 zł — jest testem referencyjnym).</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record DochodRocznyKpirQuery(int Rok, decimal? WynagrodzeniaWNaturze) : IQuery<DochodRocznyKpirDto>, ITenantScoped;

public sealed class DochodRocznyKpirQueryValidator : AbstractValidator<DochodRocznyKpirQuery>
{
    public DochodRocznyKpirQueryValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.WynagrodzeniaWNaturze).Must(k => k is null || (k >= 0 && k <= WpisKpir.MaksymalnaKwota && decimal.Round(k.Value, 2) == k))
            .WithErrorCode("kpir.kwota").WithMessage("Kwota nieujemna z dokładnością do groszy.");
    }
}

internal sealed class DochodRocznyKpirQueryHandler(IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IRuleSetResolver reguly)
    : IRequestHandler<DochodRocznyKpirQuery, Result<DochodRocznyKpirDto>>
{
    public Task<Result<DochodRocznyKpirDto>> Handle(DochodRocznyKpirQuery request, CancellationToken cancellationToken) =>
        RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, request.Rok, request.WynagrodzeniaWNaturze ?? 0m, cancellationToken);
}

/// <summary>Wskaźnik kosztów ubocznych zakupu (objaśnienie 21): suma kol. „koszty uboczne” × 100 / suma kol. „zakup towarów” od początku roku do miesiąca (lub za cały rok).</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record WskaznikKosztowUbocznychKpir(int Rok, int? DoMiesiaca) : IQuery<WskaznikKosztowUbocznychKpirDto>, ITenantScoped;

public sealed class WskaznikKosztowUbocznychKpirValidator : AbstractValidator<WskaznikKosztowUbocznychKpir>
{
    public WskaznikKosztowUbocznychKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.DoMiesiaca).InclusiveBetween(1, 12).When(x => x.DoMiesiaca is not null).WithErrorCode("kpir.okres").WithMessage("Miesiąc 1–12.");
    }
}

internal sealed class WskaznikKosztowUbocznychKpirHandler(IWpisKpirRepository wpisy, IRuleSetResolver reguly)
    : IRequestHandler<WskaznikKosztowUbocznychKpir, Result<WskaznikKosztowUbocznychKpirDto>>
{
    public async Task<Result<WskaznikKosztowUbocznychKpirDto>> Handle(WskaznikKosztowUbocznychKpir request, CancellationToken cancellationToken)
    {
        var reg = await RozliczenieRoczneKpirSupport.RegulyAsync(reguly, request.Rok, cancellationToken).ConfigureAwait(false);
        if (reg.IsFailure)
        {
            return reg.Error;
        }

        var zapisy = await wpisy.ZaksiegowaneAsync(request.Rok, request.DoMiesiaca ?? 12, cancellationToken).ConfigureAwait(false);
        var zakup = zapisy.Sum(z => z.Kwoty.GetValueOrDefault(reg.Value.Regula.PoleZakupuTowarow));
        var uboczne = zapisy.Sum(z => z.Kwoty.GetValueOrDefault(reg.Value.Regula.PoleKosztowUbocznych));
        return new WskaznikKosztowUbocznychKpirDto(request.Rok, request.DoMiesiaca, zakup, uboczne, RozliczenieRoczne.WskaznikKosztowUbocznych(uboczne, zakup));
    }
}

// ---------- Komendy ----------

/// <summary>
/// Zamknięcie roku księgi: rok musi być zakończony, bufor pusty we wszystkich miesiącach i musi istnieć zatwierdzony spis na koniec roku
/// (albo jawne <see cref="BezSpisu"/> — podatnik bez zapasów); otwarte miesiące przechodzą w stan zamknięty. Zwraca dochód roczny (objaśnienie 22).
/// </summary>
[RequiresPermission("kpir.okresy")]
public sealed record ZamknijRokKpir(int Rok, bool BezSpisu, decimal? WynagrodzeniaWNaturze) : ICommand<ZamkniecieRokuKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RozliczenieRoczneKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => $"{Rok:D4}";
}

public sealed class ZamknijRokKpirValidator : AbstractValidator<ZamknijRokKpir>
{
    public ZamknijRokKpirValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.WynagrodzeniaWNaturze).Must(k => k is null || (k >= 0 && k <= WpisKpir.MaksymalnaKwota && decimal.Round(k.Value, 2) == k))
            .WithErrorCode("kpir.kwota").WithMessage("Kwota nieujemna z dokładnością do groszy.");
    }
}

internal sealed class ZamknijRokKpirHandler(
    IOkresKpirRepository okresy, IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IRuleSetResolver reguly, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZamknijRokKpir, Result<ZamkniecieRokuKpirDto>>
{
    public async Task<Result<ZamkniecieRokuKpirDto>> Handle(ZamknijRokKpir request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        if (SpisZNaturyKpirSupport.Dzis(time) <= new DateOnly(request.Rok, 12, 31))
        {
            return Error.BusinessRule("kpir.rok_nie_zakonczony", $"Rok {request.Rok} nie jest jeszcze zakończony — zamknięcie roku jest możliwe po 31 grudnia.")
                .WithArgs(("rok", request.Rok));
        }

        var liczby = await wpisy.LiczbyAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        var zBuforem = Enumerable.Range(1, 12).Where(m => liczby.GetValueOrDefault((m, StatusWpisuKpir.Roboczy)) > 0).ToList();
        if (zBuforem.Count > 0)
        {
            return Error.BusinessRule("kpir.rok_bufor", $"W miesiącach {string.Join(", ", zBuforem.Select(m => m.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))} są zapisy w buforze — zaksięguj je albo usuń.")
                .WithArgs(("miesiace", string.Join(", ", zBuforem.Select(m => m.ToString("D2", System.Globalization.CultureInfo.InvariantCulture)))));
        }

        var dochod = await RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, request.Rok, request.WynagrodzeniaWNaturze ?? 0m, cancellationToken).ConfigureAwait(false);
        if (dochod.IsFailure)
        {
            return dochod.Error;
        }

        if (dochod.Value.BrakSpisuKoncowego && !request.BezSpisu)
        {
            return Error.BusinessRule("kpir.rok_brak_spisu", "Brak zatwierdzonego spisu z natury na koniec roku (§ 20 ust. 1) — sporządź go albo potwierdź brak zapasów.")
                .WithArgs(("rok", request.Rok));
        }

        var istniejace = (await okresy.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.Miesiac);
        var teraz = time.GetUtcNow();
        var wynik = new List<OkresKpirDto>(12);
        for (var miesiac = 1; miesiac <= 12; miesiac++)
        {
            if (!istniejace.TryGetValue(miesiac, out var okres))
            {
                var nowy = OkresKpir.Utworz(new OkresKpirId(ids.NewId()), tenantId, request.Rok, miesiac, teraz);
                if (nowy.IsFailure)
                {
                    return nowy.Error;
                }

                okres = nowy.Value;
                okresy.Add(okres);
            }

            if (okres.Status == StatusOkresuKpir.Otwarty)
            {
                var zamkniecie = okres.Zamknij(teraz);
                if (zamkniecie.IsFailure)
                {
                    return zamkniecie.Error;
                }
            }

            wynik.Add(new OkresKpirDto(
                request.Rok, miesiac, okres.Status.ToString(), 0, liczby.GetValueOrDefault((miesiac, StatusWpisuKpir.Zaksiegowany)), okres.ZmienionoO, okres.Uzasadnienie));
        }

        return new ZamkniecieRokuKpirDto(request.Rok, wynik, dochod.Value);
    }
}
