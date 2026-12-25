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

    /// <summary>Owija klucz bieżącym KEK. Wersja wraca razem z wynikiem: odczytana osobno mogłaby po równoległej rotacji wskazywać inny KEK i odciąć dane.</summary>
    (byte[] Klucz, int Wersja) WrapKey(byte[] key);

    byte[] UnwrapKey(byte[] wrapped, int kekVersion);

    /// <summary>Dodaje nową wersję KEK i zwraca jej numer. Stare wersje zostają, bo odwijają klucze DEK do czasu ich ponownego owinięcia.</summary>
    int Rotate();
}

/// <summary>Rotacja DEK tenanta: nowa wersja staje się aktywna, stare służą do odczytu do czasu re-szyfrowania.</summary>
public interface IDekRotation
{
    /// <summary>Zwraca numer nowej wersji DEK albo 0, gdy firma nie ma jeszcze żadnego klucza (nie ma czego rotować).</summary>
    Task<int> RotateAsync(TenantId? tenant, CancellationToken cancellationToken);

    /// <summary>
    /// Owija bieżącym KEK klucze DEK owinięte starszą wersją. Zwraca <c>true</c>, gdy firma (albo instancja) ma wycofywany DEK, czyli dane do ponownego zaszyfrowania.
    /// </summary>
    Task<bool> RewrapAsync(TenantId? tenant, CancellationToken cancellationToken);

    /// <summary>
    /// Zamyka rotację po przeszyfrowaniu danych: wycofywany DEK przechodzi w stan „Wycofany”, o ile inne instancje zdążyły odświeżyć pamięć kluczy.
    /// Klucz zostaje w bazie (archiwa kopii, indeks wyszukiwania).
    /// </summary>
    Task CloseAsync(TenantId? tenant, CancellationToken cancellationToken);
}

/// <summary>Rejestr danych szyfrowanych przez moduły — re-szyfrowanie po rotacji DEK (pierwszy konsument: sekrety TOTP, 02d).</summary>
public interface IReencryptable
{
    string Name { get; }

    /// <summary>
    /// Kolumny z szyfrogramem (<c>tabela.kolumna</c>), za które odpowiada klasa. Testy porównują je z danymi w bazie: szyfrogram w kolumnie bez wpisu
    /// oznacza dane, które po rotacji zostałyby na starym kluczu.
    /// </summary>
    IReadOnlyCollection<string> Kolumny { get; }

    /// <summary>Dane instancji szyfrowane kluczem systemowym (bez firmy) — wołane raz, po rotacji klucza systemowego.</summary>
    bool Systemowe => false;

    /// <summary>Re-szyfruje do <paramref name="batchSize"/> rekordów tenanta zaszyfrowanych starym DEK; zwraca liczbę przetworzonych.</summary>
    Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken);
}

/// <summary>
/// Unieważnienie kluczy instancji po incydencie: klucze Data Protection, a z nimi klucz podpisu JWT, żetony z e-maili i żetony drugiego kroku logowania.
/// KEK i dane firm zostają czytelne.
/// </summary>
public interface IInstanceKeyRevocation
{
    void RevokeAll();
}
