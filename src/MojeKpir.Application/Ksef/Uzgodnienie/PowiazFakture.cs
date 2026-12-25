using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>Dokument zakupu, który według użytkownika jest fakturą z KSeF.</summary>
public sealed record PowiazFaktureKsefDane(Guid DokumentId);

/// <summary>
/// Wiąże fakturę z KSeF z dokumentem wybranym przez człowieka, także gdy numer albo kwota się różnią (różnice zostają widoczne w uzgodnieniu). Dokumentu nie zmienia: nie dopisuje mu
/// numeru KSeF, bo zatwierdzony dokument i jego zapisy są niezmienne. Wymaga też <c>zakupy.edycja</c>.
/// </summary>
[RequiresPermission("ksef.import")]
[AllowApiKey]
public sealed record PowiazFaktureKsef(Guid Id, Guid DokumentId) : ICommand<FakturaZakupuKsefDto>, ITenantScoped;

internal sealed class PowiazFaktureKsefHandler(
    IKsefZakupyRepository zakupy, ICurrentPermissions permissions, ICurrentUser user, ITranslator translator, TimeProvider time)
    : IRequestHandler<PowiazFaktureKsef, Result<FakturaZakupuKsefDto>>
{
    public async Task<Result<FakturaZakupuKsefDto>> Handle(PowiazFaktureKsef request, CancellationToken cancellationToken)
    {
        if (await zakupy.FakturaAsync(new FakturaZakupuKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return KsefZakupySupport.NieIstnieje;
        }

        if (!await ZalacznikiSupport.MaAsync(permissions, "zakupy.edycja", cancellationToken).ConfigureAwait(false))
        {
            return Error.Forbidden("ksef.import_bez_zakupow", "Do importu potrzebne jest też uprawnienie do edycji zakupów.");
        }

        if (f.MoznaImportowac() is { IsFailure: true } niedozwolony)
        {
            return niedozwolony.Error;
        }

        if (await zakupy.DokumentAsync(request.DokumentId, cancellationToken).ConfigureAwait(false) is not { } dokument)
        {
            const string tekst = "Wybierz istniejący, nieanulowany dokument zakupu.";
            return Error.Validation("ksef.powiazanie_dokument", tekst, new Dictionary<string, string[]> { ["dokumentId"] = [tekst] });
        }

        if ((dokument.NumerKsef is { } numer && numer != f.NumerKsef)
            || (await zakupy.PoDokumencieAsync(request.DokumentId, cancellationToken).ConfigureAwait(false)).Any(x => x.Srodowisko == f.Srodowisko && x.Id != f.Id))
        {
            return Error.Conflict("ksef.powiazanie_zajete", "Ten dokument należy już do innej faktury z KSeF.");
        }

        var wynik = f.Zaimportuj(request.DokumentId, true, user.UserId?.Value, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : FakturaZakupuKsefDto.Z(f, translator);
    }
}
