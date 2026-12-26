using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Wyciagi.Parsing;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Wyciagi;

// ---------- DTO ----------

public sealed record ImportWyciaguDto(
    Guid Id, Guid RachunekFirmyId, string Parser, string NazwaPliku, string Sha256, Guid? ZalacznikId, string Waluta, DateOnly OkresOd, DateOnly OkresDo,
    decimal? SaldoPoczatkowe, decimal? SaldoKoncowe, int LiczbaTransakcji, int LiczbaPominietychDuplikatow, bool OstrzezeniaPotwierdzone, DateTimeOffset ZaimportowanoO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "import-wyciagu";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ImportWyciaguDto Z(ImportWyciagu i) => new(
        i.Id.Value, i.RachunekFirmyId.Value, i.Parser, i.NazwaPliku, i.Sha256, i.ZalacznikId, i.Waluta, i.OkresOd, i.OkresDo, i.SaldoPoczatkowe, i.SaldoKoncowe,
        i.LiczbaTransakcji, i.LiczbaPominietychDuplikatow, i.OstrzezeniaPotwierdzone, i.ZaimportowanoO);
}

/// <summary>Wynik zatwierdzenia: import (nowy albo istniejący — ten sam plik na ten rachunek) i ostrzeżenia potwierdzone przy zatwierdzeniu.</summary>
public sealed record ZatwierdzonyImportDto(ImportWyciaguDto Import, bool Powtorzony, IReadOnlyList<string> Ostrzezenia, string? UwagaZalacznik) : IAuditSubject
{
    string IAuditSubject.ResourceType => "import-wyciagu";

    string IAuditSubject.ResourceId => Import.Id.ToString();
}

public sealed record TransakcjaBankowaDto(
    Guid Id, Guid ImportId, Guid RachunekFirmyId, int Lp, DateOnly DataKsiegowania, DateOnly? DataOperacji, decimal Kwota, string Waluta, string? KontrahentNazwa,
    string? KontrahentIbanMaskowany, string? Tytul, string? Referencja, decimal? SaldoPo, string Stan = "Nowa", string? PowodPominiecia = null)
{
    internal static TransakcjaBankowaDto Z(TransakcjaBankowa t) => new(
        t.Id.Value, t.ImportId.Value, t.RachunekFirmyId.Value, t.Lp, t.DataKsiegowania, t.DataOperacji, t.Kwota, t.Waluta, t.KontrahentNazwa, t.KontrahentIbanMaskowany,
        t.Tytul, t.Referencja, t.SaldoPo, t.Stan.ToString(), t.PowodPominiecia);
}

public sealed record PodgladTransakcjiDto(
    int Lp, DateOnly DataKsiegowania, DateOnly? DataOperacji, decimal Kwota, string Waluta, string? KontrahentNazwa, string? KontrahentIbanMaskowany, string? Tytul, string? Referencja,
    decimal? SaldoPo, bool Duplikat);

public sealed record PodgladImportuDto(
    string Parser, string Waluta, DateOnly OkresOd, DateOnly OkresDo, decimal? SaldoPoczatkowe, decimal? SaldoKoncowe, int LiczbaTransakcji, int LiczbaNowych, int LiczbaDuplikatow,
    decimal SumaUznan, decimal SumaObciazen, Guid? IstniejacyImportId, IReadOnlyList<string> Ostrzezenia, IReadOnlyList<PodgladTransakcjiDto> Transakcje, bool Obcieto);

public sealed record ParserWyciaguDto(string Kod, string Nazwa, bool WymagaProfilu);

public sealed record ProfilCsvDto(Guid Id, string Nazwa, MapowanieCsv Mapowanie, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-csv";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static ProfilCsvDto Z(ProfilCsv p) => new(p.Id.Value, p.Nazwa, p.Mapowanie, p.UtworzonoO);
}

public sealed record ProfilCsvDane(string Nazwa, MapowanieCsv Mapowanie);

// ---------- Podgląd i zatwierdzenie ----------

/// <summary>Plik do analizy: parser jawny (<c>mt940</c>, <c>camt053</c>, <c>csv</c>…) albo autodetekcja; dla CSV profil zapisany lub jednorazowe mapowanie.</summary>
public sealed record DaneWyciagu(Guid RachunekFirmyId, string? Parser, Guid? ProfilId, string? NazwaPliku, Stream? Tresc, bool PotwierdzOstrzezenia = false);

public sealed class DaneWyciaguValidator : AbstractValidator<DaneWyciagu>
{
    public DaneWyciaguValidator()
    {
        RuleFor(x => x.RachunekFirmyId).NotEmpty();
        RuleFor(x => x.Parser).MaximumLength(ReguliWyciagow.MaksParser);
        RuleFor(x => x.NazwaPliku).MaximumLength(1000);
        RuleFor(x => x.Tresc).NotNull().WithMessage("Brak pliku w żądaniu.");
    }
}

internal sealed class WyciagiAnalizaKontekst(IRachunekFirmyRepository rachunki, IProfilCsvRepository profile, AnalizatorWyciagow analizator, IOptions<WyciagiOptions> options)
{
    public async Task<Result<(RachunekFirmy Rachunek, AnalizaWyciagu Analiza, byte[] Tresc)>> AnalizujAsync(DaneWyciagu d, CancellationToken cancellationToken)
    {
        var rachunek = await rachunki.GetAsync(new RachunekFirmyId(d.RachunekFirmyId), cancellationToken).ConfigureAwait(false);
        if (rachunek is null)
        {
            return WyciagiSupport.RachunekNieIstnieje;
        }

        MapowanieCsv? mapowanie = null;
        if (d.ProfilId is { } profilId)
        {
            var profil = await profile.GetAsync(new ProfilCsvId(profilId), cancellationToken).ConfigureAwait(false);
            if (profil is null)
            {
                return WyciagiSupport.ProfilNieIstnieje;
            }

            mapowanie = profil.Mapowanie;
        }

        var tresc = await WyciagiSupport.CzytajAsync(d.Tresc, options.Value.MaksRozmiarBajtow, cancellationToken).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var parser = d.Parser;
        if (string.IsNullOrWhiteSpace(parser) && mapowanie is not null)
        {
            parser = "csv";
        }

        var analiza = await analizator.AnalizujAsync(rachunek, tresc.Value, parser, mapowanie, cancellationToken).ConfigureAwait(false);
        return analiza.IsFailure ? analiza.Error : (rachunek, analiza.Value, tresc.Value);
    }
}

/// <summary>Podgląd importu: parsuje i sprawdza plik (duplikaty, salda), niczego nie zapisuje. Wymaga uprawnienia importu, bo przetwarza przesłany plik.</summary>
[RequiresPermission("wyciagi.import")]
[AllowApiKey]
public sealed record PodgladImportuWyciagu(DaneWyciagu Dane) : IQuery<PodgladImportuDto>, ITenantScoped;

public sealed class PodgladImportuWyciaguValidator : AbstractValidator<PodgladImportuWyciagu>
{
    public PodgladImportuWyciaguValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneWyciaguValidator());
}

internal sealed class PodgladImportuWyciaguHandler(WyciagiAnalizaKontekst kontekst)
    : IRequestHandler<PodgladImportuWyciagu, Result<PodgladImportuDto>>
{
    private const int MaksWierszyPodgladu = 200;

    public async Task<Result<PodgladImportuDto>> Handle(PodgladImportuWyciagu request, CancellationToken cancellationToken)
    {
        var wynik = await kontekst.AnalizujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var a = wynik.Value.Analiza;
        var nowe = a.Wiersze.Count(w => !w.Duplikat);
        var wiersze = a.Wiersze.Take(MaksWierszyPodgladu).Select(w => new PodgladTransakcjiDto(
            w.Lp, w.Transakcja.DataKsiegowania, w.Transakcja.DataOperacji, w.Transakcja.Kwota, w.Waluta, w.Transakcja.KontrahentNazwa,
            w.IbanZnormalizowany is null ? null : ParserSupport.Maskuj(w.IbanZnormalizowany), w.Transakcja.Tytul, w.Transakcja.Referencja, w.Transakcja.SaldoPo, w.Duplikat)).ToList();
        return new PodgladImportuDto(
            a.ParserKod, a.Waluta, a.OkresOd, a.OkresDo, a.SaldoPoczatkowe, a.SaldoKoncowe, a.Wiersze.Count, nowe, a.Wiersze.Count - nowe,
            a.Wiersze.Where(w => w.Transakcja.Kwota > 0).Sum(w => w.Transakcja.Kwota), a.Wiersze.Where(w => w.Transakcja.Kwota < 0).Sum(w => w.Transakcja.Kwota),
            a.IstniejacyImport?.Id.Value, a.Ostrzezenia, wiersze, a.Wiersze.Count > MaksWierszyPodgladu);
    }
}

/// <summary>
/// Zatwierdzenie importu: ta sama analiza co podgląd, potem zapis importu i nowych transakcji (duplikaty pomijane). Ten sam plik na ten sam rachunek
/// jest przyjmowany raz (idempotencja po SHA-256) — kolejny upload zwraca istniejący import. Ostrzeżenia (salda) wymagają jawnego potwierdzenia.
/// </summary>
[RequiresPermission("wyciagi.import")]
[AllowApiKey]
public sealed record ZatwierdzImportWyciagu(DaneWyciagu Dane) : ICommand<ZatwierdzonyImportDto>, ITenantScoped;

public sealed class ZatwierdzImportWyciaguValidator : AbstractValidator<ZatwierdzImportWyciagu>
{
    public ZatwierdzImportWyciaguValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneWyciaguValidator());
}

internal sealed class ZatwierdzImportWyciaguHandler(
    WyciagiAnalizaKontekst kontekst, IImportWyciaguRepository importy, ITransakcjaBankowaRepository transakcje, IFieldEncryptor encryptor, IBlindIndexer indexer,
    ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, ZalacznikiContent tresci, IZalacznikRepository zalaczniki, ImportWyciaguWlascicielZalacznikow wlasciciel,
    RetencjaZalacznikow retencja)
    : IRequestHandler<ZatwierdzImportWyciagu, Result<ZatwierdzonyImportDto>>
{
    public async Task<Result<ZatwierdzonyImportDto>> Handle(ZatwierdzImportWyciagu request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wynik = await kontekst.AnalizujAsync(request.Dane, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var (rachunek, a, bajty) = wynik.Value;
        if (a.IstniejacyImport is { } istniejacy)
        {
            return new ZatwierdzonyImportDto(ImportWyciaguDto.Z(istniejacy), true, [], null);
        }

        if (a.Ostrzezenia.Count > 0 && !request.Dane.PotwierdzOstrzezenia)
        {
            return Error.BusinessRule("wyciagi.ostrzezenia", "Plik ma ostrzeżenia: " + string.Join(" ", a.Ostrzezenia) + " Zatwierdź ponownie z potwierdzeniem ostrzeżeń.");
        }

        var teraz = time.GetUtcNow();
        var importId = new ImportWyciaguId(ids.NewId());
        var nowe = a.Wiersze.Where(w => !w.Duplikat).ToList();
        var dane = new DaneImportuWyciagu(
            a.ParserKod, request.Dane.NazwaPliku ?? "wyciag", a.Sha256, a.Waluta, a.OkresOd, a.OkresDo, a.SaldoPoczatkowe, a.SaldoKoncowe, nowe.Count, a.Wiersze.Count - nowe.Count,
            a.Ostrzezenia.Count > 0);
        var import = ImportWyciagu.Utworz(importId, tenantId, rachunek.Id, dane, user.UserId?.Value, teraz);
        if (import.IsFailure)
        {
            return import.Error;
        }

        var wiersze = new List<TransakcjaBankowa>(nowe.Count);
        foreach (var w in nowe)
        {
            var id = new TransakcjaBankowaId(ids.NewId());
            string? zaszyfrowany = null, indeks = null, maska = null;
            if (w.IbanZnormalizowany is { } iban)
            {
                zaszyfrowany = await encryptor.EncryptAsync(iban, WyciagiSupport.Kontekst(tenantId, id.Value), cancellationToken).ConfigureAwait(false);
                indeks = await indexer.ComputeAsync(iban, WyciagiSupport.PurposeIbanIndeks, tenantId, cancellationToken).ConfigureAwait(false);
                maska = ParserSupport.Maskuj(iban);
            }

            var t = w.Transakcja;
            var transakcja = TransakcjaBankowa.Utworz(
                id, tenantId, importId, rachunek.Id,
                new DaneTransakcjiBankowej(t.DataKsiegowania, t.DataOperacji, t.Kwota, w.Waluta, t.KontrahentNazwa, zaszyfrowany, indeks, maska, t.Tytul, t.Referencja, t.SaldoPo, w.Hash, w.Lp));
            if (transakcja.IsFailure)
            {
                return transakcja.Error;
            }

            wiersze.Add(transakcja.Value);
        }

        string? uwaga = null;
        var zapisana = await tresci.ZapiszAsync(tenantId, new MemoryStream(bajty, false), wlasciciel, cancellationToken).ConfigureAwait(false);
        if (zapisana.IsSuccess)
        {
            var zalacznik = Zalacznik.Utworz(
                new ZalacznikId(ids.NewId()), new WersjaZalacznikaId(ids.NewId()), tenantId, WyciagiSupport.TypWlasciciela, importId.Value,
                ZalacznikiSupport.Dane(request.Dane.NazwaPliku, zapisana.Value), user.UserId?.Value, teraz);
            if (zalacznik.IsSuccess)
            {
                // Plik źródłowy wyciągu jest dokumentem księgowym: retencja liczy się od końca okresu wyciągu (polityka z konfiguracji).
                zalacznik.Value.OdswiezEtykiete(dane.NazwaPliku);
                zalacznik.Value.PodniesRetencje(retencja.Polityka?.KoniecRetencji(a.OkresDo));
                zalaczniki.Add(zalacznik.Value);
                import.Value.PrzypiszZalacznik(zalacznik.Value.Id.Value);
            }
        }
        else if (zapisana.Error.Code is "zalaczniki.niedozwolony_typ" or "zalaczniki.wirus")
        {
            uwaga = "Plik źródłowy nie został zapisany jako załącznik (niedozwolony typ treści albo wynik skanu); dane importu zostały zapisane.";
        }
        else
        {
            return zapisana.Error;
        }

        importy.Add(import.Value);
        transakcje.AddRange(wiersze);
        return new ZatwierdzonyImportDto(ImportWyciaguDto.Z(import.Value), false, a.Ostrzezenia, uwaga);
    }
}

// ---------- Zapytania ----------

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record ListaParserowWyciagow : IQuery<IReadOnlyList<ParserWyciaguDto>>, ITenantScoped;

internal sealed class ListaParserowWyciagowHandler(RejestrParserowWyciagow rejestr) : IRequestHandler<ListaParserowWyciagow, Result<IReadOnlyList<ParserWyciaguDto>>>
{
    public Task<Result<IReadOnlyList<ParserWyciaguDto>>> Handle(ListaParserowWyciagow request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<ParserWyciaguDto>>>(
            rejestr.Wszystkie.OrderBy(p => p.Kod, StringComparer.Ordinal).Select(p => new ParserWyciaguDto(p.Kod, p.Nazwa, p.WymagaProfilu)).ToList());
}

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record ListaImportowWyciagow(Guid? RachunekFirmyId, int? Limit, string? Kursor) : IQuery<CursorPage<ImportWyciaguDto>>, ITenantScoped;

internal sealed class ListaImportowWyciagowHandler(IImportWyciaguRepository importy, ICursorCodec cursors) : IRequestHandler<ListaImportowWyciagow, Result<CursorPage<ImportWyciaguDto>>>
{
    public async Task<Result<CursorPage<ImportWyciaguDto>>> Handle(ListaImportowWyciagow request, CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        var wiersze = await importy.ListAsync(request.RachunekFirmyId is { } r ? new RachunekFirmyId(r) : null, przesuniecie, page.Limit + 1, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<ImportWyciaguDto>([.. wiersze.Take(page.Limit).Select(ImportWyciaguDto.Z)], next);
    }
}

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record PobierzImportWyciagu(Guid Id) : IQuery<ImportWyciaguDto>, ITenantScoped;

internal sealed class PobierzImportWyciaguHandler(IImportWyciaguRepository importy) : IRequestHandler<PobierzImportWyciagu, Result<ImportWyciaguDto>>
{
    public async Task<Result<ImportWyciaguDto>> Handle(PobierzImportWyciagu request, CancellationToken cancellationToken) =>
        await importy.GetAsync(new ImportWyciaguId(request.Id), cancellationToken).ConfigureAwait(false) is { } i ? ImportWyciaguDto.Z(i) : WyciagiSupport.ImportNieIstnieje;
}

/// <summary>Transakcje bankowe z filtrami (import, rachunek, zakres dat i kwot, kierunek, fraza, IBAN kontrahenta po indeksie ślepym); data malejąco.</summary>
[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record TransakcjeBankowe(
    Guid? ImportId, Guid? RachunekFirmyId, DateOnly? Od, DateOnly? Do, decimal? KwotaOd, decimal? KwotaDo, string? Kierunek, string? Fraza, string? Iban, int? Limit, string? Kursor,
    string? Stan = null) : IQuery<CursorPage<TransakcjaBankowaDto>>, ITenantScoped;

public sealed class TransakcjeBankoweValidator : AbstractValidator<TransakcjeBankowe>
{
    public TransakcjeBankoweValidator()
    {
        RuleFor(x => x.Kierunek).Must(k => k is "wplyw" or "wydatek").When(x => x.Kierunek is not null).WithMessage("Kierunek: wplyw lub wydatek.");
        RuleFor(x => x.Stan).Must(s => Enum.GetNames<StanTransakcji>().Contains(s)).When(x => !string.IsNullOrEmpty(x.Stan)).WithMessage("Stan: Nowa, Dopasowana lub Zignorowana.");
        RuleFor(x => x.Fraza).MinimumLength(2).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Fraza));
        RuleFor(x => x.Iban).MaximumLength(40);
        RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od!.Value).When(x => x.Od is not null && x.Do is not null).WithMessage("Data końcowa nie może być wcześniejsza niż początkowa.");
        RuleFor(x => x.KwotaDo).GreaterThanOrEqualTo(x => x.KwotaOd!.Value).When(x => x.KwotaOd is not null && x.KwotaDo is not null).WithMessage("Kwota do nie może być mniejsza niż kwota od.");
    }
}

internal sealed class TransakcjeBankoweHandler(ITransakcjaBankowaRepository repo, IImportWyciaguRepository importy, IBlindIndexer indexer, ITenantContext tenant, ICursorCodec cursors)
    : IRequestHandler<TransakcjeBankowe, Result<CursorPage<TransakcjaBankowaDto>>>
{
    public async Task<Result<CursorPage<TransakcjaBankowaDto>>> Handle(TransakcjeBankowe request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (request.ImportId is { } importId && await importy.GetAsync(new ImportWyciaguId(importId), cancellationToken).ConfigureAwait(false) is null)
        {
            return WyciagiSupport.ImportNieIstnieje;
        }

        var page = new PageRequest(request.Limit, request.Kursor);
        var przesuniecie = 0;
        if (page.Cursor is not null && (!int.TryParse(cursors.Decode(page.Cursor), NumberStyles.None, CultureInfo.InvariantCulture, out przesuniecie) || przesuniecie < 0))
        {
            return Error.Validation("kursor.niepoprawny", "Kursor jest niepoprawny.");
        }

        string? indeks = null;
        if (!string.IsNullOrWhiteSpace(request.Iban))
        {
            var iban = ParserSupport.NormalizujRachunek(request.Iban);
            if (iban is null)
            {
                return Error.Validation("wyciagi.iban", "Niepoprawny numer rachunku kontrahenta.");
            }

            indeks = await indexer.ComputeAsync(iban, WyciagiSupport.PurposeIbanIndeks, tenantId, cancellationToken).ConfigureAwait(false);
        }

        var kryteria = new KryteriaTransakcji(
            request.ImportId is { } i ? new ImportWyciaguId(i) : null, request.RachunekFirmyId is { } r ? new RachunekFirmyId(r) : null, request.Od, request.Do, request.KwotaOd, request.KwotaDo,
            request.Kierunek, request.Fraza?.Trim(), indeks, przesuniecie, page.Limit, string.IsNullOrEmpty(request.Stan) ? null : Enum.Parse<StanTransakcji>(request.Stan));
        var wiersze = await repo.SearchAsync(kryteria, cancellationToken).ConfigureAwait(false);
        var next = wiersze.Count > page.Limit ? cursors.Encode((przesuniecie + page.Limit).ToString(CultureInfo.InvariantCulture)) : null;
        return new CursorPage<TransakcjaBankowaDto>([.. wiersze.Take(page.Limit).Select(TransakcjaBankowaDto.Z)], next);
    }
}

// ---------- Wycofanie importu ----------

/// <summary>
/// Wycofanie importu (np. po wyborze złego profilu): usuwa import i jego transakcje bankowe, a plik źródłowy trafia do kosza załączników.
/// Dane bankowe nie są zapisem księgowym, ale import z dopasowanymi transakcjami wycofa się dopiero po cofnięciu dopasowań — inaczej zostałyby płatności bez źródła.
/// </summary>
[RequiresPermission("wyciagi.import")]
public sealed record WycofajImportWyciagu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "import-wyciagu";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WycofajImportWyciaguHandler(
    IImportWyciaguRepository importy, ITransakcjaBankowaRepository transakcje, IZalacznikRepository zalaczniki, ICurrentUser user, TimeProvider time)
    : IRequestHandler<WycofajImportWyciagu, Result>
{
    public async Task<Result> Handle(WycofajImportWyciagu request, CancellationToken cancellationToken)
    {
        var id = new ImportWyciaguId(request.Id);
        if (await importy.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } import)
        {
            return WyciagiSupport.ImportNieIstnieje;
        }

        if (!await transakcje.RemoveForImportAsync(id, cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule("wyciagi.sa_dopasowania", "Najpierw cofnij dopasowania transakcji z tego importu.");
        }

        if (import.ZalacznikId is { } zalacznikId
            && await zalaczniki.GetAsync(new ZalacznikId(zalacznikId), cancellationToken).ConfigureAwait(false) is { } zalacznik)
        {
            var teraz = time.GetUtcNow();
            _ = zalacznik.Usun(DateOnly.FromDateTime(teraz.UtcDateTime), user.UserId?.Value, teraz);
        }

        import.OznaczWycofany();
        importy.Remove(import);
        return Result.Success();
    }
}
