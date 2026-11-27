using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.Security;

/// <summary>Kontekst szyfrowania wiązany jako AAD: ciphertext nie da się odszyfrować w innym tenancie, celu ani rekordzie.</summary>
public sealed record EncryptionContext(TenantId? Tenant, string Purpose, string RecordId);

/// <summary>Szyfrowanie jawne pól (AES-256-GCM, klucz DEK per tenant lub systemowy). Format zapisu: ADR-018.</summary>
public interface IFieldEncryptor
{
    Task<string> EncryptAsync(string plaintext, EncryptionContext context, CancellationToken cancellationToken);

    Task<string> DecryptAsync(string protectedValue, EncryptionContext context, CancellationToken cancellationToken);

    /// <summary>Czy wartość jest zaszyfrowana nie najnowszą wersją DEK (kandydat do re-szyfrowania).</summary>
    Task<bool> NeedsReencryptionAsync(string protectedValue, TenantId? tenant, CancellationToken cancellationToken);
}

/// <summary>Deterministyczny indeks do wyszukiwania po zaszyfrowanym polu (HMAC z kluczem wyprowadzonym z DEK, HKDF).</summary>
public interface IBlindIndexer
{
    Task<string> ComputeAsync(string value, string purpose, TenantId? tenant, CancellationToken cancellationToken);
}

/// <summary>Dostawca KEK (Key Encryption Key): owija i odwija DEK. Adapter Key Vault — etap 15a.</summary>
public interface IKeyProvider
{
    /// <summary>Wersja KEK używana do owijania nowych DEK.</summary>
    int CurrentVersion { get; }

    byte[] WrapKey(byte[] key);

    byte[] UnwrapKey(byte[] wrapped, int kekVersion);
}

/// <summary>Rotacja DEK tenanta: nowa wersja staje się aktywna, stare służą do odczytu do czasu re-szyfrowania.</summary>
public interface IDekRotation
{
    /// <summary>Zwraca numer nowej wersji DEK.</summary>
    Task<int> RotateAsync(TenantId? tenant, CancellationToken cancellationToken);
}

/// <summary>Rejestr danych szyfrowanych przez moduły — re-szyfrowanie po rotacji DEK (pierwszy konsument: sekrety TOTP, 02d).</summary>
public interface IReencryptable
{
    string Name { get; }

    /// <summary>Re-szyfruje do <paramref name="batchSize"/> rekordów tenanta zaszyfrowanych starym DEK; zwraca liczbę przetworzonych.</summary>
    Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken);
}
