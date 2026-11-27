using Serilog;
using MojeKpir.Api.Hosting;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Information Disclosure: dane wrażliwe nie trafiają do logów (destrukturyzacja obiektów aplikacji).</summary>
public sealed class LoggingMaskingTests
{
    private sealed record LoginCommand(string Email, string Password, string RefreshToken);

    private sealed class Account
    {
        public string Name { get; init; } = string.Empty;

        [Wrazliwe]
        public string Pesel { get; init; } = string.Empty;

        public string ApiKeyValue { get; init; } = string.Empty;
    }

    private static (ILogger Logger, CollectingLogSink Sink) Create()
    {
        var sink = new CollectingLogSink();
        return (new LoggerConfiguration().Destructure.With(new SensitiveDestructuringPolicy()).WriteTo.Sink(sink).CreateLogger(), sink);
    }

    [Fact]
    public void Haslo_token_i_pola_Wrazliwe_sa_maskowane()
    {
        var (logger, sink) = Create();

        logger.Information("Komenda {@Cmd} konto {@Account}", new LoginCommand("a@b.pl", "SEKRET-HASLO", "REFRESH-XYZ"), new Account { Name = "Ala", Pesel = "44051401359", ApiKeyValue = "KLUCZ" });

        var text = string.Join(' ', sink.Texts);
        text.ShouldContain("a@b.pl");
        text.ShouldContain("Ala");
        text.ShouldNotContain("SEKRET-HASLO");
        text.ShouldNotContain("REFRESH-XYZ");
        text.ShouldNotContain("44051401359");
        text.ShouldNotContain("KLUCZ");
        text.ShouldContain("***");
    }

    [Fact]
    public void Iban_jest_maskowany()
    {
        var (logger, sink) = Create();
        var iban = Iban.Create("PL61109010140000071219812874").Value;

        logger.Information("Rachunek {@Iban}", iban);

        var text = string.Join(' ', sink.Texts);
        text.ShouldNotContain("PL61109010140000071219812874");
        text.ShouldContain("2874");
    }
}
