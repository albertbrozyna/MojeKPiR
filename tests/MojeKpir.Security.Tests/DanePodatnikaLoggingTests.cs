using MojeKpir.Api.Hosting;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Testing;
using Serilog;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07c-2: dane osobowe podatnika (komenda profilu i zlecenie JPK) są maskowane przy logowaniu obiektów.</summary>
public sealed class DanePodatnikaLoggingTests
{
    [Fact]
    public void Imie_nazwisko_i_data_urodzenia_sa_maskowane()
    {
        var sink = new CollectingLogSink();
        var logger = new LoggerConfiguration().Destructure.With(new SensitiveDestructuringPolicy()).WriteTo.Sink(sink).CreateLogger();

        logger.Information(
            "Komenda {@Cmd} zlecenie {@Zlecenie}",
            new ZapiszDanePodatnika(new ZapiszDanePodatnikaDane("Bożydar", "Zażółćki", new DateOnly(1977, 3, 14), "1471", null)),
            new GenerujJpkPkpir(new GenerujJpkPkpirDto(0, 2026, null, null, new PodatnikJpkDto("Bożydar", "Zażółćki", new DateOnly(1977, 3, 14), "1471", null), null)));

        var text = string.Join(' ', sink.Texts);
        text.ShouldNotContain("Bożydar");
        text.ShouldNotContain("Zażółćki");
        text.ShouldNotContain("1977");
        text.ShouldContain("1471");
        text.ShouldContain("***");
    }
}
