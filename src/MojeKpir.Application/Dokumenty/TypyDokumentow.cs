using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Kierunek dokumentu w rejestrze typów (SPEC 8.4).</summary>
public enum KierunekDokumentu
{
    Sprzedaz = 1,
    Zakup = 2,
}

/// <summary>
/// Definicja typu dokumentu (rejestr SPEC 8.4, ADR-073): nowy typ = nowa klasa (rdzeń, moduł lub plugin), bez edycji istniejących.
/// <see cref="Agregat"/> wskazuje, który agregat obsługuje dokument (w 05a-2: <c>Faktura</c>). Etykieta to klucz tłumaczenia.
/// </summary>
public interface IDocumentTypeDefinition
{
    string Kod { get; }

    string NazwaKlucz { get; }

    KierunekDokumentu Kierunek { get; }

    string Agregat { get; }

    /// <summary>Czy dokument podlega KSeF (wysyłka w 06a); w 05a-2 tylko informacja.</summary>
    bool CzyKsef { get; }

    /// <summary>Czy dokument jest księgowany (auto-księgowanie 07a-2 — luka O-05a2-2).</summary>
    bool CzyKsiegowany { get; }
}

public static class AgregatyDokumentow
{
    public const string Faktura = "Faktura";
    public const string KorektaFaktury = "KorektaFaktury";
    public const string FakturaZaliczkowa = "FakturaZaliczkowa";
    public const string FakturaKoncowa = "FakturaKoncowa";
    public const string Proforma = "Proforma";

    /// <summary>Rodzaj dokumentu agregatu <see cref="Domain.Dokumenty.Faktura"/> dla wartości z rejestru typów; <c>null</c> — typ obsługuje inny agregat lub korekta.</summary>
    public static RodzajFaktury? RodzajFaktury(string agregat) => agregat switch
    {
        Faktura => Domain.Dokumenty.RodzajFaktury.Podstawowa,
        FakturaZaliczkowa => Domain.Dokumenty.RodzajFaktury.Zaliczkowa,
        FakturaKoncowa => Domain.Dokumenty.RodzajFaktury.Koncowa,
        Proforma => Domain.Dokumenty.RodzajFaktury.Proforma,
        _ => null,
    };

    /// <summary>Czy dokumenty typu są przechowywane jako faktury (lista i filtr faktur).</summary>
    public static bool JestFaktura(string agregat) => agregat == KorektaFaktury || RodzajFaktury(agregat) is not null;
}

/// <summary>Faktura VAT sprzedaży krajowej w PLN (art. 106e ustawy o VAT).</summary>
internal sealed class FakturaVatTypDokumentu : IDocumentTypeDefinition
{
    public const string KodTypu = "FV";

    public string Kod => KodTypu;

    public string NazwaKlucz => "dokument.typ.FV";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => AgregatyDokumentow.Faktura;

    public bool CzyKsef => true;

    public bool CzyKsiegowany => true;
}

/// <summary>Rejestr typów dokumentów (zduplikowany kod to błąd startu).</summary>
public sealed class RejestrTypowDokumentow
{
    private readonly Dictionary<string, IDocumentTypeDefinition> _byKod;

    public RejestrTypowDokumentow(IEnumerable<IDocumentTypeDefinition> typy)
    {
        ArgumentNullException.ThrowIfNull(typy);
        _byKod = new Dictionary<string, IDocumentTypeDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var typ in typy)
        {
            if (!_byKod.TryAdd(typ.Kod, typ))
            {
                throw new InvalidOperationException($"Duplikat typu dokumentu '{typ.Kod}'.");
            }
        }
    }

    public IReadOnlyCollection<IDocumentTypeDefinition> Wszystkie => [.. _byKod.Values.OrderBy(t => t.Kod, StringComparer.Ordinal)];

    public IDocumentTypeDefinition? Znajdz(string? kod) => kod is not null && _byKod.TryGetValue(kod.Trim(), out var t) ? t : null;
}

public sealed record TypDokumentuDto(string Kod, string Nazwa, string Kierunek, string Agregat, bool CzyKsef, bool CzyKsiegowany);

[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record ListaTypowDokumentow : IQuery<IReadOnlyList<TypDokumentuDto>>, ITenantScoped;

internal sealed class ListaTypowDokumentowHandler(RejestrTypowDokumentow rejestr, Tlumaczenia.ITranslator translator)
    : IRequestHandler<ListaTypowDokumentow, Result<IReadOnlyList<TypDokumentuDto>>>
{
    public Task<Result<IReadOnlyList<TypDokumentuDto>>> Handle(ListaTypowDokumentow request, CancellationToken cancellationToken)
    {
        IReadOnlyList<TypDokumentuDto> lista = [.. rejestr.Wszystkie.Select(t =>
            new TypDokumentuDto(t.Kod, translator.T(t.NazwaKlucz), t.Kierunek.ToString(), t.Agregat, t.CzyKsef, t.CzyKsiegowany))];
        return Task.FromResult(Result<IReadOnlyList<TypDokumentuDto>>.Success(lista));
    }
}
