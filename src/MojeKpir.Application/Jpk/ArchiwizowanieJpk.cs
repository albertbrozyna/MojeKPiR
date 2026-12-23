using FluentValidation;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Jpk;

/// <summary>Walidacja XSD i zapis wygenerowanego pliku w archiwum — wspólne dla rodzin JPK. Plik niezgodny ze schematem nie jest zapisywany.</summary>
public sealed class ArchiwizowanieJpk(IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ITenantContext tenant, IIdGenerator ids, ITranslator translator, TimeProvider time)
{
    private const int MaksymalnaLiczbaBledowWOdpowiedzi = 20;

    /// <summary>Zapisuje plik; niewysłane pliki za ten sam okres i cel zostają zastąpione.</summary>
    public async Task<Result<WynikGenerowaniaJpkDto>> ZapiszAsync(
        IJpkGenerator generator, ZadanieJpk zadanie, WynikGeneracjiJpk wynik, string kodBleduSchematu, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(zadanie);
        ArgumentNullException.ThrowIfNull(wynik);
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var bledy = walidator.Waliduj(generator.KodSchematu, wynik.Tresc);
        if (bledy.Count > 0)
        {
            return Error.Validation(
                kodBleduSchematu, $"Wygenerowany plik jest niezgodny ze schematem {wynik.KodSystemowy} — nic nie zapisano.",
                new Dictionary<string, string[]> { ["xsd"] = [.. bledy.Take(MaksymalnaLiczbaBledowWOdpowiedzi).Select(Opisz)] });
        }

        var ostrzezenia = wynik.Ostrzezenia.Select(o => o.Argumenty is null ? translator.T(o.Kod) : translator.T(o.Kod, o.Argumenty)).ToList();
        var teraz = time.GetUtcNow();
        var utworzony = PlikJpk.Utworz(
            new PlikJpkId(ids.NewId()), tenantId,
            new DanePlikuJpk(
                generator.Rodzaj, wynik.KodSystemowy, zadanie.CelZlozenia, zadanie.DataOd, zadanie.DataDo, wynik.Tresc, PlikJpk.PoliczSha256(wynik.Tresc), wynik.LiczbaWierszy,
                wynik.SumaPrzychodow, ostrzezenia),
            teraz);
        if (utworzony.IsFailure)
        {
            return utworzony.Error;
        }

        foreach (var stary in await pliki.NiewyslaneAsync(generator.Rodzaj, zadanie.DataOd, zadanie.DataDo, zadanie.CelZlozenia, cancellationToken).ConfigureAwait(false))
        {
            var zastapiony = stary.Zastap(teraz);
            if (zastapiony.IsFailure)
            {
                return zastapiony.Error;
            }
        }

        pliki.Add(utworzony.Value);
        return new WynikGenerowaniaJpkDto(PlikJpkDto.Z(utworzony.Value), ostrzezenia);
    }

    private static string Opisz(BladSchematuJpk b) => (b.Wiersz is { } lp ? $"wiersz {lp}: " : $"linia {b.Linia}: ") + b.Komunikat;
}

/// <summary>Dane podatnika do nagłówka JPK: pole ze zlecenia ma pierwszeństwo, brakujące uzupełnia profil firmy (kod urzędu na wskazany dzień, ADR-071).</summary>
public sealed class DanePodatnikaJpk(IDanePodatnikaQueries profil)
{
    public async Task<Result<PodatnikJpk>> PodatnikAsync(PodatnikJpkDto? z, bool kasowyPit, DateOnly dzien, CancellationToken cancellationToken)
    {
        static string? Tekst(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var imie = Tekst(z?.ImiePierwsze);
        var nazwisko = Tekst(z?.Nazwisko);
        var data = z?.DataUrodzenia;
        var kod = Tekst(z?.KodUrzedu);
        if (imie is null || nazwisko is null || data is null || kod is null)
        {
            var p = await profil.NaDzienAsync(dzien, cancellationToken).ConfigureAwait(false);
            imie ??= p?.ImiePierwsze;
            nazwisko ??= p?.Nazwisko;
            data ??= p?.DataUrodzenia;
            kod ??= p?.KodUrzedu;
        }

        var brak = new Dictionary<string, string[]>();
        void Wymagane(object? wartosc, string pole)
        {
            if (wartosc is null)
            {
                brak[pole] = ["Uzupełnij dane podatnika w profilu firmy albo podaj je w zleceniu."];
            }
        }

        Wymagane(imie, "podatnik.imiePierwsze");
        Wymagane(nazwisko, "podatnik.nazwisko");
        Wymagane(data, "podatnik.dataUrodzenia");
        Wymagane(kod, "podatnik.kodUrzedu");
        return brak.Count > 0
            ? Error.Validation("kpir.jpk_podatnik_brak", "Brak danych podatnika do nagłówka JPK — uzupełnij profil firmy (dane podatnika) albo podaj je w zleceniu.", brak)
            : new PodatnikJpk(imie!, nazwisko!, data!.Value, kod!, kasowyPit);
    }
}

public sealed class PodatnikJpkDtoValidator : AbstractValidator<PodatnikJpkDto>
{
    public PodatnikJpkDtoValidator()
    {
        RuleFor(x => x.ImiePierwsze).MaximumLength(DaneOsobowePodatnika.MaksymalnaDlugoscImienia).WithErrorCode("kpir.jpk_podatnik");
        RuleFor(x => x.Nazwisko).MaximumLength(DaneOsobowePodatnika.MaksymalnaDlugoscNazwiska).WithErrorCode("kpir.jpk_podatnik");
        RuleFor(x => x.DataUrodzenia).Must(d => d is null || (d.Value.Year >= 1900 && d.Value.Year <= 2050)).WithErrorCode("kpir.jpk_podatnik");
        RuleFor(x => x.KodUrzedu).Must(k => string.IsNullOrWhiteSpace(k) || DanePodatnika.PoprawnyKodUrzedu(k.Trim()))
            .WithErrorCode("kpir.jpk_podatnik").WithMessage("Kod urzędu skarbowego: cztery cyfry.");
    }
}

/// <summary>Dane kontaktowe z profilu firmy w granicach typów schematów MF; wartość niezgodna jest pomijana.</summary>
internal static class KontaktJpk
{
    public static string? Email(string? email)
    {
        var e = email?.Trim();
        var malpa = e?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        return e is { Length: >= 3 and <= 255 } && malpa > 0 && malpa < e.Length - 1 ? e : null;
    }

    public static string? Telefon(string? telefon) => telefon?.Trim() is { Length: > 0 and <= 16 } t && !t.Any(char.IsControl) ? t : null;
}
