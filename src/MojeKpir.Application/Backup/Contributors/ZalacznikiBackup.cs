using System.Security.Cryptography;
using MojeKpir.Application.Security;
using MojeKpir.Application.Zalaczniki;

namespace MojeKpir.Application.Backup.Contributors;

/// <summary>Załączniki: metadane w NDJSON, treść jako <c>files/{sha256}</c> (odszyfrowana, deduplikowana), integralność wg SHA-256 treści jawnej.</summary>
internal sealed class ZalacznikiBackup(IFileStorage storage, IFileCipher cipher, IFieldEncryptor encryptor) : IBackupContributor
{
    public string Module => "zalaczniki";

    public int ContractVersion => 1;

    public int Order => 50;

    public IReadOnlyList<BackupTable> Tables { get; } = BuildTables(storage, cipher, encryptor);

    private static List<BackupTable> BuildTables(IFileStorage storage, IFileCipher cipher, IFieldEncryptor encryptor) =>
    [
        new("zalaczniki") { OptionalForeignKeys = ["wlasciciel_id"], UserColumns = ["utworzony_przez", "usuniety_przez"] },
        new("zalaczniki_wersje")
        {
            ForeignKeys = ["zalacznik_id"],
            UserColumns = ["dodany_przez"],
            OrderBy = "zalacznik_id, numer",
            Transformer = new ZalacznikiWersjeTransformer(storage, cipher, encryptor),
        },
        new("zalaczniki_tagi") { ForeignKeys = ["zalacznik_id"], OrderBy = "zalacznik_id, tag" },
    ];
}

internal sealed class ZalacznikiWersjeTransformer(IFileStorage storage, IFileCipher cipher, IFieldEncryptor encryptor) : IBackupRowTransformer
{
    private const string WrappedKeysState = "zalaczniki.klucze";

    public async Task ExportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        var sha = row["sha256"]!.GetValue<string>();
        var rozmiar = row["rozmiar"]!.GetValue<long>();
        if (!context.Files.Contains(sha))
        {
            var klucz = Convert.FromBase64String(
                await encryptor.DecryptAsync(row["klucz_pliku_zaszyfrowany"]!.GetValue<string>(), ZalacznikiContent.Kontekst(context.Tenant, sha), cancellationToken).ConfigureAwait(false));
            var surowy = await storage.OpenReadAsync(new StorageKey(context.Tenant, sha), cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"Brak pliku załącznika {sha} w magazynie — kopia byłaby niekompletna.");
            await using (surowy.ConfigureAwait(false))
            {
                var jawny = new HashVerifyingStream(cipher.Decrypt(surowy, klucz), sha, rozmiar);
                await using (jawny.ConfigureAwait(false))
                {
                    await context.Files.AddAsync(sha, jawny, cancellationToken).ConfigureAwait(false);
                }
            }

            CryptographicOperations.ZeroMemory(klucz);
        }

        row.Remove("klucz_obiektu");
        row.Remove("klucz_pliku_zaszyfrowany");
    }

    public async Task ImportAsync(DataObject row, BackupTransformContext context, CancellationToken cancellationToken)
    {
        var sha = row["sha256"]!.GetValue<string>();
        if (!StorageKey.Poprawna(sha))
        {
            throw new InvalidDataException("Niepoprawna suma SHA-256 załącznika w archiwum.");
        }

        if (!context.State.TryGetValue(WrappedKeysState, out var state))
        {
            state = new Dictionary<string, string>(StringComparer.Ordinal);
            context.State[WrappedKeysState] = state;
        }

        var wrapped = (Dictionary<string, string>)state;
        if (!wrapped.TryGetValue(sha, out var zaszyfrowany))
        {
            var zrodlo = await context.Files.OpenAsync(sha, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidDataException($"Archiwum nie zawiera treści załącznika {sha}.");
            await using (zrodlo.ConfigureAwait(false))
            {
                var kluczPliku = cipher.NewFileKey();
                zaszyfrowany = await encryptor.EncryptAsync(Convert.ToBase64String(kluczPliku), ZalacznikiContent.Kontekst(context.Tenant, sha), cancellationToken).ConfigureAwait(false);
                var klucz = new StorageKey(context.Tenant, sha);
                var szyfrogram = cipher.Encrypt(zrodlo, kluczPliku);
                await using (szyfrogram.ConfigureAwait(false))
                {
                    await storage.PutAsync(klucz, szyfrogram, cancellationToken).ConfigureAwait(false);
                }

                CryptographicOperations.ZeroMemory(kluczPliku);
                context.Compensations.Add(() => storage.DeleteAsync(klucz, CancellationToken.None));
            }

            wrapped[sha] = zaszyfrowany;
        }

        row["klucz_obiektu"] = sha;
        row["klucz_pliku_zaszyfrowany"] = zaszyfrowany;
    }
}
