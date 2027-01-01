using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Autoksiegowanie;

/// <summary>Dopasowuje dokument z korektami do metody kasowej i uzgadnia to, co już zapłacono.</summary>
public sealed class DopasowanieKasowe(
    IEnumerable<IZrodloDokumentowKsiegowania> zrodla, IFakturaRepository faktury, IDokumentZakupuRepository zakupy, AutoksiegowanieDokumentow ksiegowanie, KsiegowanieKasowe kasowe,
    IRozrachunkiRepository rozrachunki, RozliczanieRoznicKursowych roznice)
{
    /// <summary>Zwraca <c>false</c>, gdy zapis dokumentu albo korekty jest już w księdze.</summary>
    public async Task<Result<bool>> DopasujAsync(Guid dokumentId, CancellationToken cancellationToken)
    {
        var korekty = (await faktury.KorektyAsync(dokumentId, cancellationToken).ConfigureAwait(false)).Select(f => f.Id.Value)
            .Concat((await zakupy.KorektyAsync(dokumentId, cancellationToken).ConfigureAwait(false)).Select(d => d.Id.Value)).ToList();
        var gotowe = true;
        foreach (var id in korekty.Prepend(dokumentId))
        {
            if (await DokumentAsync(id, cancellationToken).ConfigureAwait(false) is { } dokument)
            {
                gotowe &= await ksiegowanie.DopasujAsync(dokument, cancellationToken).ConfigureAwait(false);
            }
        }

        if (await rozrachunki.DokumentuAsync(dokumentId, cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return gotowe;
        }

        if (await kasowe.UzgodnijAsync(r, cancellationToken).ConfigureAwait(false) is { IsFailure: true } brak)
        {
            return brak.Error;
        }

        // Zmiana metody zmienia kurs przychodu, a z nim różnice kursowe.
        foreach (var p in await rozrachunki.PlatnosciRozrachunkuAsync(r.Id, cancellationToken).ConfigureAwait(false))
        {
            if (await roznice.UzgodnijAsync(p.Id, r.Id, cancellationToken).ConfigureAwait(false) is { IsFailure: true } bezKursu)
            {
                return bezKursu.Error;
            }
        }

        return gotowe;
    }

    private async Task<DokumentDoKsiegowania?> DokumentAsync(Guid id, CancellationToken ct)
    {
        foreach (var z in zrodla)
        {
            if (await z.ZnajdzAsync(id, ct).ConfigureAwait(false) is { } dokument)
            {
                return dokument;
            }
        }

        return null;
    }
}

/// <summary>
/// Wyłącza dokument z metody kasowej albo obejmuje go nią z powrotem. Program nie rozpoznaje podmiotów powiązanych, rajów podatkowych ani sprzedaży środków trwałych
/// (art. 14c ust. 5–6 ustawy o PIT), więc decyduje użytkownik.
/// </summary>
[RequiresPermission("kpir.edycja")]
public sealed record UstawMetodeKasowaDokumentu(Guid Id, bool Stosuj) : ICommand<AutoksiegowanieDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => AutoksiegowanieSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UstawMetodeKasowaDokumentuHandler(IAutoksiegowanieRepository rejestr, IFakturaRepository faktury, DopasowanieKasowe dopasowanie)
    : IRequestHandler<UstawMetodeKasowaDokumentu, Result<AutoksiegowanieDto>>
{
    public async Task<Result<AutoksiegowanieDto>> Handle(UstawMetodeKasowaDokumentu request, CancellationToken cancellationToken)
    {
        if (await rejestr.GetAsync(new AutoksiegowanieId(request.Id), cancellationToken).ConfigureAwait(false) is not { } rekord)
        {
            return AutoksiegowanieSupport.NieIstnieje;
        }

        if (!AutoksiegowanieDokumentow.WyborMetodyKasowej(rekord))
        {
            return Error.BusinessRule("kpir.autoksiegowanie_nie_kasowe", "Ten dokument nie jest rozliczany metodą kasową albo jest korektą — zmień dokument pierwotny.");
        }

        if (!request.Stosuj && await faktury.GetAsync(new FakturaId(rekord.DokumentId), cancellationToken).ConfigureAwait(false) is { Rodzaj: RodzajFaktury.Koncowa })
        {
            return Error.BusinessRule("kpir.metoda_kasowa_zaliczki", "Faktura końcowa ma zaliczki rozliczone w dniu wpłaty, więc nie można jej wyłączyć z metody kasowej.");
        }

        rekord.UstawMetodeKasowa(request.Stosuj);
        var gotowe = await dopasowanie.DopasujAsync(rekord.DokumentId, cancellationToken).ConfigureAwait(false);
        if (gotowe.IsFailure)
        {
            return gotowe.Error;
        }

        return gotowe.Value
            ? AutoksiegowanieDto.Z(rekord)
            : Error.BusinessRule("kpir.autoksiegowanie_do_wystornowania", "Zapis tego dokumentu jest już w księdze. Najpierw go wystornuj.");
    }
}

/// <summary><see cref="DoWystornowania"/> — dokumenty, których zapis jest już w księdze i trzeba go wystornować.</summary>
public sealed record PrzeliczenieMetodyKasowejDto(int Dokumentow, IReadOnlyList<string> DoWystornowania);

/// <summary>Dopasowuje dokumenty roku do zapisanego albo usuniętego wyboru metody kasowej. Można powtarzać.</summary>
[RequiresPermission("kpir.edycja")]
public sealed record PrzeliczMetodeKasowa(int Rok) : ICommand<PrzeliczenieMetodyKasowejDto>, ITenantScoped;

public sealed class PrzeliczMetodeKasowaValidator : AbstractValidator<PrzeliczMetodeKasowa>
{
    public PrzeliczMetodeKasowaValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").OverridePropertyName("rok").WithMessage("Rok 2000–2200.");
}

internal sealed class PrzeliczMetodeKasowaHandler(IUjeciaKasoweRepository ujecia, IAutoksiegowanieRepository rejestr, DopasowanieKasowe dopasowanie)
    : IRequestHandler<PrzeliczMetodeKasowa, Result<PrzeliczenieMetodyKasowejDto>>
{
    public async Task<Result<PrzeliczenieMetodyKasowejDto>> Handle(PrzeliczMetodeKasowa request, CancellationToken cancellationToken)
    {
        var dokumenty = await ujecia.DokumentyRokuAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        var doWystornowania = new List<Guid>();
        foreach (var id in dokumenty)
        {
            var gotowe = await dopasowanie.DopasujAsync(id, cancellationToken).ConfigureAwait(false);
            if (gotowe.IsFailure)
            {
                return gotowe.Error;
            }

            if (!gotowe.Value)
            {
                doWystornowania.Add(id);
            }
        }

        var numery = await rejestr.DokumentyAsync(doWystornowania, cancellationToken).ConfigureAwait(false);
        return new PrzeliczenieMetodyKasowejDto(dokumenty.Count, [.. numery.Values.Select(d => d.Numer).Order(StringComparer.Ordinal)]);
    }
}
