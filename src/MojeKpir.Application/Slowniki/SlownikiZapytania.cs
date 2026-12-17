using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Slowniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Slowniki;

/// <summary>Lista słowników firmy i (opcjonalnie) wbudowanych; bez stronicowania — liczba słowników w firmie jest ograniczona.</summary>
[RequiresPermission("slowniki.odczyt")]
public sealed record SzukajSlownikow(string? Fraza, bool? Aktywne, bool Wbudowane = true) : IQuery<CursorPage<SlownikDto>>, ITenantScoped;

public sealed class SzukajSlownikowValidator : AbstractValidator<SzukajSlownikow>
{
    public SzukajSlownikowValidator() => RuleFor(x => x.Fraza).MaximumLength(100);
}

internal sealed class SzukajSlownikowHandler(ISlownikWlasnyRepository slowniki, RejestrSlownikow rejestr, ITranslator translator)
    : IRequestHandler<SzukajSlownikow, Result<CursorPage<SlownikDto>>>
{
    public async Task<Result<CursorPage<SlownikDto>>> Handle(SzukajSlownikow request, CancellationToken cancellationToken)
    {
        var fraza = request.Fraza?.Trim();
        var wynik = (await slowniki.ListAsync(fraza, request.Aktywne, cancellationToken).ConfigureAwait(false)).Select(s => SlownikiSupport.Z(s, translator)).ToList();
        if (request.Wbudowane && request.Aktywne is null or true)
        {
            wynik.AddRange(rejestr.Wbudowane
                .Select(s => SlownikiSupport.Z(s, translator))
                .Where(s => string.IsNullOrEmpty(fraza)
                    || s.Kod.Contains(fraza, StringComparison.OrdinalIgnoreCase) || s.NazwaWyswietlana.Contains(fraza, StringComparison.OrdinalIgnoreCase)));
        }

        return new CursorPage<SlownikDto>([.. wynik.OrderBy(s => s.Kod, StringComparer.Ordinal)], null);
    }
}

[RequiresPermission("slowniki.odczyt")]
public sealed record PobierzSlownik(Guid Id) : IQuery<SlownikDto>, ITenantScoped;

internal sealed class PobierzSlownikHandler(ISlownikWlasnyRepository slowniki, ITranslator translator) : IRequestHandler<PobierzSlownik, Result<SlownikDto>>
{
    public async Task<Result<SlownikDto>> Handle(PobierzSlownik request, CancellationToken cancellationToken) =>
        await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } s
            ? SlownikiSupport.Z(s, translator)
            : SlownikiSupport.NieIstnieje;
}

/// <summary>
/// Pozycje słownika (firmy lub wbudowanego) po kodzie, z etykietami w języku żądania (<c>Accept-Language</c> → użytkownik → firma → domyślny).
/// Domyślnie tylko aktywne pozycje aktywnego słownika (lista wyboru); <paramref name="Wszystkie"/> zwraca też nieaktywne (np. do wyświetlenia starych wartości).
/// </summary>
[RequiresPermission("slowniki.odczyt")]
public sealed record PozycjeSlownika(string Kod, bool Wszystkie = false) : IQuery<IReadOnlyList<PozycjaSlownikaWidokDto>>, ITenantScoped;

public sealed class PozycjeSlownikaValidator : AbstractValidator<PozycjeSlownika>
{
    public PozycjeSlownikaValidator() => RuleFor(x => x.Kod).NotEmpty().MaximumLength(SlownikWlasny.MaksymalnaDlugoscKodu);
}

internal sealed class PozycjeSlownikaHandler(RejestrSlownikow rejestr) : IRequestHandler<PozycjeSlownika, Result<IReadOnlyList<PozycjaSlownikaWidokDto>>>
{
    public async Task<Result<IReadOnlyList<PozycjaSlownikaWidokDto>>> Handle(PozycjeSlownika request, CancellationToken cancellationToken)
    {
        if (await rejestr.ZnajdzAsync(request.Kod, cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SlownikiSupport.NieIstnieje;
        }

        var pozycje = s.Pozycje
            .Where(p => request.Wszystkie || (s.Aktywny && p.Aktywna))
            .Select(p => new PozycjaSlownikaWidokDto(p.Kod, p.EtykietaWyswietlana, p.Kolejnosc, p.Aktywna, p.Kolor, p.Wartosc))
            .ToList();
        return pozycje;
    }
}

/// <summary>Historia zmian słownika = wpisy dziennika audytu zasobu.</summary>
[RequiresPermission("slowniki.odczyt")]
public sealed record HistoriaSlownika(Guid Id, int? Limit) : IQuery<IReadOnlyList<AuditEntryDto>>, ITenantScoped;

internal sealed class HistoriaSlownikaHandler(ISlownikWlasnyRepository slowniki, IAuditLog audit) : IRequestHandler<HistoriaSlownika, Result<IReadOnlyList<AuditEntryDto>>>
{
    public async Task<Result<IReadOnlyList<AuditEntryDto>>> Handle(HistoriaSlownika request, CancellationToken cancellationToken)
    {
        if (await slowniki.GetAsync(new SlownikWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is null)
        {
            return SlownikiSupport.NieIstnieje;
        }

        var wpisy = await audit.QueryAsync(
            new AuditQuery(null, null, null, null, SlownikiSupport.TypZasobu, request.Id.ToString(), null, Math.Clamp(request.Limit ?? 50, 1, 200)), cancellationToken)
            .ConfigureAwait(false);
        return Result<IReadOnlyList<AuditEntryDto>>.Success(wpisy);
    }
}
