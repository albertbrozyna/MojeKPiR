using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.KursyWalut;

/// <summary>Moduł kursów walut (ADR-059): rejestruje opcje, dostawcę kursów i prefetch; handlery, walidatory i job dochodzą ze skanowania assembly.</summary>
public sealed class KursyWalutModule : IModule
{
    public string Name => "KursyWalut";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.Configure<KursyWalutOptions>(configuration.GetSection(KursyWalutOptions.Section));
        services.AddScoped<IExchangeRateProvider, ExchangeRateProvider>();
        services.AddScoped<KursyWalutPrefetcher>();
    }
}

internal sealed class KursyWalutPermissionProvider : IPermissionProvider
{
    public string Modul => "KursyWalut";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kursy-walut", "odczyt", "Podgląd kursów walut (ostatni kurs NBP przed dniem)"),
    ];
}

/// <summary>Surowy kurs z publikacji źródła; bez rozstrzygnięcia, który dzień kursu stosuje VAT/PIT.</summary>
public sealed record KursWalutyDto(string Waluta, string Tabela, string NumerTabeli, DateOnly DataKursu, decimal Kurs, string Zrodlo, DateOnly DataZapytania, string Uwaga);

[RequiresPermission("kursy-walut.odczyt")]
[AllowApiKey]
[BezWspolnegoPolaczenia]
public sealed record PobierzKursWaluty(string? Waluta, DateOnly? Data, string? Tabela) : IQuery<KursWalutyDto>, ITenantScoped;

public sealed class PobierzKursWalutyValidator : AbstractValidator<PobierzKursWaluty>
{
    public PobierzKursWalutyValidator(IOptions<KursyWalutOptions> options, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        RuleFor(x => x.Waluta).NotEmpty().Length(3).Matches("^[A-Za-z]{3}$").WithMessage("Kod waluty to 3 litery (ISO 4217).")
            .Must(w => !string.Equals(w, "PLN", StringComparison.OrdinalIgnoreCase)).WithMessage("PLN jest walutą bazową — nie ma dla niej kursu.");
        RuleFor(x => x.Data).NotNull().WithMessage("Data jest wymagana.");
        RuleFor(x => x.Data).Must(d => d >= options.Value.NajwczesniejszaData).When(x => x.Data is not null)
            .WithMessage(x => $"Data nie może być wcześniejsza niż {options.Value.NajwczesniejszaData:yyyy-MM-dd} (początek archiwum NBP).");
        RuleFor(x => x.Data).Must(d => d <= DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(31)).When(x => x.Data is not null)
            .WithMessage("Data nie może wybiegać więcej niż 31 dni w przyszłość.");
        RuleFor(x => x.Tabela).Must(t => t is "A" or "B" or "a" or "b").When(x => !string.IsNullOrEmpty(x.Tabela)).WithMessage("Tabela: A lub B.");
    }
}

internal sealed class PobierzKursWalutyHandler(IExchangeRateProvider provider) : IRequestHandler<PobierzKursWaluty, Result<KursWalutyDto>>
{
    public const string Uwaga =
        "Surowy ostatni kurs średni opublikowany przed dniem zapytania. Wybór dnia kursu dla VAT/PIT nie jest tu rozstrzygany (reguły do weryfikacji: BACKLOG V-12, V-30).";

    public async Task<Result<KursWalutyDto>> Handle(PobierzKursWaluty request, CancellationToken cancellationToken)
    {
        TabelaKursow? tabela = request.Tabela is { Length: > 0 } t ? Enum.Parse<TabelaKursow>(t, ignoreCase: true) : null;
        var data = request.Data!.Value;
        var wynik = await provider.OstatniPrzedDniemAsync(request.Waluta!, data, tabela, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : new KursWalutyDto(wynik.Value.Waluta, wynik.Value.Tabela.ToString(), wynik.Value.NumerTabeli, wynik.Value.DataObowiazywania, wynik.Value.Kurs, "NBP", data, Uwaga);
    }
}
