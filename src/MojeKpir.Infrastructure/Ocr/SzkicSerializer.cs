using System.Text.Json;
using MojeKpir.Application.Ocr;

namespace MojeKpir.Infrastructure.Ocr;

/// <summary>Serializacja szkicu dokumentu do JSON (zapis szyfrowany kopertowo w <c>ocr_zadania</c>).</summary>
internal sealed class SzkicSerializer : ISzkicSerializer
{
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    public string Serializuj(SzkicDokumentu szkic) => JsonSerializer.Serialize(szkic, Opcje);

    public SzkicDokumentu? Deserializuj(string json) => JsonSerializer.Deserialize<SzkicDokumentu>(json, Opcje);
}
