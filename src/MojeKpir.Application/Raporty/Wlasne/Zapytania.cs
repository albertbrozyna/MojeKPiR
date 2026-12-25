using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Raporty;

public sealed record OpcjaDto(string Kod, string Nazwa);

/// <summary>Operator filtra dla edytora: ile wartości podać i czy wolno pytać o nie przy uruchomieniu.</summary>
public sealed record OperatorFiltraDto(string Kod, string Nazwa, int MinWartosci, int MaksWartosci, bool MoznaPytac);

public sealed record PoleZrodlaDto(string Klucz, string Etykieta, string Typ, string? PoleWaluty, bool Wrazliwe, IReadOnlyList<ReportParameterOption>? Opcje, IReadOnlyList<string> Funkcje);

public sealed record ZrodloRaportuDto(string Kod, string Nazwa, string Opis, bool MaOkres, IReadOnlyList<PoleZrodlaDto> Pola);

/// <summary>Wszystko, z czego można złożyć raport — tylko źródła i pola dostępne dla użytkownika.</summary>
public sealed record ZrodlaRaportowDto(
    IReadOnlyList<ZrodloRaportuDto> Zrodla, IReadOnlyDictionary<string, IReadOnlyList<OperatorFiltraDto>> Operatory, IReadOnlyList<OpcjaDto> Funkcje, IReadOnlyList<OpcjaDto> Przedzialy,
    IReadOnlyList<OpcjaDto> Okresy, bool MoznaFirmowe);

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record ZrodlaRaportow : IQuery<ZrodlaRaportowDto>, ITenantScoped;

internal sealed class ZrodlaRaportowHandler(ReportSources sources, WykonawcaRaportu wykonawca, RaportyWlasneSupport support, ITranslator translator)
    : IRequestHandler<ZrodlaRaportow, Result<ZrodlaRaportowDto>>
{
    public async Task<Result<ZrodlaRaportowDto>> Handle(ZrodlaRaportow request, CancellationToken cancellationToken)
    {
        var has = await support.UprawnieniaAsync(cancellationToken).ConfigureAwait(false);
        var zrodla = new List<ZrodloRaportuDto>();
        foreach (var z in sources.All.Where(z => has(z.RequiredPermission)).OrderBy(z => z.Name, StringComparer.CurrentCulture))
        {
            var pola = (await wykonawca.PolaAsync(z, cancellationToken).ConfigureAwait(false)).Where(p => p.RequiredPermission is null || has(p.RequiredPermission));
            zrodla.Add(new ZrodloRaportuDto(
                z.Code, z.Name, z.Description, z.PeriodField is not null,
                [.. pola.Select(p => new PoleZrodlaDto(p.Key, p.Label, Typ(p.Type), p.CurrencyField, p.Sensitive, p.Options, FunkcjeRaportu.Dla(p)))]));
        }

        IReadOnlyList<OpcjaDto> Opcje(string grupa, IReadOnlyList<string> kody) => [.. kody.Select(k => new OpcjaDto(k, translator.T($"raport.{grupa}.{k}")))];
        return new ZrodlaRaportowDto(
            zrodla,
            Enum.GetValues<ReportColumnType>().ToDictionary(Typ, t => (IReadOnlyList<OperatorFiltraDto>)
                [.. OperatoryFiltra.Dla(t).Select(o => new OperatorFiltraDto(o.Kod, translator.T($"raport.operator.{o.Kod}"), o.MinWartosci, o.MaksWartosci, o.MoznaPytac))]),
            Opcje("funkcja", FunkcjeRaportu.Wszystkie), Opcje("przedzial", PrzedzialyRaportu.Wszystkie), Opcje("okres", OkresyRaportu.Wszystkie),
            has(RaportyWlasneSupport.UprawnienieFirmowe));
    }

    private static string Typ(ReportColumnType typ) => typ.ToString().ToLowerInvariant();
}

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record ListaRaportowWlasnych : IQuery<IReadOnlyList<RaportWlasnyDto>>, ITenantScoped;

internal sealed class ListaRaportowWlasnychHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support) : IRequestHandler<ListaRaportowWlasnych, Result<IReadOnlyList<RaportWlasnyDto>>>
{
    public async Task<Result<IReadOnlyList<RaportWlasnyDto>>> Handle(ListaRaportowWlasnych request, CancellationToken cancellationToken)
    {
        var has = await support.UprawnieniaAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new List<RaportWlasnyDto>();
        foreach (var r in await repo.ListAsync(support.Uzytkownik, cancellationToken).ConfigureAwait(false))
        {
            if (await support.WidocznyAsync(r, support.Definicja(r.Definicja), has, cancellationToken).ConfigureAwait(false))
            {
                wynik.Add(await support.DtoAsync(r, cancellationToken).ConfigureAwait(false));
            }
        }

        return wynik;
    }
}

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record PobierzRaportWlasny(Guid Id) : IQuery<RaportWlasnyDto>, ITenantScoped;

internal sealed class PobierzRaportWlasnyHandler(RaportyWlasneSupport support) : IRequestHandler<PobierzRaportWlasny, Result<RaportWlasnyDto>>
{
    public async Task<Result<RaportWlasnyDto>> Handle(PobierzRaportWlasny request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: false, cancellationToken).ConfigureAwait(false);
        return r.IsFailure ? r.Error : await support.DtoAsync(r.Value, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("raporty.odczyt")]
[AllowApiKey]
public sealed record HistoriaRaportuWlasnego(Guid Id) : IQuery<IReadOnlyList<RaportWersjaDto>>, ITenantScoped;

internal sealed class HistoriaRaportuWlasnegoHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support)
    : IRequestHandler<HistoriaRaportuWlasnego, Result<IReadOnlyList<RaportWersjaDto>>>
{
    public async Task<Result<IReadOnlyList<RaportWersjaDto>>> Handle(HistoriaRaportuWlasnego request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: false, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        // Starsza wersja mogła czytać inne źródło lub pola — pokazujemy tylko te, do których użytkownik ma uprawnienia.
        var has = await support.UprawnieniaAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new List<RaportWersjaDto>();
        foreach (var w in await repo.WersjeAsync(r.Value.Id, cancellationToken).ConfigureAwait(false))
        {
            var definicja = support.Definicja(w.Definicja);
            if (await support.WidocznyAsync(r.Value, definicja, has, cancellationToken).ConfigureAwait(false))
            {
                wynik.Add(new RaportWersjaDto(w.Numer, LocalizedText.Parse(w.Nazwa).Values, definicja, w.Autor, w.PrzywroconaWersja, w.UtworzonoO));
            }
        }

        return wynik;
    }
}

/// <summary>Wynik niezapisanej definicji (pierwsze wiersze) wraz z parametrami, o które raport zapyta.</summary>
public sealed record PodgladRaportuDto(IReadOnlyList<RaportParametrDto> Parametry, RaportWynikDto Wynik);

[RequiresPermission(RaportyWlasneSupport.UprawnienieWlasne)]
public sealed record PodgladRaportu(DefinicjaRaportu Definicja, IReadOnlyDictionary<string, string?>? Parametry) : IQuery<PodgladRaportuDto>, ITenantScoped;

public sealed class PodgladRaportuValidator : AbstractValidator<PodgladRaportu>
{
    public PodgladRaportuValidator()
    {
        RuleFor(x => x.Definicja).NotNull();
        RuleFor(x => x.Parametry).Must(p => p is null || p.Count <= 50).WithMessage("Zbyt wiele parametrów.");
    }
}

internal sealed class PodgladRaportuHandler(WykonawcaRaportu wykonawca, RaportyWlasneSupport support, IOptions<RaportyOptions> options) : IRequestHandler<PodgladRaportu, Result<PodgladRaportuDto>>
{
    public async Task<Result<PodgladRaportuDto>> Handle(PodgladRaportu request, CancellationToken cancellationToken)
    {
        var has = await support.UprawnieniaAsync(cancellationToken).ConfigureAwait(false);
        var poprawna = await wykonawca.SprawdzAsync(request.Definicja, has, cancellationToken).ConfigureAwait(false);
        if (poprawna.IsFailure)
        {
            return poprawna.Error;
        }

        var zrodlo = wykonawca.Zrodlo(request.Definicja.Zrodlo)!;
        var parametry = wykonawca.Parametry(request.Definicja, zrodlo, await wykonawca.PolaAsync(zrodlo, cancellationToken).ConfigureAwait(false));
        var wartosci = ReportParameterBinder.Bind(parametry, request.Parametry);
        if (wartosci.IsFailure)
        {
            return wartosci.Error;
        }

        var maks = options.Value.MaksWierszyPodgladu;
        var wynik = await wykonawca.WykonajAsync(request.Definicja, wartosci.Value, new ReportRunContext(maks, has), cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : new PodgladRaportuDto([.. parametry.Select(RaportParametrDto.Z)], RaportWynikDto.Z("podglad", string.Empty, wynik.Value with { Rows = [.. wynik.Value.Rows.Take(maks)], Truncated = wynik.Value.Rows.Count > maks }));
    }
}
