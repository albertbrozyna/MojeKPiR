using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>
/// Eksport dziennika audytu za okres (NDJSON, wpisy z hashami) i raport weryfikacji całego łańcucha hashy firmy wraz z hashem głowy. Weryfikacja obejmuje cały łańcuch,
/// nie tylko okres — łańcuch obcięty lub zmieniony wcześniej też zostanie wykryty. Granice okresu liczone w UTC (<c>strefa</c> w manifeście).
/// </summary>
internal sealed class AudytSekcja(IAuditLog audit, IRaportZgodnosciJson json, IOptions<RaportZgodnosciOptions> options) : IComplianceSection
{
    private const int Strona = 200;

    public string Code => GeneratorPakietuZgodnosci.SekcjaAudytu;

    public string LabelKey => "raport_zgodnosci.sekcja.audyt";

    public int Order => 70;

    public string? RequiredPermission => "audyt.przegladaj";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var weryfikacja = await audit.VerifyAsync(null, null, cancellationToken).ConfigureAwait(false);
        var najnowsze = await audit.QueryAsync(new AuditQuery(null, null, null, null, null, null, null, 1), cancellationToken).ConfigureAwait(false);
        var glowa = najnowsze.Count > 0 ? najnowsze[0] : null;

        var od = new DateTimeOffset(context.From.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var @do = new DateTimeOffset(context.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddTicks(-1);
        var wpisy = new List<AuditEntryDto>();
        long? kursor = null;
        var obciete = false;
        while (true)
        {
            var strona = await audit.QueryAsync(new AuditQuery(od, @do, null, null, null, null, kursor, Strona), cancellationToken).ConfigureAwait(false);
            wpisy.AddRange(strona);
            if (strona.Count < Strona)
            {
                break;
            }

            if (wpisy.Count >= options.Value.MaksWpisowAudytu)
            {
                obciete = true;
                break;
            }

            kursor = strona[^1].Seq;
        }

        wpisy.Reverse();
        var ndjson = new StringBuilder();
        foreach (var w in wpisy)
        {
            ndjson.Append(Encoding.UTF8.GetString(json.SerializeObject(Wiersz(w)))).Append('\n');
        }

        await context.Pliki.AddAsync("wpisy.ndjson", Encoding.UTF8.GetBytes(ndjson.ToString()), cancellationToken).ConfigureAwait(false);
        var raport = new Dictionary<string, object?>
        {
            ["lancuchPoprawny"] = weryfikacja.Ok,
            ["sprawdzonoWpisow"] = weryfikacja.CheckedEntries,
            ["przerwanyNaSeq"] = weryfikacja.BrokenSeq,
            ["powod"] = weryfikacja.Reason,
            ["ostatniSeq"] = glowa?.Seq,
            ["hashGlowy"] = glowa?.Hash,
            ["eksportowanoWpisow"] = (long)wpisy.Count,
            ["okresOd"] = context.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["okresDo"] = context.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["strefa"] = "UTC",
            ["eksportObciety"] = obciete,
        };
        await context.Pliki.AddAsync("weryfikacja-lancucha.json", json.SerializeObject(raport), cancellationToken).ConfigureAwait(false);

        var meta = new Dictionary<string, string>
        {
            [GeneratorPakietuZgodnosci.MetaLancuchPoprawny] = weryfikacja.Ok ? "true" : "false",
            ["sprawdzonoWpisow"] = weryfikacja.CheckedEntries.ToString(CultureInfo.InvariantCulture),
            ["eksportowanoWpisow"] = wpisy.Count.ToString(CultureInfo.InvariantCulture),
        };
        if (glowa is not null)
        {
            meta[GeneratorPakietuZgodnosci.MetaHashGlowy] = glowa.Hash;
            meta["ostatniSeq"] = glowa.Seq.ToString(CultureInfo.InvariantCulture);
        }

        var ostrzezenia = new List<string>();
        if (!weryfikacja.Ok)
        {
            ostrzezenia.Add("raport_zgodnosci.ostrz.lancuch_audytu_przerwany");
        }

        if (obciete)
        {
            ostrzezenia.Add("raport_zgodnosci.ostrz.audyt_obciety");
        }

        return new ComplianceSectionResult(ostrzezenia, meta, Empty: wpisy.Count == 0);
    }

    private static Dictionary<string, object?> Wiersz(AuditEntryDto w) => new()
    {
        ["seq"] = w.Seq,
        ["id"] = w.Id.ToString(),
        ["czas"] = w.OccurredAt.ToString("O", CultureInfo.InvariantCulture),
        ["aktorTyp"] = w.ActorType,
        ["aktorId"] = w.ActorId?.ToString(),
        ["ip"] = w.Ip,
        ["akcja"] = w.Action,
        ["zasobTyp"] = w.ResourceType,
        ["zasobId"] = w.ResourceId,
        ["wynik"] = w.Outcome,
        ["kodWyniku"] = w.OutcomeCode,
        ["przed"] = w.Before,
        ["po"] = w.After,
        ["hash"] = w.Hash,
        ["biuroId"] = w.BiuroId?.ToString(),
    };
}
