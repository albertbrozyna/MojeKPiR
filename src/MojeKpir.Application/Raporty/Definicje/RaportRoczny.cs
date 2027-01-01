using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Wspólna część raportów „rok po miesiącach”: nazwa z tłumaczeń, parametr <c>rok</c> (domyślnie bieżący) i miesiące do pokazania.</summary>
internal abstract class RaportRoczny(IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    public abstract string Code { get; }

    public string Name => translator.T($"raport.{Code}.nazwa");

    public string Description => translator.T($"raport.{Code}.opis");

    public abstract string? RequiredPermission { get; }

    public virtual IReadOnlyList<ReportParameterDefinition> Parameters =>
        [new("rok", translator.T("raport.parametr.rok"), ReportParameterType.Number, Required: true, Default: FormattableString.Invariant($"{kalendarz.Today().Year}"), Min: 2000, Max: 2200)];

    protected ITranslator Translator => translator;

    protected DateOnly Dzis => kalendarz.Today();

    public virtual bool IsAvailable(Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return RequiredPermission is null || hasPermission(RequiredPermission);
    }

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var rok = parameters.Number("rok")!.Value;
        return rok != decimal.Truncate(rok)
            ? RaportySupport.Parametr("rok", translator.T("kpir.raport.liczba_calkowita"))
            : await RokAsync((int)rok, parameters, context, cancellationToken).ConfigureAwait(false);
    }

    protected abstract Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct);

    /// <summary>Ostatni miesiąc do pokazania: w bieżącym roku bieżący (albo późniejszy, jeśli są w nim dane), w innych grudzień.</summary>
    protected int OstatniMiesiac(int rok, int ostatniZDanymi) => rok == Dzis.Year ? Math.Max(Dzis.Month, ostatniZDanymi) : 12;

    protected static string Miesiac(int rok, int miesiac) => FormattableString.Invariant($"{rok:D4}-{miesiac:D2}");

    protected ReportColumn Tekst(string klucz) => new(klucz, translator.T($"raport.kolumna.{klucz}"), ReportColumnType.Text);

    protected ReportColumn Data(string klucz) => new(klucz, translator.T($"raport.kolumna.{klucz}"), ReportColumnType.Date);

    protected ReportColumn Liczba(string klucz) => new(klucz, translator.T($"raport.kolumna.{klucz}"), ReportColumnType.Number);

    protected ReportColumn Kwota(string klucz) => new(klucz, translator.T($"raport.kolumna.{klucz}"), ReportColumnType.Money);
}
