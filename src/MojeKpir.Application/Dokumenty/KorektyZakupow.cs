using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Korekta otrzymana od dostawcy (faktura korygująca albo inny dokument potwierdzający przyczynę korekty, art. 22 ust. 7c ustawy o PIT).</summary>
internal sealed class KorektaZakupuTypDokumentu : TypZakupu
{
    public const string KodTypu = "FZK";

    public override string Kod => KodTypu;

    public override bool CzyKorekta => true;
}

/// <summary>Dane korekty: dokument z programu (<see cref="KorygowanyId"/> — numer, data, dostawca, waluta i kurs są z niego przepisywane) albo numer i data spoza programu.</summary>
public sealed record KorektaZakupuDane(
    Guid? KorygowanyId = null, string? KorygowanyNumer = null, DateOnly? KorygowanaData = null, string? PrzyczynaKod = null, string? PrzyczynaOpis = null);

public sealed record KorektaZakupuDto(Guid? KorygowanyId, string KorygowanyNumer, DateOnly KorygowanaData, string? PrzyczynaKod, string? PrzyczynaOpis, string? Charakter)
{
    internal static KorektaZakupuDto? Z(DokumentZakupu d) =>
        d.Korekta is not { } k ? null : new(d.KorygowanyId, k.KorygowanyNumer, k.KorygowanaData, k.Przyczyna?.Kod, k.Przyczyna?.Opis, k.Przyczyna?.Charakter.ToString());
}

public sealed record KorektaZakupuSkrotDto(Guid Id, string NumerObcy, DateOnly DataWystawienia, string Status, decimal BruttoRazem);

/// <summary>Buduje dane korekty: dokument korygowany tylko z bieżącej firmy, przyczyna ze słownika reguł.</summary>
public sealed class KorektyZakupow(IDokumentZakupuRepository zakupy, IRuleSetResolver reguly)
{
    internal static readonly Error PierwotnyNiezatwierdzony =
        Error.BusinessRule("zakup.korygowany_niezatwierdzony", "Dokument korygowany nie jest zatwierdzony albo został anulowany.");

    internal async Task<(KorektaZakupu? Korekta, DokumentZakupu? Pierwotny)> ZbudujAsync(
        KorektaZakupuDane? dane, ITypDokumentuZakupu typ, DateOnly dataWystawienia, Dictionary<string, string[]> bledy, CancellationToken ct)
    {
        if (!typ.CzyKorekta)
        {
            if (dane is not null)
            {
                bledy["korekta"] = ["Ten rodzaj dokumentu nie jest korektą."];
            }

            return (null, null);
        }

        DokumentZakupu? pierwotny = null;
        if (dane?.KorygowanyId is { } id)
        {
            pierwotny = await zakupy.GetAsync(new DokumentZakupuId(id), ct).ConfigureAwait(false);
            if (pierwotny is not { Status: StatusDokumentuZakupu.Zatwierdzony, Korekta: null, DowodWewnetrzny: null })
            {
                bledy["korekta.korygowanyId"] = ["Wskaż zatwierdzony dokument dostawcy, który nie jest korektą (kolejna korekta też wskazuje dokument pierwotny)."];
                return (null, null);
            }
        }
        else if (dane?.KorygowanaData is null)
        {
            bledy["korekta.korygowanaData"] = ["Podaj datę dokumentu korygowanego."];
            return (null, null);
        }

        PrzyczynaKorekty? przyczyna = null;
        if (!string.IsNullOrWhiteSpace(dane.PrzyczynaKod))
        {
            var slownik = (await reguly.ForAsync(dataWystawienia, ct).ConfigureAwait(false)).Get(KorektaRuleKeys.Przyczyny);
            IReadOnlyList<PrzyczynaKorektyVat> dozwolone = slownik.IsSuccess ? slownik.Value : [];
            if (dozwolone.FirstOrDefault(p => string.Equals(p.Kod, dane.PrzyczynaKod.Trim(), StringComparison.OrdinalIgnoreCase)) is { } def)
            {
                przyczyna = new PrzyczynaKorekty(def.Kod, def.Charakter, dane.PrzyczynaOpis);
            }
            else
            {
                bledy["korekta.przyczynaKod"] = [$"Dozwolone przyczyny: {string.Join(", ", dozwolone.Select(p => p.Kod))}."];
            }
        }

        if (dane.PrzyczynaOpis?.Trim().Length > Faktura.MaksymalnaDlugoscPrzyczyny)
        {
            bledy["korekta.przyczynaOpis"] = [$"Opis: do {Faktura.MaksymalnaDlugoscPrzyczyny} znaków."];
        }

        return (new KorektaZakupu(pierwotny?.NumerObcy ?? dane.KorygowanyNumer ?? string.Empty, pierwotny?.DataWystawienia ?? dane.KorygowanaData!.Value, przyczyna), pierwotny);
    }
}
