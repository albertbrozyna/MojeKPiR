using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>
/// Dane podatnika do nagłówka JPK — opcjonalne (ADR-071): pole podane (niepuste) ma pierwszeństwo, brakujące uzupełnia profil firmy
/// (<c>firma/podatnik</c>; kod urzędu obowiązujący w ostatnim dniu okresu), a <c>KasowyPit</c> = <c>null</c> — znacznik metody kasowej z ewidencji za rok okresu.
/// </summary>
public sealed record PodatnikJpkDto(
    [property: Domain.SharedKernel.Primitives.Wrazliwe] string? ImiePierwsze,
    [property: Domain.SharedKernel.Primitives.Wrazliwe] string? Nazwisko,
    [property: Domain.SharedKernel.Primitives.Wrazliwe] DateOnly? DataUrodzenia,
    string? KodUrzedu,
    bool? KasowyPit);

/// <summary>
/// Zlecenie JPK_PKPIR: cel 1/2 (roczny: złożenie/korekta) wymaga <c>rok</c>; cel 0 (na żądanie) — <c>rok</c> albo <c>dataOd</c> i <c>dataDo</c> w obrębie jednego roku.
/// </summary>
public sealed record GenerujJpkPkpirDto(byte CelZlozenia, int? Rok, DateOnly? DataOd, DateOnly? DataDo, PodatnikJpkDto? Podatnik, decimal? WynagrodzeniaWNaturze);

/// <summary>Generuje, waliduje XSD i archiwizuje plik JPK_PKPIR (niezgodny ze schematem nie jest zapisywany); poprzednie niewysłane pliki za ten okres i cel są zastępowane.</summary>
[RequiresPermission("jpk.generuj")]
public sealed record GenerujJpkPkpir(GenerujJpkPkpirDto Dane) : ICommand<WynikGenerowaniaJpkDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class GenerujJpkPkpirValidator : AbstractValidator<GenerujJpkPkpir>
{
    public GenerujJpkPkpirValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new GenerujJpkPkpirDtoValidator());
    }
}

public sealed class GenerujJpkPkpirDtoValidator : AbstractValidator<GenerujJpkPkpirDto>
{
    public GenerujJpkPkpirDtoValidator()
    {
        RuleFor(x => x.CelZlozenia).Must(CelZlozeniaJpk.Poprawny).WithErrorCode("kpir.jpk_cel").WithMessage("Cel złożenia: 0 (na żądanie), 1 (złożenie) lub 2 (korekta).");
        RuleFor(x => x).Must(MaPoprawnyOkres).WithName("okres").WithErrorCode("kpir.jpk_okres")
            .WithMessage("Podaj rok (roczny JPK: cel 1 lub 2) albo rok lub daty od–do w obrębie jednego roku (cel 0).");
        RuleFor(x => x.WynagrodzeniaWNaturze).Must(k => k is null || (k >= 0 && k <= Domain.Kpir.WpisKpir.MaksymalnaKwota && decimal.Round(k.Value, 2) == k))
            .WithErrorCode("kpir.kwota").WithMessage("Kwota nieujemna z dokładnością do groszy.");
        When(x => x.Podatnik is not null, () =>
        {
            RuleFor(x => x.Podatnik!.ImiePierwsze).MaximumLength(Domain.Firmy.DaneOsobowePodatnika.MaksymalnaDlugoscImienia).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.Nazwisko).MaximumLength(Domain.Firmy.DaneOsobowePodatnika.MaksymalnaDlugoscNazwiska).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.DataUrodzenia).Must(d => d is null || (d.Value.Year >= 1900 && d.Value.Year <= 2050)).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.KodUrzedu).Must(k => string.IsNullOrWhiteSpace(k) || Domain.Firmy.DanePodatnika.PoprawnyKodUrzedu(k.Trim()))
                .WithErrorCode("kpir.jpk_podatnik").WithMessage("Kod urzędu skarbowego: cztery cyfry.");
        });
    }

    private static bool MaPoprawnyOkres(GenerujJpkPkpirDto d)
    {
        if (d.CelZlozenia != CelZlozeniaJpk.NaZadanie)
        {
            return d.Rok is >= 2000 and <= 2200 && d.DataOd is null && d.DataDo is null;
        }

        if (d.DataOd is null && d.DataDo is null)
        {
            return d.Rok is >= 2000 and <= 2200;
        }

        return d.Rok is null && d.DataOd is { } od && d.DataDo is { } @do && od <= @do && od.Year == @do.Year && od.Year is >= 2000 and <= 2200;
    }
}

internal sealed class GenerujJpkPkpirHandler(
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ITenantContext tenant, IIdGenerator ids, ITranslator translator, TimeProvider time,
    Firmy.IDanePodatnikaQueries profil, IMetodaKasowaRepository metodyKasowe)
    : IRequestHandler<GenerujJpkPkpir, Result<WynikGenerowaniaJpkDto>>
{
    private const int MaksymalnaLiczbaBledowWOdpowiedzi = 20;

    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkPkpir request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var dane = request.Dane;
        var generator = generatory.FirstOrDefault(g => g.Rodzaj == PkpirJpkGenerator.KodRodzaju);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", PkpirJpkGenerator.KodRodzaju));
        }

        var (od, @do) = dane.DataOd is { } o && dane.DataDo is { } d ? (o, d) : (new DateOnly(dane.Rok!.Value, 1, 1), new DateOnly(dane.Rok.Value, 12, 31));
        var kontrola = await KontrolaZlozeniaAsync(dane.CelZlozenia, od.Year, cancellationToken).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var podatnik = await PodatnikAsync(dane.Podatnik, od, @do, cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var wynik = await generator.GenerujAsync(
            new ZadanieJpk(od, @do, dane.CelZlozenia, podatnik.Value, dane.WynagrodzeniaWNaturze ?? 0m), cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var bledy = walidator.Waliduj(generator.KodSchematu, wynik.Value.Tresc);
        if (bledy.Count > 0)
        {
            return Error.Validation(
                "kpir.jpk_niezgodny_z_xsd", "Wygenerowany plik jest niezgodny ze schematem JPK_PKPIR — nic nie zapisano.",
                new Dictionary<string, string[]> { ["xsd"] = [.. bledy.Take(MaksymalnaLiczbaBledowWOdpowiedzi).Select(Opisz)] });
        }

        var ostrzezenia = wynik.Value.Ostrzezenia.Select(o => o.Argumenty is null ? translator.T(o.Kod) : translator.T(o.Kod, o.Argumenty)).ToList();
        var teraz = time.GetUtcNow();
        var utworzony = PlikJpk.Utworz(
            new PlikJpkId(ids.NewId()), tenantId,
            new DanePlikuJpk(
                generator.Rodzaj, wynik.Value.KodSystemowy, dane.CelZlozenia, od, @do, wynik.Value.Tresc, PlikJpk.PoliczSha256(wynik.Value.Tresc), wynik.Value.LiczbaWierszy,
                wynik.Value.SumaPrzychodow, ostrzezenia),
            teraz);
        if (utworzony.IsFailure)
        {
            return utworzony.Error;
        }

        foreach (var stary in await pliki.NiewyslaneAsync(generator.Rodzaj, od, @do, dane.CelZlozenia, cancellationToken).ConfigureAwait(false))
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

    /// <summary>
    /// Łączy dane ze zlecenia (pierwszeństwo, pole po polu) z profilem firmy (kod urzędu na ostatni dzień okresu); <c>KasowyPit</c> bez wartości
    /// w zleceniu — z ewidencji metody kasowej za rok okresu. Brak pola w obu źródłach → błąd walidacji <c>kpir.jpk_podatnik_brak</c>.
    /// </summary>
    private async Task<Result<PodatnikJpk>> PodatnikAsync(PodatnikJpkDto? z, DateOnly od, DateOnly @do, CancellationToken ct)
    {
        static string? Tekst(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var imie = Tekst(z?.ImiePierwsze);
        var nazwisko = Tekst(z?.Nazwisko);
        var data = z?.DataUrodzenia;
        var kod = Tekst(z?.KodUrzedu);
        if (imie is null || nazwisko is null || data is null || kod is null)
        {
            var p = await profil.NaDzienAsync(@do, ct).ConfigureAwait(false);
            imie ??= p?.ImiePierwsze;
            nazwisko ??= p?.Nazwisko;
            data ??= p?.DataUrodzenia;
            kod ??= p?.KodUrzedu;
        }

        var brak = new Dictionary<string, string[]>();
        const string Komunikat = "Uzupełnij dane podatnika w profilu firmy albo podaj je w zleceniu.";
        if (imie is null)
        {
            brak["podatnik.imiePierwsze"] = [Komunikat];
        }

        if (nazwisko is null)
        {
            brak["podatnik.nazwisko"] = [Komunikat];
        }

        if (data is null)
        {
            brak["podatnik.dataUrodzenia"] = [Komunikat];
        }

        if (kod is null)
        {
            brak["podatnik.kodUrzedu"] = [Komunikat];
        }

        if (brak.Count > 0)
        {
            return Error.Validation("kpir.jpk_podatnik_brak", "Brak danych podatnika do nagłówka JPK — uzupełnij profil firmy (dane podatnika) albo podaj je w zleceniu.", brak);
        }

        var kasowy = z?.KasowyPit ?? await metodyKasowe.GetAsync(od.Year, ct).ConfigureAwait(false) is not null;
        return new PodatnikJpk(imie!, nazwisko!, data!.Value, kod!, kasowy);
    }

    private static string Opisz(BladSchematuJpk b) =>
        (b.Wiersz is { } lp ? $"wiersz {lp}: " : $"linia {b.Linia}: ") + b.Komunikat;

    /// <summary>Pierwsze złożenie roku tylko raz; korekta wymaga wcześniejszego, wysłanego złożenia tego roku.</summary>
    private async Task<Result> KontrolaZlozeniaAsync(byte cel, int rok, CancellationToken ct)
    {
        if (cel == CelZlozeniaJpk.NaZadanie)
        {
            return Result.Success();
        }

        var wyslane = (await pliki.WyslaneAsync(PkpirJpkGenerator.KodRodzaju, rok, ct).ConfigureAwait(false))
            .Any(w => w.CelZlozenia != CelZlozeniaJpk.NaZadanie && w.DataOd == new DateOnly(rok, 1, 1) && w.DataDo == new DateOnly(rok, 12, 31));
        if (cel == CelZlozeniaJpk.Zlozenie && wyslane)
        {
            return Error.BusinessRule("kpir.jpk_juz_zlozony", $"JPK_PKPIR za rok {rok} został już oznaczony jako wysłany — użyj korekty (cel 2).").WithArgs(("rok", rok));
        }

        return cel == CelZlozeniaJpk.Korekta && !wyslane
            ? Error.BusinessRule("kpir.jpk_brak_zlozenia", $"Korekta wymaga wcześniej wysłanego JPK_PKPIR za rok {rok}.").WithArgs(("rok", rok))
            : Result.Success();
    }
}
