using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Uwaga do odczytanej faktury — do sprawdzenia przez człowieka, nie blokuje zapisu dokumentu.</summary>
public sealed record UwagaKsefDto(string Kod, string Komunikat);

/// <summary>
/// Propozycja dokumentu zakupu z pliku KSeF — niczego nie zapisuje; użytkownik uzupełnia kategorie i zapisuje szkic zwykłą drogą. <paramref name="Typ"/> — kod typu dokumentu,
/// <paramref name="BledyPliku"/> — niezgodności z wymogami KSeF (plik zmieniony albo spoza KSeF).
/// </summary>
public sealed record ZakupZKsefDto(
    string? Struktura, string Typ, DokumentZakupuDane Dane, decimal? BruttoFaktury, IReadOnlyList<UwagaKsefDto> Uwagi, IReadOnlyList<BladPlikuKsefDto> BledyPliku);

/// <summary>Odczytuje plik XML faktury z KSeF i proponuje dane dokumentu zakupu.</summary>
[RequiresPermission("zakupy.edycja")]
[AllowApiKey]
public sealed record OdczytajZakupKsef(Stream? Tresc, string? NumerKsef = null) : IQuery<ZakupZKsefDto>, ITenantScoped;

public sealed class OdczytajZakupKsefValidator : AbstractValidator<OdczytajZakupKsef>
{
    public OdczytajZakupKsefValidator() => RuleFor(x => x.NumerKsef).MaximumLength(64);
}

internal sealed class OdczytajZakupKsefHandler(
    IRuleSetResolver reguly, SprawdzaniePlikuFa sprawdzanie, IFirmaRepository firmy, IKontrahentRepository kontrahenci, IBusinessCalendar kalendarz, ITranslator translator)
    : IRequestHandler<OdczytajZakupKsef, Result<ZakupZKsefDto>>
{
    public async Task<Result<ZakupZKsefDto>> Handle(OdczytajZakupKsef request, CancellationToken cancellationToken)
    {
        string? numer = null;
        if (!string.IsNullOrWhiteSpace(request.NumerKsef))
        {
            var n = NumerKsef.Create(request.NumerKsef);
            if (n.IsFailure)
            {
                return Pole(n.Error, "numerKsef");
            }

            numer = n.Value.Value;
        }

        var dzis = kalendarz.Today();
        var regula = (await reguly.ForAsync(dzis, cancellationToken).ConfigureAwait(false)).Get(KsefRuleKeys.Fa);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        var tresc = await WczytajAsync(request.Tresc, regula.Value.MaksRozmiarZZalacznikiem, cancellationToken).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var (dokument, bledy) = sprawdzanie.Sprawdz(tresc.Value, regula.Value);
        if (dokument is null || !OdczytFa.CzyFaktura(dokument))
        {
            return Pole(Error.Validation("ksef.plik_nieczytelny", "To nie jest plik XML faktury z KSeF."), "plik");
        }

        var faktura = OdczytFa.Odczytaj(dokument, regula.Value);
        var dane = faktura.DoZakupu(null, numer, dzis);
        if (dane.IsFailure)
        {
            return Pole(dane.Error, "plik");
        }

        var uwagi = faktura.UwagiOdczytu.ToList();
        await SprawdzStronyAsync(faktura, numer, uwagi, cancellationToken).ConfigureAwait(false);
        var kontrahent = await KontrahentAsync(faktura.Sprzedawca?.Nip, cancellationToken).ConfigureAwait(false);
        return new ZakupZKsefDto(
            faktura.Struktura, faktura.CzyKorekta ? KorektaZakupuTypDokumentu.KodTypu : FakturaZakupuTypDokumentu.KodTypu,
            dane.Value with { KontrahentId = kontrahent?.Id.Value }, faktura.BruttoRazem,
            [.. uwagi.Select(u => new UwagaKsefDto(u.Kod, KsefSupport.Tekst(translator, $"ksef.odczyt.{u.Kod}", u.Argumenty)))],
            KsefSupport.Bledy(bledy, translator));
    }

    private static Error Pole(Error e, string pole) => Error.Validation(e.Code, e.Message, new Dictionary<string, string[]> { [pole] = [e.Message] });

    private static async Task<Result<byte[]>> WczytajAsync(Stream? strumien, int maks, CancellationToken ct)
    {
        using var bufor = new MemoryStream();
        if (strumien is not null)
        {
            var blok = new byte[81920];
            int n;
            while ((n = await strumien.ReadAsync(blok, ct).ConfigureAwait(false)) > 0)
            {
                if (bufor.Length + n > maks)
                {
                    return Error.Validation("ksef.plik_za_duzy", $"Plik przekracza maksymalny rozmiar {maks} bajtów.").WithArgs(("maks", maks));
                }

                bufor.Write(blok, 0, n);
            }
        }

        return bufor.Length == 0 ? Pole(Error.Validation("ksef.brak_pliku", "Wybierz plik XML faktury."), "plik") : bufor.ToArray();
    }

    /// <summary>Faktura wystawiona na inną firmę i numer KSeF innego sprzedawcy to najczęstsze pomyłki przy ręcznym wczytywaniu plików.</summary>
    private async Task SprawdzStronyAsync(FakturaZKsef f, string? numerKsef, List<UwagaOdczytuFa> uwagi, CancellationToken ct)
    {
        var firma = await firmy.GetAsync(ct).ConfigureAwait(false);
        if (firma?.Nip is { } nip && IdentyfikatorNip(f.Nabywca?.Nip) != nip)
        {
            uwagi.Insert(0, new("inny_nabywca", new Dictionary<string, object?> { ["nabywca"] = f.Nabywca?.Nazwa ?? "—", ["nip"] = f.Nabywca?.Nip ?? "—" }));
        }

        if (numerKsef is not null && IdentyfikatorNip(f.Sprzedawca?.Nip) != numerKsef[..10])
        {
            uwagi.Insert(0, new("numer_innego_sprzedawcy"));
        }
    }

    private async Task<Kontrahent?> KontrahentAsync(string? nip, CancellationToken ct) =>
        IdentyfikatorNip(nip) is { } n ? await kontrahenci.FindActiveByNipAsync(n, null, ct).ConfigureAwait(false) : null;

    private static string? IdentyfikatorNip(string? nip) => Nip.Create(nip) is { IsSuccess: true } n ? n.Value.Value : null;
}
