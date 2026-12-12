using System.Text;
using MojeKpir.Application.Wyciagi.Parsing;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.UnitTests.Wyciagi;

/// <summary>Parsery wyciągów na danych syntetycznych (zero danych rzeczywistych), w tym nieprawidłowe wejścia.</summary>
public sealed class ParseryWyciagowTests
{
    private const string Iban = "PL61109010140000071219812874";

    private static ReadOnlyMemory<byte> Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static ParsedStatement Ok(Domain.SharedKernel.Results.Result<ParsedStatement> r)
    {
        r.IsSuccess.ShouldBeTrue(r.IsFailure ? r.Error.Message : string.Empty);
        return r.Value;
    }

    // ---------- MT940 ----------

    private const string Mt940 = """
        :20:STMT-1
        :25:PL61109010140000071219812874
        :28C:1/1
        :60F:C261201PLN1000,00
        :61:2612021202D100,50NTRFNONREF//BANKREF1
        :86:020?00PRZELEW?20Faktura 1/2026?21za uslugi?32ACME SP Z OO?33ODDZIAL 2?38PL27114020040000300201355387
        :61:261203C250,00NTRFREF123
        :86:/NAME/Jan Kowalski/IBAN/PL27114020040000300201355387/REMI/Wplata za zlecenie/EREF/E2E-9
        :61:261204D10,00NMSC
        :86:Oplata za prowadzenie rachunku
        :62F:C261204PLN1139,50
        -
        """;

    [Fact]
    public void Mt940_parsuje_salda_transakcje_i_pole_86()
    {
        var p = new Mt940StatementParser();
        p.CzyObsluguje(Encoding.ASCII.GetBytes(Mt940)).ShouldBeTrue();
        var w = Ok(p.Parsuj(Utf8(Mt940), new ParserOptions(null)));

        w.NumerRachunku.ShouldBe(Iban);
        w.Waluta.ShouldBe("PLN");
        w.SaldoPoczatkowe.ShouldBe(1000m);
        w.SaldoKoncowe.ShouldBe(1139.50m);
        w.Transakcje.Count.ShouldBe(3);

        var t1 = w.Transakcje[0];
        t1.Kwota.ShouldBe(-100.50m);
        t1.DataKsiegowania.ShouldBe(new DateOnly(2026, 12, 2));
        t1.KontrahentNazwa.ShouldBe("ACME SP Z OO ODDZIAL 2");
        t1.KontrahentIban.ShouldBe("PL27114020040000300201355387");
        t1.Tytul.ShouldBe("Faktura 1/2026 za uslugi");
        t1.Referencja.ShouldBe("BANKREF1");
        t1.SaldoPo.ShouldBe(899.50m);

        var t2 = w.Transakcje[1];
        t2.Kwota.ShouldBe(250m);
        t2.KontrahentNazwa.ShouldBe("Jan Kowalski");
        t2.Tytul.ShouldBe("Wplata za zlecenie");
        t2.Referencja.ShouldBe("REF123");

        w.Transakcje[2].Tytul.ShouldBe("Oplata za prowadzenie rachunku");
        w.Transakcje[2].SaldoPo.ShouldBe(1139.50m);
        w.Ostrzezenia.ShouldBeEmpty();
    }

    [Fact]
    public void Mt940_odwrocenie_i_koperta_swift()
    {
        const string plik = "{1:F01BANKPLPWAXXX0000000000}{4:\n:20:X\n:25:PL61109010140000071219812874\n:60F:D261201PLN10,00\n:61:261202RC5,00NTRFNONREF\n:62F:C261202PLN5,00\n-}";
        var w = Ok(new Mt940StatementParser().Parsuj(Utf8(plik), new ParserOptions(null)));
        w.SaldoPoczatkowe.ShouldBe(-10m);
        w.Transakcje.Single().Kwota.ShouldBe(-5m);
    }

    [Theory]
    [InlineData("")]
    [InlineData("to nie jest mt940")]
    [InlineData(":20:X\n:60F:C261301PLN1,00\n")]
    [InlineData(":20:X\n:61:cos zlego\n")]
    [InlineData(":20:X\n:25:PL61109010140000071219812874\n:60F:C261201PLN1,00\n:61:261202D5,00NTRFNONREF\n:25:PL27114020040000300201355387\n")]
    public void Mt940_odrzuca_niepoprawne_wejscie(string tresc)
    {
        var r = new Mt940StatementParser().Parsuj(Utf8(tresc), new ParserOptions(null));
        r.IsFailure.ShouldBeTrue();
        r.Error.Code.ShouldBe("wyciagi.parsowanie");
    }

    // ---------- camt.053 ----------

    private const string Camt = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.02">
          <BkToCstmrStmt>
            <Stmt>
              <Acct><Id><IBAN>PL61109010140000071219812874</IBAN></Id><Ccy>PLN</Ccy></Acct>
              <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="PLN">1000.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-01</Dt></Dt></Bal>
              <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="PLN">1149.50</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-03</Dt></Dt></Bal>
              <Ntry>
                <Amt Ccy="PLN">100.50</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts>
                <BookgDt><Dt>2026-12-02</Dt></BookgDt><ValDt><Dt>2026-12-02</Dt></ValDt><AcctSvcrRef>REF-1</AcctSvcrRef>
                <NtryDtls><TxDtls>
                  <RltdPties><Cdtr><Nm>ACME SP Z OO</Nm></Cdtr><CdtrAcct><Id><IBAN>PL27114020040000300201355387</IBAN></Id></CdtrAcct></RltdPties>
                  <RmtInf><Ustrd>Faktura 1/2026</Ustrd><Ustrd>za uslugi</Ustrd></RmtInf>
                </TxDtls></NtryDtls>
              </Ntry>
              <Ntry>
                <Amt Ccy="PLN">250.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Sts>BOOK</Sts>
                <BookgDt><Dt>2026-12-03</Dt></BookgDt>
                <NtryDtls><TxDtls>
                  <Refs><EndToEndId>E2E-1</EndToEndId></Refs>
                  <RltdPties><Dbtr><Nm>Jan Kowalski</Nm></Dbtr></RltdPties>
                </TxDtls></NtryDtls>
                <AddtlNtryInf>Wplata</AddtlNtryInf>
              </Ntry>
            </Stmt>
          </BkToCstmrStmt>
        </Document>
        """;

    [Fact]
    public void Camt053_parsuje_salda_wpisy_i_kontrahentow()
    {
        var p = new Camt053StatementParser();
        p.CzyObsluguje(Encoding.UTF8.GetBytes(Camt)).ShouldBeTrue();
        var w = Ok(p.Parsuj(Utf8(Camt), new ParserOptions(null)));

        w.NumerRachunku.ShouldBe(Iban);
        w.Waluta.ShouldBe("PLN");
        w.SaldoPoczatkowe.ShouldBe(1000m);
        w.SaldoKoncowe.ShouldBe(1149.50m);
        w.Transakcje.Count.ShouldBe(2);
        w.Transakcje[0].Kwota.ShouldBe(-100.50m);
        w.Transakcje[0].KontrahentNazwa.ShouldBe("ACME SP Z OO");
        w.Transakcje[0].KontrahentIban.ShouldBe("PL27114020040000300201355387");
        w.Transakcje[0].Tytul.ShouldBe("Faktura 1/2026 za uslugi");
        w.Transakcje[0].Referencja.ShouldBe("REF-1");
        w.Transakcje[0].SaldoPo.ShouldBe(899.50m);
        w.Transakcje[1].Kwota.ShouldBe(250m);
        w.Transakcje[1].KontrahentNazwa.ShouldBe("Jan Kowalski");
        w.Transakcje[1].Tytul.ShouldBe("Wplata");
        w.Transakcje[1].Referencja.ShouldBe("E2E-1");
        w.Transakcje[1].SaldoPo.ShouldBe(1149.50m);
    }

    [Fact]
    public void Camt053_rozbija_wpis_zbiorczy_i_odwraca_znak_przy_storno()
    {
        const string xml = """
            <Document><BkToCstmrStmt><Stmt>
              <Ntry><Amt Ccy="PLN">30.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><BookgDt><Dt>2026-12-02</Dt></BookgDt>
                <NtryDtls>
                  <TxDtls><Amt Ccy="PLN">10.00</Amt><RltdPties><Cdtr><Nm>A</Nm></Cdtr></RltdPties></TxDtls>
                  <TxDtls><Amt Ccy="PLN">20.00</Amt><RltdPties><Cdtr><Nm>B</Nm></Cdtr></RltdPties></TxDtls>
                </NtryDtls></Ntry>
              <Ntry><Amt Ccy="PLN">5.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><RvslInd>true</RvslInd><BookgDt><Dt>2026-12-03</Dt></BookgDt></Ntry>
            </Stmt></BkToCstmrStmt></Document>
            """;
        var w = Ok(new Camt053StatementParser().Parsuj(Utf8(xml), new ParserOptions(null)));
        w.Transakcje.Select(t => t.Kwota).ShouldBe([-10m, -20m, -5m]);
        w.Transakcje[0].KontrahentNazwa.ShouldBe("A");
    }

    [Fact]
    public void Camt053_blokuje_encje_zewnetrzne_i_dtd()
    {
        const string xxe = "<?xml version=\"1.0\"?><!DOCTYPE d [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><Document><BkToCstmrStmt><Stmt><Ntry><Amt Ccy=\"PLN\">1</Amt><CdtDbtInd>CRDT</CdtDbtInd><AddtlNtryInf>&x;</AddtlNtryInf><BookgDt><Dt>2026-12-02</Dt></BookgDt></Ntry></Stmt></BkToCstmrStmt></Document>";
        var r = new Camt053StatementParser().Parsuj(Utf8(xxe), new ParserOptions(null));
        r.IsFailure.ShouldBeTrue();
        r.Error.Code.ShouldBe("wyciagi.parsowanie");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<a><b></a>")]
    [InlineData("<Document><BkToCstmrStmt/></Document>")]
    [InlineData("<Document><Stmt><Ntry><Amt>abc</Amt><CdtDbtInd>CRDT</CdtDbtInd></Ntry></Stmt></Document>")]
    public void Camt053_odrzuca_niepoprawne_wejscie(string xml) =>
        new Camt053StatementParser().Parsuj(Utf8(xml), new ParserOptions(null)).IsFailure.ShouldBeTrue();

    // ---------- CSV ----------

    private static MapowanieCsv Profil(Func<MapowanieCsv, MapowanieCsv>? zmiana = null)
    {
        var bazowy = new MapowanieCsv
        {
            Separator = ';', FormatDaty = "dd.MM.yyyy", SeparatorDziesietny = ',', KolumnaDataKsiegowania = "Data", KolumnaKwota = "Kwota", KolumnaKontrahent = "Kontrahent",
            KolumnaIban = "Rachunek", KolumnyTytulu = ["Tytul", "Opis"], KolumnaReferencja = "Ref", KolumnaSaldo = "Saldo",
        };
        return zmiana?.Invoke(bazowy) ?? bazowy;
    }

    private const string Csv = "Data;Kwota;Kontrahent;Rachunek;Tytul;Opis;Ref;Saldo\r\n02.12.2026;-1 100,50;\"ACME; SP. Z O.O.\";27 1140 2004 0000 3002 0135 5387;Faktura 1;\"za \"\"uslugi\"\"\";R1;899,50\r\n03.12.2026;250,00;Jan;;Wplata;;R2;1149,50\r\n";

    [Fact]
    public void Csv_wedlug_profilu_parsuje_cudzyslowy_kwoty_i_salda()
    {
        var w = Ok(new CsvStatementParser().Parsuj(Utf8(Csv), new ParserOptions(Profil())));
        w.Transakcje.Count.ShouldBe(2);
        var t = w.Transakcje[0];
        t.DataKsiegowania.ShouldBe(new DateOnly(2026, 12, 2));
        t.Kwota.ShouldBe(-1100.50m);
        t.KontrahentNazwa.ShouldBe("ACME; SP. Z O.O.");
        t.KontrahentIban.ShouldBe("PL27114020040000300201355387");
        t.Tytul.ShouldBe("Faktura 1 za \"uslugi\"");
        t.Referencja.ShouldBe("R1");
        t.SaldoPo.ShouldBe(899.50m);
        w.Transakcje[1].KontrahentIban.ShouldBeNull();
        w.OkresOd.ShouldBe(new DateOnly(2026, 12, 2));
        w.OkresDo.ShouldBe(new DateOnly(2026, 12, 3));
    }

    [Fact]
    public void Csv_obciazenia_i_uznania_w_osobnych_kolumnach_bez_naglowka_i_z_pominieciem_wierszy()
    {
        var profil = new MapowanieCsv
        {
            Separator = ',', MaNaglowek = false, PominWierszy = 1, FormatDaty = "yyyy-MM-dd", SeparatorDziesietny = '.', KolumnaDataKsiegowania = "#1", KolumnaObciazenia = "#2", KolumnaUznania = "#3",
            KolumnyTytulu = ["#4"],
        };
        var w = Ok(new CsvStatementParser().Parsuj(Utf8("metadane banku\n2026-12-02,12.50,,Oplata\n2026-12-03,,1,000.25,Wplyw\n".Replace("1,000.25", "1000.25", StringComparison.Ordinal)), new ParserOptions(profil)));
        w.Transakcje.Select(t => t.Kwota).ShouldBe([-12.50m, 1000.25m]);
        w.Transakcje[1].Tytul.ShouldBe("Wplyw");
    }

    [Fact]
    public void Csv_kodowanie_windows1250()
    {
        var bajty = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1250)!.GetBytes("Data;Kwota;Tytul\n02.12.2026;1,00;Zażółć gęślą jaźń\n");
        var profil = Profil(p => p with { Kodowanie = "windows-1250", KolumnaKontrahent = null, KolumnaIban = null, KolumnyTytulu = ["Tytul"], KolumnaReferencja = null, KolumnaSaldo = null });
        Ok(new CsvStatementParser().Parsuj(bajty, new ParserOptions(profil))).Transakcje.Single().Tytul.ShouldBe("Zażółć gęślą jaźń");
    }

    [Fact]
    public void Csv_formuly_sa_tylko_tekstem()
    {
        var profil = Profil(p => p with { KolumnaIban = null, KolumnaSaldo = null });
        var w = Ok(new CsvStatementParser().Parsuj(Utf8("Data;Kwota;Kontrahent;Tytul;Opis;Ref\n02.12.2026;1,00;=HYPERLINK(\"http://x\");+cmd|' /C calc'!A0;@SUM(1);-2\n"), new ParserOptions(profil)));
        w.Transakcje.Single().KontrahentNazwa.ShouldStartWith("=HYPERLINK");
    }

    [Theory]
    [InlineData("Data;Kwota\n32.13.2026;1,00\n", "data")]
    [InlineData("Data;Kwota\n02.12.2026;abc\n", "kwota")]
    [InlineData("Data;Cos\n02.12.2026;1,00\n", "kolumn")]
    public void Csv_zglasza_bledy_z_numerem_wiersza(string tresc, string fragment)
    {
        var profil = Profil(p => p with { KolumnaKontrahent = null, KolumnaIban = null, KolumnyTytulu = [], KolumnaReferencja = null, KolumnaSaldo = null });
        var r = new CsvStatementParser().Parsuj(Utf8(tresc), new ParserOptions(profil));
        r.IsFailure.ShouldBeTrue();
        r.Error.Message.ShouldContain(fragment, Case.Insensitive);
    }

    [Fact]
    public void Csv_wymaga_profilu_i_ogranicza_rozmiar()
    {
        new CsvStatementParser().Parsuj(Utf8("a"), new ParserOptions(null)).IsFailure.ShouldBeTrue();
        var profil = Profil(p => p with { KolumnaKontrahent = null, KolumnaIban = null, KolumnyTytulu = [], KolumnaReferencja = null, KolumnaSaldo = null });
        new CsvStatementParser().Parsuj(Utf8("Data;Kwota\n" + new string('x', 5000) + ";1\n"), new ParserOptions(profil)).IsFailure.ShouldBeTrue();
        new CsvStatementParser().Parsuj(Utf8("Data;Kwota\n" + string.Concat(Enumerable.Repeat("02.12.2026;1,00\n", 50_100))), new ParserOptions(profil)).IsFailure.ShouldBeTrue();
    }

    // ---------- Fuzz (deterministyczny) ----------

    [Fact]
    public void Parsery_nie_rzucaja_wyjatkow_na_losowych_i_uszkodzonych_danych()
    {
        var rnd = new Random(11_002);
        IStatementParser[] parsery = [new Mt940StatementParser(), new Camt053StatementParser(), new CsvStatementParser()];
        var profil = new ParserOptions(Profil());
        string[] ziarna = [Mt940, Camt, Csv];
        for (var i = 0; i < 3000; i++)
        {
            var bajty = rnd.Next(3) == 0
                ? RandomBytes(rnd, rnd.Next(0, 400))
                : Mutuj(Encoding.UTF8.GetBytes(ziarna[rnd.Next(ziarna.Length)]), rnd);
            foreach (var parser in parsery)
            {
                var wynik = parser.Parsuj(bajty, profil);
                if (wynik.IsSuccess)
                {
                    wynik.Value.Transakcje.ShouldAllBe(t => Math.Abs(t.Kwota) < 1_000_000_000_000m);
                }
            }
        }
    }

    private static byte[] RandomBytes(Random rnd, int n)
    {
        var b = new byte[n];
        rnd.NextBytes(b);
        return b;
    }

    private static byte[] Mutuj(byte[] zrodlo, Random rnd)
    {
        var kopia = (byte[])zrodlo.Clone();
        for (var m = rnd.Next(1, 12); m > 0 && kopia.Length > 0; m--)
        {
            switch (rnd.Next(3))
            {
                case 0:
                    kopia[rnd.Next(kopia.Length)] = (byte)rnd.Next(256);
                    break;
                case 1:
                    kopia = [.. kopia.Take(rnd.Next(kopia.Length))];
                    break;
                default:
                    var poz = rnd.Next(kopia.Length);
                    kopia = [.. kopia.Take(poz), .. kopia.Skip(poz + rnd.Next(1, 10))];
                    break;
            }
        }

        return kopia;
    }
}
