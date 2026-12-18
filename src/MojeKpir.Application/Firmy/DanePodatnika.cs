using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

/// <summary>Dane podatnika do nagłówków JPK (O-07c-1). Dane osobowe — odczyt wymaga uprawnienia do profilu, zmiana jest audytowana.</summary>
public sealed record DanePodatnikaDto(string? Imie, string? Nazwisko, DateOnly? DataUrodzenia, string? KodUrzedu, bool Kompletne)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-podatnik";

    string Security.IAuditSubject.ResourceId => "podatnik";

    internal static DanePodatnikaDto Z(Firma? f) => f is null
        ? new(null, null, null, null, false)
        : new(f.PodatnikImie, f.PodatnikNazwisko, f.PodatnikDataUrodzenia, f.KodUrzeduSkarbowego, f.DanePodatnikaKompletne);
}

public sealed record UstawDanePodatnikaDane(string? Imie, string? Nazwisko, DateOnly? DataUrodzenia, string? KodUrzedu);

[RequiresPermission("firma.odczyt")]
public sealed record PobierzDanePodatnika : IQuery<DanePodatnikaDto>, ITenantScoped;

internal sealed class PobierzDanePodatnikaHandler(IFirmaRepository firmy) : IRequestHandler<PobierzDanePodatnika, Result<DanePodatnikaDto>>
{
    public async Task<Result<DanePodatnikaDto>> Handle(PobierzDanePodatnika request, CancellationToken cancellationToken) =>
        DanePodatnikaDto.Z(await firmy.GetAsync(cancellationToken).ConfigureAwait(false));
}

/// <summary>Ustawia dane podatnika; wymaga istniejącego profilu firmy (najpierw PUT /firma).</summary>
[RequiresPermission("firma.edycja")]
public sealed record UstawDanePodatnika(UstawDanePodatnikaDane Dane) : ICommand<DanePodatnikaDto>, ITenantScoped;

public sealed class UstawDanePodatnikaValidator : AbstractValidator<UstawDanePodatnika>
{
    public UstawDanePodatnikaValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class UstawDanePodatnikaHandler(IFirmaRepository firmy) : IRequestHandler<UstawDanePodatnika, Result<DanePodatnikaDto>>
{
    public async Task<Result<DanePodatnikaDto>> Handle(UstawDanePodatnika request, CancellationToken cancellationToken)
    {
        if (await firmy.GetAsync(cancellationToken).ConfigureAwait(false) is not { } firma)
        {
            return Error.BusinessRule("firma.brak_profilu", "Najpierw uzupełnij profil firmy.");
        }

        var d = request.Dane;
        var wynik = firma.UstawDanePodatnika(d.Imie, d.Nazwisko, d.DataUrodzenia, d.KodUrzedu);
        return wynik.IsFailure ? wynik.Error : DanePodatnikaDto.Z(firma);
    }
}
