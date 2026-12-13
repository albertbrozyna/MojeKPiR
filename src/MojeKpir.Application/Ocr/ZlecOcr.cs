using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Ocr;

/// <summary>
/// Zleca odczyt danych z załącznika (PDF/PNG/JPEG). Zadanie jest asynchroniczne (outbox); wynik to szkic do przeglądu, nic nie jest księgowane.
/// Powtórne zlecenie dla tej samej wersji (w toku, gotowe, zaakceptowane) zwraca istniejące zadanie. Wymaga uprawnień do odczytu załączników właściciela.
/// </summary>
[RequiresPermission("ocr.zlec")]
[AllowApiKey]
public sealed record ZlecOcr(Guid ZalacznikId, int? Wersja) : ICommand<ZadanieOcrDto>, ITenantScoped;

public sealed class ZlecOcrValidator : AbstractValidator<ZlecOcr>
{
    public ZlecOcrValidator()
    {
        RuleFor(x => x.ZalacznikId).NotEmpty();
        RuleFor(x => x.Wersja).GreaterThanOrEqualTo(1).When(x => x.Wersja is not null);
    }
}

internal sealed class ZlecOcrHandler(
    IZadanieOcrRepository zadania, IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, RejestrSilnikowOcr silniki,
    IOptions<OcrOptions> options, IOptions<ZalacznikiOptions> zalOptions, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZlecOcr, Result<ZadanieOcrDto>>
{
    public async Task<Result<ZadanieOcrDto>> Handle(ZlecOcr request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var o = options.Value;
        if (!o.Wlaczony)
        {
            return OcrSupport.Wylaczony;
        }

        // Załącznik widziany wyłącznie z uprawnieniami do jego odczytu (zalaczniki.odczyt + uprawnienie właściciela) — zlecenie nie omija autoryzacji załączników.
        if (!await ZalacznikiSupport.MaAsync(permissions, "zalaczniki.odczyt", cancellationToken).ConfigureAwait(false))
        {
            return OcrSupport.BrakUprawnienia("zalaczniki.odczyt");
        }

        var zalacznik = await zalaczniki.GetAsync(new ZalacznikId(request.ZalacznikId), cancellationToken).ConfigureAwait(false);
        if (zalacznik is null || zalacznik.Usuniety)
        {
            return OcrSupport.ZalacznikNieIstnieje;
        }

        if (wlasciciele.Find(zalacznik.WlascicielTyp) is not { } wlasciciel
            || !await ZalacznikiSupport.MaAsync(permissions, wlasciciel.UprawnienieOdczytu, cancellationToken).ConfigureAwait(false))
        {
            return OcrSupport.ZalacznikNieIstnieje;
        }

        var numer = request.Wersja ?? zalacznik.AktualnaWersja;
        var wersja = zalacznik.Wersje.FirstOrDefault(w => w.Numer == numer);
        if (wersja is null)
        {
            return OcrSupport.ZalacznikNieIstnieje;
        }

        if (!OcrSupport.ObslugiwaneTypy.Contains(wersja.TypTresci))
        {
            return OcrSupport.TypNieobslugiwany;
        }

        if (wersja.StatusSkanu == StatusSkanu.Zainfekowany)
        {
            return OcrSupport.Wirus;
        }

        if (wersja.Rozmiar > Math.Min(o.MaksRozmiarBajtow, zalOptions.Value.MaksRozmiarBajtow))
        {
            return OcrSupport.ZaDuzy;
        }

        if (silniki.Kandydaci(wersja.TypTresci).Count == 0)
        {
            return OcrSupport.BrakSilnika;
        }

        if (await zadania.FindActiveAsync(zalacznik.Id.Value, numer, cancellationToken).ConfigureAwait(false) is { } istniejace)
        {
            return ZadanieOcrDto.Z(istniejace);
        }

        if (await zadania.CountOpenAsync(cancellationToken).ConfigureAwait(false) >= o.MaksOtwartychZadan)
        {
            return OcrSupport.Limit;
        }

        var nowe = ZadanieOcr.Zaplanuj(new ZadanieOcrId(ids.NewId()), tenantId, zalacznik.Id.Value, numer, user.UserId?.Value, time.GetUtcNow(), o.RetencjaDni);
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        zadania.Add(nowe.Value);
        return ZadanieOcrDto.Z(nowe.Value);
    }
}
