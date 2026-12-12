using System.Text.Json.Nodes;
using MojeKpir.Mcp.Abstractions;

namespace MojeKpir.Mcp.Tools;

/// <summary>attachment_upload: przesłanie załącznika (nowy albo nowa wersja) z contentBase64 lub ścieżki z dozwolonego katalogu, z limitem rozmiaru.</summary>
public sealed class AttachmentUploadToolProvider : IMcpToolProvider
{
    public IEnumerable<IMcpTool> GetTools(McpToolBuildContext context) => [new AttachmentUploadTool()];

    private sealed class AttachmentUploadTool : IMcpTool
    {
        public McpToolDescriptor Descriptor { get; } = new(
            "attachment_upload",
            "Przesłanie załącznika",
            "Przesyła plik jako załącznik właściciela (wlascicielTyp + wlascicielId) albo jako nową wersję istniejącego (attachmentId). Treść: contentBase64 ALBO path (tylko z katalogów Mcp:UploadRoots). Typ pliku jest wykrywany po sygnaturze po stronie API; skaner AV i limity obowiązują.",
            ToolSupport.Schema(
                [
                    ("wlascicielTyp", "string", "Kod typu właściciela (np. 'kontrahent'). Wymagany dla nowego załącznika."),
                    ("wlascicielId", "string", "UUID właściciela. Wymagany dla nowego załącznika."),
                    ("attachmentId", "string", "UUID istniejącego załącznika — wtedy dodaje nową wersję."),
                    ("fileName", "string", "Nazwa pliku (tylko do wyświetlania)."),
                    ("contentType", "string", "Zgłaszany typ MIME (API i tak wykrywa typ po sygnaturze)."),
                    ("contentBase64", "string", "Treść pliku w base64 (limit Mcp:MaxUploadBytes)."),
                    ("path", "string", "Ścieżka pliku lokalnego z katalogu dozwolonego w Mcp:UploadRoots (alternatywa dla contentBase64)."),
                ],
                "fileName"),
            McpToolKind.Write,
            ["POST /zalaczniki", "POST /zalaczniki/{id}/wersje"]);

        public async ValueTask<McpToolResult> InvokeAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var fileName = (string?)arguments["fileName"];
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName.AsSpan().ContainsAny(['/', '\\', '\0']))
            {
                return McpToolResult.Error("fileName jest wymagany (max 255 znaków, bez separatorów ścieżki).");
            }

            var content = await LoadContentAsync(arguments, context, cancellationToken);
            if (content.Error is not null)
            {
                return McpToolResult.Error(content.Error);
            }

            var contentType = (string?)arguments["contentType"] ?? "application/octet-stream";
            var attachmentId = (string?)arguments["attachmentId"];
            if (attachmentId is not null)
            {
                return Guid.TryParse(attachmentId, out var id)
                    ? ToolSupport.FromResponse(await context.Api.SendMultipartAsync($"/zalaczniki/{id:D}/wersje", new Dictionary<string, string>(), "plik", fileName, contentType, content.Bytes!, cancellationToken))
                    : McpToolResult.Error("attachmentId musi być UUID.");
            }

            var ownerType = (string?)arguments["wlascicielTyp"];
            if (string.IsNullOrWhiteSpace(ownerType) || !Guid.TryParse((string?)arguments["wlascicielId"], out var ownerId))
            {
                return McpToolResult.Error("Dla nowego załącznika podaj wlascicielTyp i wlascicielId (UUID) albo attachmentId dla nowej wersji.");
            }

            // API wymaga pól właściciela przed plikiem (ADR-049) — klient multipart zachowuje kolejność dodawania.
            var fields = new Dictionary<string, string> { ["wlascicielTyp"] = ownerType, ["wlascicielId"] = ownerId.ToString("D") };
            return ToolSupport.FromResponse(await context.Api.SendMultipartAsync("/zalaczniki", fields, "plik", fileName, contentType, content.Bytes!, cancellationToken));
        }

        private static async Task<(byte[]? Bytes, string? Error)> LoadContentAsync(JsonObject arguments, McpToolContext context, CancellationToken cancellationToken)
        {
            var base64 = (string?)arguments["contentBase64"];
            var path = (string?)arguments["path"];
            if ((base64 is null) == (path is null))
            {
                return (null, "Podaj dokładnie jedno z: contentBase64, path.");
            }

            var limit = context.Options.MaxUploadBytes;
            if (base64 is not null)
            {
                if (base64.Length / 4L * 3 > limit + 3)
                {
                    return (null, $"Plik przekracza limit {limit} bajtów (Mcp:MaxUploadBytes).");
                }

                var buffer = new byte[(base64.Length / 4 * 3) + 3];
                return Convert.TryFromBase64String(base64, buffer, out var written) && written <= limit
                    ? (buffer[..written], null)
                    : (null, $"contentBase64 jest niepoprawne albo przekracza limit {limit} bajtów.");
            }

            var resolved = ResolveAllowedPath(path!, context.Options.UploadRoots);
            if (resolved is null)
            {
                return (null, "Ścieżka spoza Mcp:UploadRoots (przesyłanie z dysku jest domyślnie wyłączone). Użyj contentBase64.");
            }

            var info = new FileInfo(resolved);
            if (!info.Exists)
            {
                return (null, "Plik nie istnieje.");
            }

            if (info.Length > limit)
            {
                return (null, $"Plik przekracza limit {limit} bajtów (Mcp:MaxUploadBytes).");
            }

            return (await File.ReadAllBytesAsync(resolved, cancellationToken), null);
        }

        /// <summary>Rozwiązuje dowiązania symboliczne na KAŻDYM segmencie ścieżki (nie tylko na pliku końcowym) — dowiązany katalog nie pozwala wyjść poza korzeń.</summary>
        private static string RealPath(string fullPath)
        {
            var current = Path.GetPathRoot(fullPath) ?? string.Empty;
            foreach (var segment in fullPath[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                for (var depth = 0; depth < 32 && new FileInfo(current).LinkTarget is { } target; depth++)
                {
                    current = Path.GetFullPath(Path.IsPathRooted(target) ? target : Path.Combine(Path.GetDirectoryName(current) ?? string.Empty, target));
                }
            }

            return current;
        }

        /// <summary>Pełna ścieżka tylko, gdy leży w jednym z dozwolonych katalogów (po normalizacji i rozwiązaniu dowiązań).</summary>
        internal static string? ResolveAllowedPath(string path, IEnumerable<string> roots)
        {
            string full;
            try
            {
                full = RealPath(Path.GetFullPath(path));
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
            {
                return null;
            }

            foreach (var root in roots.Where(root => !string.IsNullOrWhiteSpace(root)))
            {
                var normalized = RealPath(Path.GetFullPath(root)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (full.StartsWith(normalized, StringComparison.Ordinal))
                {
                    return full;
                }
            }

            return null;
        }
    }
}
