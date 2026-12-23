using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Vat.Ue;

/// <summary>Termin informacji podsumowującej (art. 100 ust. 3) — tylko za miesiące, w których jest co wykazać. Złożenie użytkownik odhacza sam, bo zatwierdzenie nie jest wysłaniem.</summary>
internal sealed class ZrodloTerminowVatUe(LiczenieVatUe liczenie, IBusinessCalendar kalendarz, ITranslator translator) : IZrodloTerminowFirmy
{
    public string Kod => "vat-ue";

    public string Nazwa => translator.T("vat.terminy.ue_nazwa");

    public string UprawnienieDoSzczegolow => "vat.odczyt";

    public async Task<IReadOnlyList<TerminZrodla>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var pierwszy = new DateOnly(od.Year, od.Month, 1).AddMonths(-1);
        var ostatni = new DateOnly(@do.Year, @do.Month, 1).AddMonths(-1);
        if (ostatni > dzis)
        {
            ostatni = new DateOnly(dzis.Year, dzis.Month, 1);
        }

        var w = await liczenie.WyliczAsync(pierwszy, ostatni, cancellationToken).ConfigureAwait(false);
        return w.IsFailure
            ? []
            : [
                .. w.Value.Where(x => !x.Pusta && x.Dto.Termin >= od && x.Dto.Termin <= @do).Select(x => new TerminZrodla(
                    x.Dto.Miesiac, translator.T("vat.terminy.ue", x.Dto.Miesiac), x.Dto.Termin, null, "art. 100 ust. 3 ustawy o VAT", Link: $"/vat/ue/{x.Dto.Miesiac}")),
            ];
    }
}
