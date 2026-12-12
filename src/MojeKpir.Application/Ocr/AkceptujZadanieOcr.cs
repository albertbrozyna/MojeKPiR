using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ocr;

/// <summary>Wybór kontrahenta ze szkicu: <c>Rola</c> = <c>sprzedawca</c> | <c>nabywca</c>; <c>Tryb</c> = <c>powiaz</c> (istniejący po NIP albo nowy) | <c>aktualizuj</c> (też zmienia nazwę istniejącego).</summary>
public sealed record KontrahentOcrWybor(string Rola, string Tryb);

public sealed record AkceptacjaOcrDto(ZadanieOcrDto Zadanie, Guid? KontrahentId, string? KontrahentAkcja) : IAuditSubject
{
    string IAuditSubject.ResourceType => "zadanie-ocr";

    string IAuditSubject.ResourceId => Zadanie.Id.ToString();
}

/// <summary>
/// Zatwierdza (poprawiony przez człowieka) szkic. <c>Pola</c> to pełny końcowy zestaw wartości. Opcjonalnie tworzy/powiązuje/aktualizuje kontrahenta
/// istniejącymi poleceniami kontrahentów (deduplikacja po NIP; wymaga <c>kontrahenci.edycja</c>). Nic poza tym nie jest księgowane — szkic zostaje jako <c>SzkicDokumentu</c>.
/// </summary>
[RequiresPermission("ocr.akceptuj")]
public sealed record AkceptujZadanieOcr(Guid Id, IReadOnlyDictionary<string, string?> Pola, KontrahentOcrWybor? Kontrahent) : ICommand<AkceptacjaOcrDto>, ITenantScoped;

public sealed class AkceptujZadanieOcrValidator : AbstractValidator<AkceptujZadanieOcr>
{
    public AkceptujZadanieOcrValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Pola).NotNull().Must(p => p.Count <= SzkicLogika.MaksPol).WithMessage("Zbyt wiele pól szkicu.");
        RuleFor(x => x.Kontrahent!.Rola).Must(r => r is "sprzedawca" or "nabywca").When(x => x.Kontrahent is not null).WithMessage("Rola: sprzedawca lub nabywca.");
        RuleFor(x => x.Kontrahent!.Tryb).Must(t => t is "powiaz" or "aktualizuj").When(x => x.Kontrahent is not null).WithMessage("Tryb: powiaz lub aktualizuj.");
    }
}

internal sealed class AkceptujZadanieOcrHandler(
    IZadanieOcrRepository zadania, IKontrahentRepository kontrahenci, IFieldEncryptor encryptor, ISzkicSerializer serializer, ICurrentPermissions permissions, IServiceProvider services,
    ITenantContext tenant, ICurrentUser user, TimeProvider time)
    : IRequestHandler<AkceptujZadanieOcr, Result<AkceptacjaOcrDto>>
{
    public async Task<Result<AkceptacjaOcrDto>> Handle(AkceptujZadanieOcr request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var z = await zadania.GetAsync(new ZadanieOcrId(request.Id), cancellationToken).ConfigureAwait(false);
        if (z is null)
        {
            return OcrSupport.NieIstnieje;
        }

        if (z.Status != StatusZadaniaOcr.Gotowe || z.WynikZaszyfrowany is not { } koperta)
        {
            return Error.BusinessRule("ocr.status", "Zaakceptować można tylko gotowy szkic.");
        }

        if (request.Kontrahent is not null && !await ZalacznikiSupport.MaAsync(permissions, "kontrahenci.edycja", cancellationToken).ConfigureAwait(false))
        {
            return OcrSupport.BrakUprawnienia("kontrahenci.edycja");
        }

        var kontekst = OcrSupport.Kontekst(tenantId, z.Id.Value);
        var zapisany = serializer.Deserializuj(await encryptor.DecryptAsync(koperta, kontekst, cancellationToken).ConfigureAwait(false)) ?? SzkicDokumentu.Pusty;
        var zatwierdzony = SzkicLogika.Zatwierdz(zapisany, request.Pola);
        if (zatwierdzony.IsFailure)
        {
            return zatwierdzony.Error;
        }

        Guid? kontrahentId = null;
        string? akcja = null;
        if (request.Kontrahent is { } wybor)
        {
            var wynik = await ObsluzKontrahentaAsync(wybor, zatwierdzony.Value, cancellationToken).ConfigureAwait(false);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }

            (kontrahentId, akcja) = wynik.Value;
        }

        var szyfrogram = await encryptor.EncryptAsync(serializer.Serializuj(zatwierdzony.Value), kontekst, cancellationToken).ConfigureAwait(false);
        var akceptacja = z.Akceptuj(szyfrogram, kontrahentId, user.UserId?.Value, time.GetUtcNow());
        return akceptacja.IsFailure ? akceptacja.Error : new AkceptacjaOcrDto(ZadanieOcrDto.Z(z, zatwierdzony.Value), kontrahentId, akcja);
    }

    private async Task<Result<(Guid Id, string Akcja)>> ObsluzKontrahentaAsync(KontrahentOcrWybor wybor, SzkicDokumentu szkic, CancellationToken cancellationToken)
    {
        var sprzedawca = wybor.Rola == "sprzedawca";
        var nip = szkic.Wartosc(sprzedawca ? PolaSzkicu.SprzedawcaNip : PolaSzkicu.NabywcaNip);
        var nazwa = szkic.Wartosc(sprzedawca ? PolaSzkicu.SprzedawcaNazwa : PolaSzkicu.NabywcaNazwa);
        if (nip is null || nazwa is null)
        {
            return Error.Validation("ocr.brak_danych_kontrahenta", "Do utworzenia lub powiązania kontrahenta potrzebne są NIP i nazwa wskazanej strony.");
        }

        var istniejacy = await kontrahenci.FindActiveByNipAsync(nip, null, cancellationToken).ConfigureAwait(false);
        if (istniejacy is null)
        {
            var dane = new KontrahentDane(RodzajKontrahenta.Firma, RodzajIdentyfikatora.Nip, nip, "PL", nazwa, null, "PL", null, null, sprzedawca, !sprzedawca, null, null);
            var blad = new KontrahentDaneValidator().Validate(dane);
            if (!blad.IsValid)
            {
                return Error.Validation("ocr.kontrahent_niepoprawny", string.Join(' ', blad.Errors.Select(e => e.ErrorMessage)));
            }

            var utworz = await services.GetRequiredService<IRequestHandler<UtworzKontrahenta, Result<KontrahentDto>>>()
                .Handle(new UtworzKontrahenta(dane), cancellationToken).ConfigureAwait(false);
            return utworz.IsFailure ? utworz.Error : (utworz.Value.Id, "utworzony");
        }

        if (wybor.Tryb != "aktualizuj")
        {
            return (istniejacy.Id.Value, "powiazany");
        }

        var zmiana = new KontrahentDane(
            istniejacy.Rodzaj, istniejacy.RodzajIdentyfikatora, istniejacy.Identyfikator, istniejacy.KrajIdentyfikatora, nazwa, AdresDto.Z(istniejacy.Adres), istniejacy.Kraj,
            istniejacy.Email, istniejacy.Telefon, istniejacy.Dostawca || sprzedawca, istniejacy.Odbiorca || !sprzedawca, istniejacy.DomyslnyTerminPlatnosciDni, istniejacy.Notatki);
        var walidacja = new KontrahentDaneValidator().Validate(zmiana);
        if (!walidacja.IsValid)
        {
            return Error.Validation("ocr.kontrahent_niepoprawny", string.Join(' ', walidacja.Errors.Select(e => e.ErrorMessage)));
        }

        var zmien = await services.GetRequiredService<IRequestHandler<ZmienKontrahenta, Result<KontrahentDto>>>()
            .Handle(new ZmienKontrahenta(istniejacy.Id.Value, zmiana), cancellationToken).ConfigureAwait(false);
        return zmien.IsFailure ? zmien.Error : (istniejacy.Id.Value, "zaktualizowany");
    }
}

[RequiresPermission("ocr.akceptuj")]
public sealed record OdrzucZadanieOcr(Guid Id) : ICommand<ZadanieOcrDto>, ITenantScoped;

internal sealed class OdrzucZadanieOcrHandler(IZadanieOcrRepository zadania, ICurrentUser user, TimeProvider time) : IRequestHandler<OdrzucZadanieOcr, Result<ZadanieOcrDto>>
{
    public async Task<Result<ZadanieOcrDto>> Handle(OdrzucZadanieOcr request, CancellationToken cancellationToken)
    {
        var z = await zadania.GetAsync(new ZadanieOcrId(request.Id), cancellationToken).ConfigureAwait(false);
        if (z is null)
        {
            return OcrSupport.NieIstnieje;
        }

        var wynik = z.Odrzuc(user.UserId?.Value, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : ZadanieOcrDto.Z(z);
    }
}
