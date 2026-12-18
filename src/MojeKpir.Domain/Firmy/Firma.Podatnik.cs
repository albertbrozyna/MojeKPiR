using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Firmy;

/// <summary>Dane podatnika (osoby fizycznej) wymagane w nagłówkach deklaracji i plików JPK — BACKLOG O-07c-1.</summary>
public sealed partial class Firma
{
    public const int MaksymalnaDlugoscImienia = 30;
    public const int MaksymalnaDlugoscNazwiska = 81;

    public string? PodatnikImie { get; private set; }

    public string? PodatnikNazwisko { get; private set; }

    public DateOnly? PodatnikDataUrodzenia { get; private set; }

    /// <summary>Kod urzędu skarbowego (cztery cyfry) — właściwy dla złożenia deklaracji/JPK.</summary>
    public string? KodUrzeduSkarbowego { get; private set; }

    /// <summary>Czy komplet danych podatnika do nagłówka JPK jest uzupełniony.</summary>
    public bool DanePodatnikaKompletne =>
        PodatnikImie is not null && PodatnikNazwisko is not null && PodatnikDataUrodzenia is not null && KodUrzeduSkarbowego is not null;

    public Result UstawDanePodatnika(string? imie, string? nazwisko, DateOnly? dataUrodzenia, string? kodUrzedu)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var i = imie?.Trim();
        var n = nazwisko?.Trim();
        var k = kodUrzedu?.Trim();
        if (string.IsNullOrEmpty(i) || i.Length > MaksymalnaDlugoscImienia)
        {
            bledy["imie"] = [$"Imię jest wymagane (najwyżej {MaksymalnaDlugoscImienia} znaków)."];
        }

        if (string.IsNullOrEmpty(n) || n.Length > MaksymalnaDlugoscNazwiska)
        {
            bledy["nazwisko"] = [$"Nazwisko jest wymagane (najwyżej {MaksymalnaDlugoscNazwiska} znaków)."];
        }

        if (dataUrodzenia is not { } d || d.Year is < 1900 or > 2050)
        {
            bledy["dataUrodzenia"] = ["Data urodzenia jest wymagana (lata 1900–2050)."];
        }

        if (string.IsNullOrEmpty(k) || !KodUrzeduRegex().IsMatch(k))
        {
            bledy["kodUrzedu"] = ["Kod urzędu skarbowego: cztery cyfry."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("firma.podatnik_niepoprawny", "Dane podatnika są niepoprawne.", bledy);
        }

        PodatnikImie = i;
        PodatnikNazwisko = n;
        PodatnikDataUrodzenia = dataUrodzenia;
        KodUrzeduSkarbowego = k;
        Raise(new DaneFirmyZmienione(TenantId.Value));
        return Result.Success();
    }

    [GeneratedRegex("^[0-9]{4}$")]
    private static partial Regex KodUrzeduRegex();
}
