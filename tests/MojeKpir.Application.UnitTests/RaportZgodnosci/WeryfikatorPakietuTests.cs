using System.IO.Compression;
using System.Text;
using MojeKpir.Application.RaportZgodnosci;

namespace MojeKpir.Application.UnitTests.RaportZgodnosci;

/// <summary>Niezmienność pakietu zgodności (ADR-108): każda zmiana pliku, manifestu, podpisu albo dodanie pliku jest wykrywana.</summary>
public sealed class WeryfikatorPakietuTests
{
    private static readonly byte[] Klucz = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
    private static readonly byte[] ManifestBytes = "manifest-v1"u8.ToArray();

    private sealed class StalyJson(ManifestRaportuZgodnosci? manifest) : IRaportZgodnosciJson
    {
        public byte[] Serialize(ManifestRaportuZgodnosci m) => ManifestBytes;

        public ManifestRaportuZgodnosci? Parse(byte[] json) => manifest;

        public byte[] SerializeObject(IReadOnlyDictionary<string, object?> values) => [];
    }

    private static ManifestRaportuZgodnosci Manifest(params (string Sciezka, byte[] Tresc)[] pliki) => new(
        1, Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222222"), "Firma", new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31),
        new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero), "UTC", true, [],
        [.. pliki.Select(p => new ManifestPlikuRaportu(p.Sciezka, p.Tresc.Length, FormatPakietuZgodnosci.Sha256Hex(p.Tresc)))]);

    private static byte[] Zip(IEnumerable<(string Nazwa, byte[] Tresc)> wpisy)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
        {
            foreach (var (nazwa, tresc) in wpisy)
            {
                using var s = zip.CreateEntry(nazwa).Open();
                s.Write(tresc);
            }
        }

        return buffer.ToArray();
    }

    private static (byte[] Archiwum, IRaportZgodnosciJson Json) Pakiet(Action<List<(string, byte[])>>? zmien = null)
    {
        var a = "dane A"u8.ToArray();
        var b = "dane B"u8.ToArray();
        var wpisy = new List<(string, byte[])>
        {
            ("kpir/kpir-2026-01.csv", a), ("audyt/wpisy.ndjson", b), (FormatPakietuZgodnosci.ManifestPath, ManifestBytes),
            (FormatPakietuZgodnosci.SignaturePath, Encoding.ASCII.GetBytes(FormatPakietuZgodnosci.Sign(Klucz, ManifestBytes))),
        };
        if (zmien is not null)
        {
            zmien(wpisy);
        }

        return (Zip(wpisy), new StalyJson(Manifest(("kpir/kpir-2026-01.csv", a), ("audyt/wpisy.ndjson", b))));
    }

    [Fact]
    public void Nienaruszony_pakiet_przechodzi_weryfikacje()
    {
        var (zip, json) = Pakiet();
        var wynik = WeryfikatorPakietuZgodnosci.Verify(zip, Klucz, json);
        wynik.Ok.ShouldBeTrue(string.Join(',', wynik.Problemy));
        wynik.PodpisPoprawny.ShouldBeTrue();
        wynik.SprawdzonoPlikow.ShouldBe(2);
    }

    [Fact]
    public void Zmiana_jednego_bajtu_pliku_jest_wykryta()
    {
        var (zip, json) = Pakiet(w =>
        {
            w[0] = (w[0].Item1, "dane X"u8.ToArray());
        });
        var wynik = WeryfikatorPakietuZgodnosci.Verify(zip, Klucz, json);
        wynik.Ok.ShouldBeFalse();
        wynik.PodpisPoprawny.ShouldBeTrue();
        wynik.Problemy.ShouldContain("raport_zgodnosci.weryfikacja.zmieniony_plik:kpir/kpir-2026-01.csv");
    }

    [Fact]
    public void Zmiana_manifestu_psuje_podpis_hmac()
    {
        var (zip, json) = Pakiet(w =>
        {
            w[2] = (w[2].Item1, "manifest-v2"u8.ToArray());
        });
        var wynik = WeryfikatorPakietuZgodnosci.Verify(zip, Klucz, json);
        wynik.Ok.ShouldBeFalse();
        wynik.PodpisPoprawny.ShouldBeFalse();
        wynik.Problemy.ShouldContain("raport_zgodnosci.weryfikacja.podpis");
    }

    [Fact]
    public void Inny_klucz_nie_weryfikuje_podpisu()
    {
        var (zip, json) = Pakiet();
        WeryfikatorPakietuZgodnosci.Verify(zip, [.. Klucz.Reverse()], json).PodpisPoprawny.ShouldBeFalse();
    }

    [Fact]
    public void Brakujacy_i_dodatkowy_plik_oraz_zla_nazwa_sa_wykryte()
    {
        var (bezPliku, json) = Pakiet(w =>
        {
            w.RemoveAt(1);
        });
        WeryfikatorPakietuZgodnosci.Verify(bezPliku, Klucz, json).Problemy.ShouldContain("raport_zgodnosci.weryfikacja.brak_pliku:audyt/wpisy.ndjson");

        var (nadmiar, json2) = Pakiet(w =>
        {
            w.Add(("vat/podrzucony.csv", "x"u8.ToArray()));
        });
        WeryfikatorPakietuZgodnosci.Verify(nadmiar, Klucz, json2).Problemy.ShouldContain("raport_zgodnosci.weryfikacja.plik_spoza_manifestu:vat/podrzucony.csv");

        var (zipSlip, json3) = Pakiet(w =>
        {
            w.Add(("../../etc/passwd", "x"u8.ToArray()));
        });
        WeryfikatorPakietuZgodnosci.Verify(zipSlip, Klucz, json3).Problemy.ShouldContain(p => p.StartsWith("raport_zgodnosci.weryfikacja.niedozwolony_wpis", StringComparison.Ordinal));
    }

    [Fact]
    public void Brak_manifestu_albo_uszkodzony_zip_nie_przechodzi()
    {
        var bezManifestu = Zip([("kpir/a.csv", "x"u8.ToArray())]);
        WeryfikatorPakietuZgodnosci.Verify(bezManifestu, Klucz, new StalyJson(null)).Problemy.ShouldContain("raport_zgodnosci.weryfikacja.brak_manifestu");
        WeryfikatorPakietuZgodnosci.Verify("to nie zip"u8.ToArray(), Klucz, new StalyJson(null)).Problemy.ShouldContain("raport_zgodnosci.weryfikacja.uszkodzone_zip");
        WeryfikatorPakietuZgodnosci.ReadManifest("to nie zip"u8.ToArray(), new StalyJson(null)).ShouldBeNull();
    }

    [Fact]
    public void Limit_rozmiaru_po_rozpakowaniu_chroni_przed_zip_bomba()
    {
        var (zip, json) = Pakiet();
        WeryfikatorPakietuZgodnosci.Verify(zip, Klucz, json, maxUncompressedBytes: 10).Problemy.ShouldContain("raport_zgodnosci.weryfikacja.za_duzy_po_rozpakowaniu");
    }

    private sealed class Sekcja(string kod, int kolejnosc, string? uprawnienie = null) : IComplianceSection
    {
        public string Code => kod;

        public string LabelKey => "k";

        public int Order => kolejnosc;

        public string? RequiredPermission => uprawnienie;

        public Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken) => Task.FromResult(ComplianceSectionResult.Ok);
    }

    [Fact]
    public void Rejestr_sortuje_filtruje_po_uprawnieniach_i_odrzuca_duplikaty_oraz_zle_kody()
    {
        var rejestr = new RejestrSekcjiZgodnosci([new Sekcja("b", 2, "x.odczyt"), new Sekcja("a", 1)]);
        rejestr.All.Select(s => s.Code).ShouldBe(["a", "b"]);
        rejestr.Available(_ => false).Select(s => s.Code).ShouldBe(["a"]);
        rejestr.Available(p => p == "x.odczyt").Select(s => s.Code).ShouldBe(["a", "b"]);
        rejestr.Find("b").ShouldNotBeNull();
        Should.Throw<InvalidOperationException>(() => new RejestrSekcjiZgodnosci([new Sekcja("a", 1), new Sekcja("a", 2)]));
        Should.Throw<InvalidOperationException>(() => new RejestrSekcjiZgodnosci([new Sekcja("Zle_Kod", 1)]));
    }

    [Theory]
    [InlineData("FV/2026/01", "fv-2026-01")]
    [InlineData("../../x", "x")]
    [InlineData("Żółć", "x")]
    [InlineData("a  b", "a-b")]
    public void Bezpieczna_nazwa_pliku_zawiera_tylko_ascii(string wejscie, string oczekiwane) =>
        ComplianceNames.Safe(wejscie).ShouldBe(oczekiwane);
}
