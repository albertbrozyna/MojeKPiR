using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Faktura zaliczkowa (art. 106b ust. 1 pkt 4, art. 106f ust. 1 ustawy o VAT); zaliczka nie jest przychodem (art. 14 ust. 3 pkt 1 ustawy o PIT).</summary>
internal sealed class FakturaZaliczkowaTypDokumentu : IDocumentTypeDefinition
{
    public const string KodTypu = "FZAL";

    public string Kod => KodTypu;

    public string NazwaKlucz => "dokument.typ.FZAL";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => AgregatyDokumentow.FakturaZaliczkowa;

    public bool CzyKsef => true;

    public bool CzyKsiegowany => false;
}

/// <summary>Faktura końcowa rozliczająca zaliczki (art. 106f ust. 3) — do KPiR wchodzi cała wartość sprzedaży.</summary>
internal sealed class FakturaKoncowaTypDokumentu : IDocumentTypeDefinition
{
    public const string KodTypu = "FROZ";

    public string Kod => KodTypu;

    public string NazwaKlucz => "dokument.typ.FROZ";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => AgregatyDokumentow.FakturaKoncowa;

    public bool CzyKsef => true;

    public bool CzyKsiegowany => true;
}

/// <summary>Proforma — propozycja sprzedaży, nie faktura: nie trafia do KSeF, VAT ani KPiR.</summary>
internal sealed class ProformaTypDokumentu : IDocumentTypeDefinition
{
    public const string KodTypu = "PRO";

    public string Kod => KodTypu;

    public string NazwaKlucz => "dokument.typ.PRO";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => AgregatyDokumentow.Proforma;

    public bool CzyKsef => false;

    public bool CzyKsiegowany => false;
}

public sealed record ZaliczkaDto(string Numer, DateOnly DataWystawienia, string? NumerKsef, decimal Netto, decimal Vat, decimal Brutto);

/// <summary>Zamówienie na fakturze zaliczkowej lub końcowej: wartość całości, wcześniejsze zaliczki i kwota pozostała po tym dokumencie.</summary>
public sealed record ZamowienieDto(
    Guid? ZamowienieId, int? NrWZamowieniu, decimal? KwotaZaliczki, IReadOnlyList<ZaliczkaDto> Zaliczki, IReadOnlyList<SumaStawkiDto> Wartosc, decimal WartoscBrutto,
    decimal PozostaloBrutto)
{
    internal static ZamowienieDto? Z(Faktura f)
    {
        if (f.Zamowienie is not { } z)
        {
            return null;
        }

        var wartosc = z.Wartosc.Sum(s => s.Brutto);
        return new(
            f.ZamowienieId, f.NrWZamowieniu, z.KwotaZaplaty,
            [.. z.Zaliczki.Select(p => new ZaliczkaDto(p.Numer, p.DataWystawienia, p.NumerKsef, p.Podsumowanie.Sum(s => s.Netto), p.Podsumowanie.Sum(s => s.Vat), p.Podsumowanie.Sum(s => s.Brutto)))],
            [.. z.Wartosc.Select(SumaStawkiDto.Z)], wartosc,
            f.Rodzaj == RodzajFaktury.Koncowa ? 0m : wartosc - z.Zaliczki.Sum(p => p.Podsumowanie.Sum(s => s.Brutto)) - (z.KwotaZaplaty ?? 0m));
    }
}

public sealed record DokumentZamowieniaDto(
    Guid Id, int NrWZamowieniu, string Rodzaj, string TypDokumentu, string Status, string? Numer, DateOnly DataWystawienia, decimal NettoRazem, decimal VatRazem,
    decimal BruttoRazem);

/// <summary>Stan zaliczek zamówienia: wystawione faktury zaliczkowe z kwotami po ostatniej wystawionej korekcie.</summary>
public sealed class ZaliczkiZamowieniaService(IFakturaRepository faktury)
{
    public async Task<IReadOnlyList<ZaliczkaFaktury>> StanAsync(Guid zamowienieId, int przedNumerem, CancellationToken cancellationToken)
    {
        var wynik = new List<ZaliczkaFaktury>();
        foreach (var f in await faktury.ZamowienieAsync(zamowienieId, cancellationToken).ConfigureAwait(false))
        {
            if (f is not { Rodzaj: RodzajFaktury.Zaliczkowa, Status: StatusFaktury.Wystawiona } || f.NrWZamowieniu >= przedNumerem)
            {
                continue;
            }

            var korekty = await faktury.KorektyAsync(f.Id.Value, cancellationToken).ConfigureAwait(false);
            var stan = korekty.LastOrDefault(k => k.Status == StatusFaktury.Wystawiona) ?? f;
            wynik.Add(new ZaliczkaFaktury(f.Numer!, f.DataWystawienia, null, stan.PodsumowaniePo));
        }

        return wynik;
    }
}

/// <summary>Dokumenty zamówienia, do którego należy faktura (kolejność numerów).</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record DokumentyZamowienia(Guid Id) : IQuery<IReadOnlyList<DokumentZamowieniaDto>>, ITenantScoped;

internal sealed class DokumentyZamowieniaHandler(IFakturaRepository faktury) : IRequestHandler<DokumentyZamowienia, Result<IReadOnlyList<DokumentZamowieniaDto>>>
{
    public async Task<Result<IReadOnlyList<DokumentZamowieniaDto>>> Handle(DokumentyZamowienia request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var dokumenty = f.ZamowienieId is { } id ? await faktury.ZamowienieAsync(id, cancellationToken).ConfigureAwait(false) : [];
        return Result<IReadOnlyList<DokumentZamowieniaDto>>.Success([.. dokumenty.Select(d => new DokumentZamowieniaDto(
            d.Id.Value, d.NrWZamowieniu!.Value, d.Rodzaj.ToString(), d.TypDokumentu, d.Status.ToString(), d.Numer, d.DataWystawienia, d.NettoRazem, d.VatRazem, d.BruttoRazem))]);
    }
}

/// <summary>Szkic następnej faktury zaliczkowej tego samego zamówienia (domyślnie na całą pozostałą kwotę).</summary>
[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UtworzNastepnaZaliczke(Guid Id) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Szkic faktury końcowej: pełna sprzedaż pomniejszona o wystawione zaliczki (art. 106f ust. 3).</summary>
[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UtworzFaktureKoncowa(Guid Id) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Szkic faktury (<c>FV</c>) albo faktury zaliczkowej (<c>FZAL</c>) na podstawie wystawionej proformy — najwyżej jeden dokument z proformy.</summary>
[RequiresPermission("faktury.edycja")]
[AllowApiKey]
public sealed record UtworzFaktureZProformy(Guid Id, string? Typ = null) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Wspólne tworzenie szkicu z istniejącego dokumentu: data = dziś (nie wcześniej niż źródło), reguły na ten dzień, pola własne przepisane ze źródła.</summary>
internal sealed class SzkicZDokumentu(
    IFakturaRepository faktury, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne, IRuleSetResolver reguly, ZaliczkiZamowieniaService zaliczki)
{
    public async Task<Result<FakturaDto>> KolejnyWZamowieniuAsync(Guid id, string typ, RodzajFaktury rodzaj, CancellationToken ct)
    {
        if (await faktury.GetAsync(new FakturaId(id), ct).ConfigureAwait(false) is not { } wskazana)
        {
            return FakturySupport.NieIstnieje;
        }

        if (wskazana.ZamowienieId is not { } zamowienie)
        {
            return Error.BusinessRule("faktura.nie_zaliczkowa", "Dokument nie jest fakturą zaliczkową.");
        }

        var ostatnia = (await faktury.ZamowienieAsync(zamowienie, ct).ConfigureAwait(false))[^1];
        var stan = await zaliczki.StanAsync(zamowienie, int.MaxValue, ct).ConfigureAwait(false);
        return await UtworzAsync(
            ostatnia, (nowe, dzien, zasady, teraz) => Faktura.UtworzKolejnyWZamowieniu(nowe, typ, rodzaj, ostatnia, stan, dzien, zasady, teraz), ct).ConfigureAwait(false);
    }

    public async Task<Result<FakturaDto>> ZProformyAsync(Guid id, IDocumentTypeDefinition typ, RodzajFaktury rodzaj, CancellationToken ct)
    {
        if (await faktury.GetAsync(new FakturaId(id), ct).ConfigureAwait(false) is not { } proforma)
        {
            return FakturySupport.NieIstnieje;
        }

        if (await faktury.ZProformyAsync(id, ct).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("faktura.proforma_wykorzystana", "Na podstawie tej proformy powstał już dokument.");
        }

        return await UtworzAsync(
            proforma, (nowe, dzien, zasady, teraz) => Faktura.UtworzZProformy(nowe, typ.Kod, rodzaj, proforma, dzien, zasady, teraz), ct).ConfigureAwait(false);
    }

    private async Task<Result<FakturaDto>> UtworzAsync(
        Faktura zrodlo, Func<FakturaId, DateOnly, ZasadyFakturyVat, DateTimeOffset, Result<Faktura>> utworz, CancellationToken ct)
    {
        var teraz = time.GetUtcNow();
        var dzis = DateOnly.FromDateTime(teraz.UtcDateTime);
        var dzien = dzis < zrodlo.DataWystawienia ? zrodlo.DataWystawienia : dzis;
        var r = await FakturySupport.RegulyAsync(reguly, dzien, ct).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var nowa = utworz(new FakturaId(ids.NewId()), dzien, r.Value.Zasady, teraz);
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        faktury.Add(nowa.Value);
        var pola = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, zrodlo, zrodlo.Id.Value, true, ct).ConfigureAwait(false);
        var zapis = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, nowa.Value, nowa.Value.Id.Value, pola, true, ct).ConfigureAwait(false);
        return zapis.IsFailure ? zapis.Error : await FakturaOdczyt.DtoAsync(nowa.Value, poleWlasne, reguly, ct).ConfigureAwait(false);
    }
}

internal sealed class UtworzNastepnaZaliczkeHandler(SzkicZDokumentu szkice) : IRequestHandler<UtworzNastepnaZaliczke, Result<FakturaDto>>
{
    public Task<Result<FakturaDto>> Handle(UtworzNastepnaZaliczke request, CancellationToken cancellationToken) =>
        szkice.KolejnyWZamowieniuAsync(request.Id, FakturaZaliczkowaTypDokumentu.KodTypu, RodzajFaktury.Zaliczkowa, cancellationToken);
}

internal sealed class UtworzFaktureKoncowaHandler(SzkicZDokumentu szkice) : IRequestHandler<UtworzFaktureKoncowa, Result<FakturaDto>>
{
    public Task<Result<FakturaDto>> Handle(UtworzFaktureKoncowa request, CancellationToken cancellationToken) =>
        szkice.KolejnyWZamowieniuAsync(request.Id, FakturaKoncowaTypDokumentu.KodTypu, RodzajFaktury.Koncowa, cancellationToken);
}

internal sealed class UtworzFaktureZProformyHandler(SzkicZDokumentu szkice, RejestrTypowDokumentow typy) : IRequestHandler<UtworzFaktureZProformy, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(UtworzFaktureZProformy request, CancellationToken cancellationToken)
    {
        var typ = typy.Znajdz(request.Typ ?? FakturaVatTypDokumentu.KodTypu);
        return typ is not null && AgregatyDokumentow.RodzajFaktury(typ.Agregat) is { } rodzaj and (RodzajFaktury.Podstawowa or RodzajFaktury.Zaliczkowa)
            ? await szkice.ZProformyAsync(request.Id, typ, rodzaj, cancellationToken).ConfigureAwait(false)
            : Error.Validation("faktura.typ", "Nieznany typ dokumentu faktury.", new Dictionary<string, string[]> { ["typ"] = ["Z proformy powstaje faktura albo faktura zaliczkowa."] });
    }
}

internal sealed class ZamowienieActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        var baza = $"/api/v1/faktury/{f.Id}";
        var szkic = f.Szkic ? "Najpierw wystaw dokument." : null;
        if (f is { Rodzaj: nameof(RodzajFaktury.Zaliczkowa), Korekta: null })
        {
            var calosc = szkic ?? (f.Zamowienie is { PozostaloBrutto: <= 0m } ? "Zaliczki obejmują całą wartość zamówienia." : null);
            yield return new ActionDefinition(new ResourceAction("kolejna_zaliczka", "Kolejna zaliczka", "POST", $"{baza}/zaliczki"), "faktury.edycja", calosc);
            yield return new ActionDefinition(new ResourceAction("rozlicz", "Faktura końcowa", "POST", $"{baza}/rozliczenie"), "faktury.edycja", calosc);
        }
        else if (f.Rodzaj == nameof(RodzajFaktury.Proforma))
        {
            yield return new ActionDefinition(new ResourceAction("faktura_z_proformy", "Wystaw fakturę", "POST", $"{baza}/faktura"), "faktury.edycja", szkic);
            yield return new ActionDefinition(new ResourceAction("zaliczka_z_proformy", "Wystaw fakturę zaliczkową", "POST", $"{baza}/faktura?typ=FZAL"), "faktury.edycja", szkic);
        }
    }
}

/// <summary>Pole otrzymanej zapłaty — tylko na fakturze zaliczkowej (i jej korekcie).</summary>
internal sealed class ZaliczkaFieldMetadataProvider : IFieldMetadataProvider<FakturaDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<FakturaDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Resource is not { Rodzaj: nameof(RodzajFaktury.Zaliczkowa) } f
            ? []
            : [new("kwotaZaliczki", FieldTypes.Money, "faktura.pole.kwota_zaliczki", 25, "faktura.sekcja.zaliczka", Min: 0m, Max: Faktura.MaksymalnaKwota,
                Editable: context.Permissions.Has("faktury.edycja") && f.Szkic)];
    }
}

/// <summary>Układ formularza faktury zaliczkowej (ADR-062) — osobny, bo ma pole otrzymanej zapłaty.</summary>
internal sealed class ZaliczkaFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne, FakturaSlownikiKontekst slowniki)
    : FormularzUkladZasob<FakturaDto>(katalog)
{
    public override string Klucz => FakturaUklady.Zaliczka;

    public override string Nazwa => "Faktura zaliczkowa — formularz";

    public override string WymaganeUprawnienie => "faktury.odczyt";

    protected override FakturaDto? Wzorzec => FakturaDto.Wzorzec(FakturaZaliczkowaTypDokumentu.KodTypu, RodzajFaktury.Zaliczkowa);

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(null, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
    }
}
