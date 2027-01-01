using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

public sealed record KontrahentRozrachunkuDto(Guid? Id, string? Nazwa, string? Nip);

public sealed record ZmianaRozrachunkuDto(Guid DokumentId, string Numer, DateOnly Data, decimal Kwota);

/// <summary>Zapłata przypisana do rozrachunku.</summary>
public sealed record ZaplataRozrachunkuDto(Guid PlatnoscId, DateOnly Data, string Kierunek, string Forma, string Zrodlo, decimal Kwota, string? Opis);

public sealed record RozrachunekDto(
    Guid Id, string Rodzaj, string Zrodlo, Guid? DokumentId, string Numer, KontrahentRozrachunkuDto Kontrahent, DateOnly DataDokumentu, DateOnly? Termin, string Waluta, decimal Kwota,
    decimal Rozliczono, decimal Saldo, string Status, bool Przeterminowany, int DniPoTerminie, DateOnly? DataRozliczenia, string? Uwagi, IReadOnlyList<ZmianaRozrachunkuDto> Zmiany)
{
    /// <summary>Tylko w szczegółach; na liście pusta.</summary>
    public IReadOnlyList<ZaplataRozrachunkuDto> Zaplaty { get; init; } = [];

    internal static RozrachunekDto Z(Rozrachunek r, DateOnly dzis, IReadOnlyList<Platnosc>? platnosci = null) => new(
        r.Id.Value, r.Rodzaj.ToString(), r.Zrodlo.ToString(), r.DokumentId, r.Numer, new KontrahentRozrachunkuDto(r.KontrahentId, r.KontrahentNazwa, r.KontrahentNip), r.DataDokumentu,
        r.Termin, r.Waluta, r.Kwota, r.Rozliczono, r.Saldo, r.Status.ToString(), r.Przeterminowany(dzis), r.Przeterminowany(dzis) ? dzis.DayNumber - r.Termin!.Value.DayNumber : 0,
        r.DataRozliczenia, r.Uwagi, [.. r.Zmiany.Select(z => new ZmianaRozrachunkuDto(z.DokumentId, z.Numer, z.Data, z.Kwota))])
    {
        Zaplaty =
        [
            .. (platnosci ?? []).OrderBy(p => p.Data).ThenBy(p => p.UtworzonoO).Select(p => new ZaplataRozrachunkuDto(
                p.Id.Value, p.Data, p.Kierunek.ToString(), p.Forma, p.Zrodlo.ToString(), p.Alokacje.Where(a => a.RozrachunekId == r.Id).Sum(a => a.Kwota), p.Opis)),
        ],
    };
}

/// <summary>Suma otwartych rozrachunków w jednej walucie.</summary>
public sealed record SaldoDto(string Waluta, decimal Naleznosci, decimal NaleznosciPrzeterminowane, decimal Zobowiazania, decimal ZobowiazaniaPrzeterminowane, decimal Bilans);

public sealed record KryteriaRozrachunkow(
    string? Fraza, RodzajRozrachunku? Rodzaj, bool? Otwarte, DateOnly? PrzeterminowaneNa, Guid? KontrahentId, Guid? DokumentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

public sealed record KryteriaPlatnosci(
    string? Fraza, KierunekPlatnosci? Kierunek, bool? Nierozliczone, DateOnly? Od, DateOnly? Do, Guid? KontrahentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

public interface IRozrachunkiRepository
{
    void Add(Rozrachunek rozrachunek);

    void Add(Platnosc platnosc);

    Task<Rozrachunek?> RozrachunekAsync(RozrachunekId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Rozrachunek>> RozrachunkiAsync(IReadOnlyCollection<RozrachunekId> ids, CancellationToken cancellationToken);

    /// <summary>Rozrachunek, który powstał z dokumentu.</summary>
    Task<Rozrachunek?> DokumentuAsync(Guid dokumentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Rozrachunek>> SzukajAsync(KryteriaRozrachunkow kryteria, CancellationToken cancellationToken);

    /// <summary>Rozrachunki z niezerowym saldem (śledzone), od najstarszego terminu.</summary>
    Task<IReadOnlyList<Rozrachunek>> OtwarteAsync(Guid? kontrahentId, CancellationToken cancellationToken);

    /// <summary>Rozrachunki z niezerowym saldem na koniec podanego dnia, od najstarszego terminu.</summary>
    Task<IReadOnlyList<(Rozrachunek Rozrachunek, decimal Saldo)>> OtwarteNaDzienAsync(RodzajRozrachunku rodzaj, DateOnly dzien, CancellationToken cancellationToken);

    Task<Platnosc?> PlatnoscAsync(PlatnoscId id, CancellationToken cancellationToken);

    /// <summary>Płatności przypisane do rozrachunku.</summary>
    Task<IReadOnlyList<Platnosc>> PlatnosciRozrachunkuAsync(RozrachunekId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Platnosc>> KompensataAsync(Guid kompensataId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Platnosc>> SzukajAsync(KryteriaPlatnosci kryteria, CancellationToken cancellationToken);

    /// <summary>Identyfikatory dokumentów z zakresu dat, które nie mają rozrachunku: najpierw pierwotne, potem korekty.</summary>
    Task<(IReadOnlyList<Faktura> Faktury, IReadOnlyList<DokumentZakupu> Zakupy)> BezRozrachunkuAsync(DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken);
}

public static class RozrachunkiSupport
{
    public const string TypZasobu = "rozrachunek";
    public const string TypPlatnosci = "platnosc";
    public static readonly Error NieIstnieje = Error.NotFound("rozrachunek.nie_istnieje", "Rozrachunek nie istnieje.");
    public static readonly Error PlatnoscNieIstnieje = Error.NotFound("platnosc.nie_istnieje", "Płatność nie istnieje.");

    /// <summary>Wspólny kursor list: pole sortowania i przesunięcie.</summary>
    internal static Result<(SortField Pole, int Przesuniecie, PageRequest Strona)> Strona(
        ICursorCodec cursors, string? sort, IReadOnlySet<string> dozwolone, SortField domyslne, int? limit, string? kursor)
    {
        var s = SortSpec.Parse(sort, dozwolone, domyslne);
        if (s.IsFailure)
        {
            return s.Error;
        }

        var pole = s.Value.Fields[0];
        var strona = new PageRequest(limit, kursor);
        var przesuniecie = 0;
        if (strona.Cursor is not null)
        {
            var parts = cursors.Decode(strona.Cursor)?.Split('|', 2);
            if (parts is not { Length: 2 } || parts[0] != $"{pole.Name}:{pole.Descending}" || !int.TryParse(parts[1], out przesuniecie) || przesuniecie < 0)
            {
                return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
            }
        }

        return (pole, przesuniecie, strona);
    }

    internal static CursorPage<TDto> StronaWynikow<T, TDto>(IReadOnlyList<T> wiersze, ICursorCodec cursors, (SortField Pole, int Przesuniecie, PageRequest Strona) s, Func<T, TDto> mapuj) =>
        new([.. wiersze.Take(s.Strona.Limit).Select(mapuj)],
            wiersze.Count > s.Strona.Limit ? cursors.Encode($"{s.Pole.Name}:{s.Pole.Descending}|{s.Przesuniecie + s.Strona.Limit}") : null);
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record SzukajRozrachunkow(
    string? Fraza, string? Rodzaj, bool? Otwarte, bool? Przeterminowane, Guid? KontrahentId, Guid? DokumentId, string? Sort, int? Limit, string? Kursor)
    : IQuery<CursorPage<RozrachunekDto>>, ITenantScoped;

public sealed class SzukajRozrachunkowValidator : AbstractValidator<SzukajRozrachunkow>
{
    public SzukajRozrachunkowValidator()
    {
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Rodzaj).Must(s => Enum.TryParse<RodzajRozrachunku>(s, true, out _)).When(x => !string.IsNullOrEmpty(x.Rodzaj)).WithMessage("Rodzaj: Naleznosc lub Zobowiazanie.");
    }
}

internal sealed class SzukajRozrachunkowHandler(IRozrachunkiRepository rozrachunki, ICursorCodec cursors, IBusinessCalendar kalendarz)
    : IRequestHandler<SzukajRozrachunkow, Result<CursorPage<RozrachunekDto>>>
{
    private static readonly IReadOnlySet<string> Dozwolone = new HashSet<string>(["termin", "dataDokumentu", "numer", "saldo"], StringComparer.Ordinal);

    public async Task<Result<CursorPage<RozrachunekDto>>> Handle(SzukajRozrachunkow request, CancellationToken cancellationToken)
    {
        var strona = RozrachunkiSupport.Strona(cursors, request.Sort, Dozwolone, new SortField("termin", false), request.Limit, request.Kursor);
        if (strona.IsFailure)
        {
            return strona.Error;
        }

        var dzis = kalendarz.Today();
        var (pole, przesuniecie, s) = strona.Value;
        var wiersze = await rozrachunki.SzukajAsync(
            new KryteriaRozrachunkow(
                request.Fraza?.Trim(), Enum.TryParse<RodzajRozrachunku>(request.Rodzaj, true, out var r) ? r : null, request.Otwarte, request.Przeterminowane == true ? dzis : null,
                request.KontrahentId, request.DokumentId, pole.Name, pole.Descending, przesuniecie, s.Limit),
            cancellationToken).ConfigureAwait(false);
        return RozrachunkiSupport.StronaWynikow(wiersze, cursors, strona.Value, x => RozrachunekDto.Z(x, dzis));
    }
}

[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record PobierzRozrachunek(Guid Id) : IQuery<RozrachunekDto>, ITenantScoped;

internal sealed class PobierzRozrachunekHandler(IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz) : IRequestHandler<PobierzRozrachunek, Result<RozrachunekDto>>
{
    public async Task<Result<RozrachunekDto>> Handle(PobierzRozrachunek request, CancellationToken cancellationToken) =>
        await rozrachunki.RozrachunekAsync(new RozrachunekId(request.Id), cancellationToken).ConfigureAwait(false) is { } r
            ? RozrachunekDto.Z(r, kalendarz.Today(), await rozrachunki.PlatnosciRozrachunkuAsync(r.Id, cancellationToken).ConfigureAwait(false))
            : RozrachunkiSupport.NieIstnieje;
}

/// <summary>Salda otwartych rozrachunków wg walut — całej firmy albo jednego kontrahenta.</summary>
[RequiresPermission("rozrachunki.odczyt")]
[AllowApiKey]
public sealed record SaldaRozrachunkow(Guid? KontrahentId) : IQuery<IReadOnlyList<SaldoDto>>, ITenantScoped;

internal sealed class SaldaRozrachunkowHandler(IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz) : IRequestHandler<SaldaRozrachunkow, Result<IReadOnlyList<SaldoDto>>>
{
    public async Task<Result<IReadOnlyList<SaldoDto>>> Handle(SaldaRozrachunkow request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var otwarte = await rozrachunki.OtwarteAsync(request.KontrahentId, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<SaldoDto>>.Success(
        [
            .. otwarte.GroupBy(r => r.Waluta).OrderBy(g => g.Key != Faktura.WalutaKrajowa).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g =>
            {
                decimal Suma(RodzajRozrachunku rodzaj, bool tylkoPoTerminie) => g.Where(r => r.Rodzaj == rodzaj && (!tylkoPoTerminie || r.Przeterminowany(dzis))).Sum(r => r.Saldo);
                var (naleznosci, zobowiazania) = (Suma(RodzajRozrachunku.Naleznosc, false), Suma(RodzajRozrachunku.Zobowiazanie, false));
                return new SaldoDto(
                    g.Key, naleznosci, Suma(RodzajRozrachunku.Naleznosc, true), zobowiazania, Suma(RodzajRozrachunku.Zobowiazanie, true), naleznosci - zobowiazania);
            }),
        ]);
    }
}

/// <summary>Rozrachunek spoza dokumentów programu, np. stan otwarcia.</summary>
public sealed record RozrachunekDane(
    string? Rodzaj, string? Numer, Guid? KontrahentId, string? KontrahentNazwa, DateOnly? DataDokumentu, DateOnly? Termin, string? Waluta, decimal? Kwota, string? Uwagi);

[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record DodajRozrachunek(RozrachunekDane Dane) : ICommand<RozrachunekDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class DodajRozrachunekValidator : AbstractValidator<DodajRozrachunek>
{
    public DodajRozrachunekValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Rodzaj).Must(s => Enum.TryParse<RodzajRozrachunku>(s, true, out _)).OverridePropertyName("rodzaj").WithMessage("Rodzaj: Naleznosc lub Zobowiazanie.");
            RuleFor(x => x.Dane.Numer).NotEmpty().MaximumLength(Rozrachunek.MaksymalnaDlugoscNumeru).OverridePropertyName("numer");
            RuleFor(x => x.Dane.DataDokumentu).NotNull().OverridePropertyName("dataDokumentu");
            RuleFor(x => x.Dane.Kwota).NotNull().OverridePropertyName("kwota");
            RuleFor(x => x.Dane.Waluta).Matches("^[A-Za-z]{3}$").When(x => !string.IsNullOrEmpty(x.Dane.Waluta)).OverridePropertyName("waluta");
        });
    }
}

internal sealed class DodajRozrachunekHandler(
    IRozrachunkiRepository rozrachunki, IKontrahentRepository kontrahenci, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<DodajRozrachunek, Result<RozrachunekDto>>
{
    public async Task<Result<RozrachunekDto>> Handle(DodajRozrachunek request, CancellationToken cancellationToken)
    {
        var d = request.Dane;
        var kontrahent = await StronaPlatnosci.UstalAsync(kontrahenci, d.KontrahentId, d.KontrahentNazwa, cancellationToken).ConfigureAwait(false);
        if (kontrahent.IsFailure)
        {
            return kontrahent.Error;
        }

        var r = Rozrachunek.Utworz(
            new RozrachunekId(ids.NewId()), tenant.Current!.Value,
            new DaneRozrachunku(
                Enum.Parse<RodzajRozrachunku>(d.Rodzaj!, true), ZrodloRozrachunku.Reczny, null, d.Numer!, d.KontrahentId, kontrahent.Value.Nazwa, kontrahent.Value.Nip, d.DataDokumentu!.Value,
                d.Termin, string.IsNullOrEmpty(d.Waluta) ? Faktura.WalutaKrajowa : d.Waluta, d.Kwota!.Value, d.Uwagi),
            time.GetUtcNow());
        if (r.IsFailure)
        {
            return r.Error;
        }

        rozrachunki.Add(r.Value);
        return RozrachunekDto.Z(r.Value, kalendarz.Today());
    }
}

internal static class StronaPlatnosci
{
    /// <summary>Nazwa i NIP z kartoteki, a bez kontrahenta — wpisana nazwa.</summary>
    public static async Task<Result<(string? Nazwa, string? Nip)>> UstalAsync(IKontrahentRepository kontrahenci, Guid? id, string? nazwa, CancellationToken ct)
    {
        if (id is not { } kontrahentId)
        {
            return (nazwa, (string?)null);
        }

        return await kontrahenci.GetAsync(new KontrahentId(kontrahentId), ct).ConfigureAwait(false) is { } k
            ? (k.Nazwa, k.RodzajIdentyfikatora == RodzajIdentyfikatora.Nip ? k.Identyfikator : null)
            : Error.Validation("rozrachunek.kontrahent", "Kontrahent nie istnieje.", new Dictionary<string, string[]> { ["kontrahentId"] = ["Kontrahent nie istnieje."] });
    }
}

/// <summary>Anuluje rozrachunek wpisany ręcznie; rozrachunek z dokumentu zmienia tylko dokument.</summary>
[RequiresPermission("platnosci.edycja")]
[AllowApiKey]
public sealed record AnulujRozrachunek(Guid Id) : ICommand<RozrachunekDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RozrachunkiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AnulujRozrachunekHandler(IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz) : IRequestHandler<AnulujRozrachunek, Result<RozrachunekDto>>
{
    public async Task<Result<RozrachunekDto>> Handle(AnulujRozrachunek request, CancellationToken cancellationToken)
    {
        if (await rozrachunki.RozrachunekAsync(new RozrachunekId(request.Id), cancellationToken).ConfigureAwait(false) is not { } r)
        {
            return RozrachunkiSupport.NieIstnieje;
        }

        if (r.Zrodlo != ZrodloRozrachunku.Reczny)
        {
            return Error.BusinessRule("rozrachunek.z_dokumentu", "Rozrachunek pochodzi z dokumentu — skoryguj albo anuluj dokument.");
        }

        if (r.Rozliczono != 0m)
        {
            return Error.BusinessRule("rozrachunek.ma_zaplaty", "Najpierw cofnij przypisane płatności.");
        }

        r.Anuluj(kalendarz.Today());
        return RozrachunekDto.Z(r, kalendarz.Today());
    }
}
