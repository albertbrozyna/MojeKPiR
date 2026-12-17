using System.Security.Cryptography;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Admin;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Plugins;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Extensions;
using MojeKpir.Extensions.Plugins;

namespace MojeKpir.Application.Dodatki;

public sealed record EkranDodatkuAdminDto(string Ekran, string Rodzaj, string Tytul, string Uprawnienie, string? UprawnienieZapisu, string Sciezka);

/// <summary>
/// Dodatek (plugin) widziany przez administratora instancji: stan załadowania i powód pominięcia, manifest, uprawnienia i suma SHA-256 pliku DLL.
/// Katalog podawany jest bez ścieżki serwera (tylko nazwa podkatalogu <c>plugins/</c>).
/// </summary>
public sealed record DodatekDto(
    string Katalog,
    string? Id,
    string? Nazwa,
    string? Wersja,
    string? KontraktMin,
    string? KontraktMax,
    bool Zaladowany,
    string? PowodPominiecia,
    IReadOnlyList<string> Uprawnienia,
    string? Sha256,
    bool Sha256WManifescie,
    IReadOnlyList<EkranDodatkuAdminDto> Ekrany);

public sealed record DodatkiDto(string WersjaKontraktu, IReadOnlyList<DodatekDto> Dodatki, IReadOnlyList<OdrzuconyEkran> OdrzuconeEkrany);

/// <summary>Lista dodatków instancji (administrator instancji, bez tenanta) — instalacja nadal przez katalog <c>plugins/</c> + allow-listę + restart (ADR-069).</summary>
public sealed record ListaDodatkow : IQuery<DodatkiDto>;

internal sealed class ListaDodatkowHandler(ICurrentUser user, IIdentityGateway identity, PluginRegistry pluginy, DodatkiRejestr rejestr)
    : IRequestHandler<ListaDodatkow, Result<DodatkiDto>>
{
    public async Task<Result<DodatkiDto>> Handle(ListaDodatkow request, CancellationToken cancellationToken)
    {
        if (!await AdminGuard.IsInstanceAdminAsync(user, identity, cancellationToken).ConfigureAwait(false))
        {
            return AdminGuard.Forbidden;
        }

        var dodatki = pluginy.Reports.Select(Opis).ToList();
        return new DodatkiDto(ExtensionContract.Version.ToString(), dodatki, rejestr.Odrzucone);
    }

    private DodatekDto Opis(PluginLoadReport report)
    {
        var manifest = Manifest(report.Directory);
        var ekrany = report.Id is null
            ? []
            : rejestr.Ekrany.Where(e => e.Dodatek == report.Id)
                .Select(e => new EkranDodatkuAdminDto(e.Ekran.Id, e.Ekran.Kind, e.Ekran.Title, e.Ekran.Permission, e.Ekran.WritePermission, e.Sciezka))
                .ToList();
        return new DodatekDto(
            Path.GetFileName(report.Directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            report.Id ?? manifest?.Id,
            manifest?.Name,
            manifest?.Version,
            manifest?.ContractVersion?.Min,
            manifest?.ContractVersion?.Max,
            report.Loaded,
            report.Rejection,
            manifest?.Permissions ?? [],
            manifest is null ? null : Sha256(report.Directory, manifest.EntryAssembly),
            manifest?.Sha256 is not null,
            ekrany);
    }

    private static PluginManifest? Manifest(string directory)
    {
        try
        {
            var path = Path.Combine(directory, ExtensionContract.ManifestFileName);
            return File.Exists(path) ? PluginManifest.TryParse(File.ReadAllText(path)).Manifest : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? Sha256(string directory, string? entryAssembly)
    {
        if (string.IsNullOrWhiteSpace(entryAssembly) || entryAssembly.Contains('/', StringComparison.Ordinal) || entryAssembly.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(directory, entryAssembly);
            return File.Exists(path) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
