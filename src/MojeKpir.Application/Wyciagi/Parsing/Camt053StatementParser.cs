using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Wyciagi.Parsing;

/// <summary>
/// Parser ISO 20022 camt.053 (BkToCstmrStmt) oparty wyłącznie o System.Xml: DTD zabronione, brak rozwiązywania zewnętrznych zasobów, limit rozmiaru.
/// Parsowanie jest „permisywne”: elementy rozpoznawane po nazwie lokalnej (dowolna wersja przestrzeni nazw .001.02–.001.08), wymagane tylko Stmt/Ntry/Amt/CdtDbtInd/data.
/// Kontrahent to dłużnik (uznanie) albo wierzyciel (obciążenie); <c>RvslInd=true</c> odwraca znak. Źródło: ISO 20022 camt.053 (V-19 — warianty bankowe do weryfikacji).
/// </summary>
public sealed class Camt053StatementParser : IStatementParser
{
    private const int MaksZnakowDokumentu = 20_000_000;

    public string Kod => "camt053";

    public string Nazwa => "ISO 20022 camt.053 (XML)";

    public bool WymagaProfilu => false;

    public bool CzyObsluguje(ReadOnlySpan<byte> poczatek)
    {
        var t = System.Text.Encoding.UTF8.GetString(poczatek[..Math.Min(poczatek.Length, 4096)]);
        return t.Contains("camt.053", StringComparison.Ordinal) || (t.Contains("<Document", StringComparison.Ordinal) && t.Contains("BkToCstmrStmt", StringComparison.Ordinal));
    }

    public Result<ParsedStatement> Parsuj(ReadOnlyMemory<byte> tresc, ParserOptions options)
    {
        XDocument doc;
        try
        {
            var ustawienia = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaksZnakowDokumentu,
                MaxCharactersFromEntities = 0,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            using var strumien = new MemoryStream(tresc.ToArray(), false);
            using var reader = XmlReader.Create(strumien, ustawienia);
            doc = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return ParserSupport.Blad("Plik nie jest poprawnym dokumentem XML camt.053.");
        }

        var wyciagi = Potomkowie(doc.Root!, "Stmt").ToList();
        if (wyciagi.Count == 0)
        {
            return ParserSupport.Blad("Dokument nie zawiera wyciągów (element Stmt).");
        }

        var transakcje = new List<ParsedTransaction>();
        var ostrz = new List<string>();
        string? rachunek = null;
        string? waluta = null;
        decimal? otwarcie = null;
        decimal? zamkniecie = null;
        foreach (var stmt in wyciagi)
        {
            var konto = Potomek(Potomek(stmt, "Acct"), "Id");
            var numer = ParserSupport.NormalizujRachunek(Tekst(Potomek(konto, "IBAN")) ?? Tekst(Potomek(Potomek(konto, "Othr"), "Id")));
            if (rachunek is not null && numer is not null && numer != rachunek)
            {
                return ParserSupport.Blad("Plik zawiera wyciągi różnych rachunków.");
            }

            rachunek ??= numer;
            var walutaKonta = Atrybut(Potomek(stmt, "Acct"), "Ccy") ?? Tekst(Potomek(Potomek(stmt, "Acct"), "Ccy"));
            decimal? otw = null;
            decimal? zam = null;
            foreach (var bal in stmt.Elements().Where(e => e.Name.LocalName == "Bal"))
            {
                var kod = Tekst(Potomek(Potomek(Potomek(bal, "Tp"), "CdOrPrtry"), "Cd"));
                var kwota = Kwota(bal)?.Kwota;
                if (kwota is null)
                {
                    return ParserSupport.Blad("Niepoprawne saldo w wyciągu.");
                }

                waluta ??= Atrybut(Potomek(bal, "Amt"), "Ccy");
                if (kod is "OPBD" or "PRCD")
                {
                    otw ??= kwota;
                }
                else if (kod is "CLBD")
                {
                    zam = kwota;
                }
            }

            if (otw is not null && zamkniecie is not null && otwarcie is not null && otw != zamkniecie)
            {
                ostrz.Add("Saldo początkowe kolejnego wyciągu w pliku nie równa się saldu końcowemu poprzedniego.");
            }

            otwarcie ??= otw;
            zamkniecie = zam ?? zamkniecie;
            waluta ??= walutaKonta;

            foreach (var ntry in stmt.Elements().Where(e => e.Name.LocalName == "Ntry"))
            {
                var status = Tekst(Potomek(ntry, "Sts")) ?? Tekst(Potomek(Potomek(ntry, "Sts"), "Cd"));
                if (status is "PDNG" or "INFO")
                {
                    continue;
                }

                var wynik = Wpis(ntry);
                if (wynik.IsFailure)
                {
                    return wynik.Error;
                }

                transakcje.AddRange(wynik.Value);
            }
        }

        // Saldo po operacji — wyliczone ciągiem od salda początkowego (camt nie niesie salda per wpis).
        if (otwarcie is not null)
        {
            var biezace = otwarcie.Value;
            for (var i = 0; i < transakcje.Count; i++)
            {
                biezace += transakcje[i].Kwota;
                transakcje[i] = transakcje[i] with { SaldoPo = biezace };
            }
        }

        var daty = transakcje.Select(t => t.DataKsiegowania).ToList();
        return new ParsedStatement(rachunek, waluta, daty.Count == 0 ? null : daty.Min(), daty.Count == 0 ? null : daty.Max(), otwarcie, zamkniecie, transakcje, ostrz);
    }

    private static Result<List<ParsedTransaction>> Wpis(XElement ntry)
    {
        var kwotaWpisu = Kwota(ntry);
        var data = Data(Potomek(ntry, "BookgDt")) ?? Data(Potomek(ntry, "ValDt"));
        if (kwotaWpisu is null || data is null)
        {
            return ParserSupport.Blad("Wpis bez poprawnej kwoty, znaku lub daty księgowania.");
        }

        var dataWartosci = Data(Potomek(ntry, "ValDt"));
        var odwrocony = string.Equals(Tekst(Potomek(ntry, "RvslInd")), "true", StringComparison.OrdinalIgnoreCase);
        var walutaWpisu = Atrybut(Potomek(ntry, "Amt"), "Ccy");
        var refWpisu = Tekst(Potomek(ntry, "AcctSvcrRef"));
        var szczegoly = Potomek(ntry, "NtryDtls");
        var transakcjeSzczegolowe = szczegoly is null ? [] : szczegoly.Elements().Where(e => e.Name.LocalName == "TxDtls").ToList();

        // Wpis zbiorczy: każda pozycja ma własną kwotę (TxDtls/Amt) i ich suma zgadza się z wpisem — rozbijamy na transakcje.
        if (transakcjeSzczegolowe.Count > 1 && transakcjeSzczegolowe.All(t => KwotaPozycji(t) is not null))
        {
            var pozycje = transakcjeSzczegolowe.Select(t => (T: t, K: KwotaPozycji(t)!.Value)).ToList();
            if (pozycje.Sum(p => p.K) == Math.Abs(kwotaWpisu.Value.Kwota))
            {
                return pozycje.Select(p => Zbuduj(p.T, ntry, data.Value, dataWartosci, odwrocony, walutaWpisu, refWpisu, kwotaWpisu.Value.Uznanie, p.K)).ToList();
            }
        }

        return new List<ParsedTransaction> { Zbuduj(transakcjeSzczegolowe.FirstOrDefault(), ntry, data.Value, dataWartosci, odwrocony, walutaWpisu, refWpisu, kwotaWpisu.Value.Uznanie, Math.Abs(kwotaWpisu.Value.Kwota)) };
    }

    private static ParsedTransaction Zbuduj(
        XElement? tx, XElement ntry, DateOnly data, DateOnly? dataWartosci, bool odwrocony, string? waluta, string? refWpisu, bool uznanie, decimal kwotaBezZnaku)
    {
        var rzeczywiscieUznanie = uznanie ^ odwrocony;
        var strona = rzeczywiscieUznanie ? "Dbtr" : "Cdtr";
        var rltd = Potomek(tx, "RltdPties");
        var nazwa = Tekst(Potomek(Potomek(rltd, strona), "Nm")) ?? Tekst(Potomek(Potomek(Potomek(rltd, strona), "Pty"), "Nm"));
        var kontoStrony = Potomek(Potomek(Potomek(rltd, strona + "Acct"), "Id"), "IBAN") ?? Potomek(Potomek(Potomek(Potomek(rltd, strona + "Acct"), "Id"), "Othr"), "Id");
        var tytul = string.Join(' ', Potomkowie(Potomek(tx, "RmtInf"), "Ustrd").Select(Tekst).Where(s => !string.IsNullOrWhiteSpace(s)));
        if (tytul.Length == 0)
        {
            tytul = Tekst(Potomek(tx, "AddtlTxInf")) ?? Tekst(Potomek(ntry, "AddtlNtryInf")) ?? string.Empty;
        }

        var e2e = Tekst(Potomek(Potomek(tx, "Refs"), "EndToEndId"));
        var referencja = refWpisu ?? Tekst(Potomek(Potomek(tx, "Refs"), "AcctSvcrRef")) ?? (string.Equals(e2e, "NOTPROVIDED", StringComparison.OrdinalIgnoreCase) ? null : e2e);
        return new ParsedTransaction(
            data, dataWartosci, rzeczywiscieUznanie ? kwotaBezZnaku : -kwotaBezZnaku, waluta, nazwa, ParserSupport.NormalizujRachunek(Tekst(kontoStrony)) ?? Tekst(kontoStrony),
            tytul.Length == 0 ? null : tytul, referencja, null);
    }

    private static decimal? KwotaPozycji(XElement tx)
    {
        var amt = tx.Elements().FirstOrDefault(e => e.Name.LocalName == "Amt") ?? Potomek(Potomek(Potomek(tx, "AmtDtls"), "TxAmt"), "Amt");
        return amt is not null && decimal.TryParse(amt.Value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k) && k > 0 ? k : null;
    }

    /// <summary>Kwota elementu (Amt + CdtDbtInd): ze znakiem (obciążenie ujemne) i flagą uznania.</summary>
    private static (decimal Kwota, bool Uznanie)? Kwota(XElement element)
    {
        var amt = Potomek(element, "Amt");
        var znak = Tekst(Potomek(element, "CdtDbtInd"));
        if (amt is null || znak is not ("CRDT" or "DBIT") || !decimal.TryParse(amt.Value.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k) || k < 0 || k >= 1_000_000_000_000m)
        {
            return null;
        }

        return (znak == "CRDT" ? k : -k, znak == "CRDT");
    }

    private static DateOnly? Data(XElement? element)
    {
        var tekst = Tekst(Potomek(element, "Dt")) ?? Tekst(Potomek(element, "DtTm"));
        if (tekst is null || tekst.Length < 10)
        {
            return null;
        }

        return DateOnly.TryParseExact(tekst[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static XElement? Potomek(XElement? rodzic, string nazwa) => rodzic?.Elements().FirstOrDefault(e => e.Name.LocalName == nazwa);

    private static IEnumerable<XElement> Potomkowie(XElement? rodzic, string nazwa) =>
        rodzic is null ? [] : rodzic.Descendants().Where(e => e.Name.LocalName == nazwa);

    private static string? Tekst(XElement? e) => string.IsNullOrWhiteSpace(e?.Value) ? null : e.Value.Trim();

    private static string? Atrybut(XElement? e, string nazwa) => e?.Attributes().FirstOrDefault(a => a.Name.LocalName == nazwa)?.Value;
}
