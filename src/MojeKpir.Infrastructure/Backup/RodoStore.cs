using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Backup.Contributors;
using MojeKpir.Application.Rodo;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>Dane osobowe w bazie: eksport i anonimizacja konta oraz kontrahenta. Operacje na wielu firmach działają w osobnych zakresach z kontekstem RLS danej firmy.</summary>
internal sealed class RodoStore(AppDbContext db, ITenantContext tenant, ITenantRepository tenants, IFieldEncryptor encryptor, IServiceScopeFactory scopes)
    : IRodoStore
{
    private const int AuditLimit = 5000;

    public async Task<DataObject> EksportKontaAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wynik = new DataObject();
        wynik["konto"] = await Json(
            "SELECT to_jsonb(u) - 'password_hash' - 'security_stamp' - 'concurrency_stamp' - 'normalized_user_name' - 'normalized_email' FROM identity_users u WHERE id = @u",
            userId, cancellationToken).ConfigureAwait(false);
        wynik["sesje"] = await Json("SELECT COALESCE(jsonb_agg(to_jsonb(s) - 'uchwyt_hash'), '[]'::jsonb) FROM sesje_uzytkownikow s WHERE user_id = @u", userId, cancellationToken).ConfigureAwait(false);
        wynik["mfaWlaczone"] = await BackupSql.ScalarAsync<long>(db, "SELECT count(*) FROM mfa_konfiguracje WHERE user_id = @u", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false) > 0;

        var firmy = new DataArray();
        foreach (var firma in await tenants.ListForUserAsync(new UserId(userId), cancellationToken).ConfigureAwait(false))
        {
            await using var zakres = await ScopeAsync(firma.TenantId, userId, cancellationToken).ConfigureAwait(false);
            var element = new DataObject
            {
                ["firmaId"] = firma.TenantId.ToString(),
                ["nazwa"] = firma.Nazwa,
                ["statusFirmy"] = firma.Status.ToString(),
                ["statusCzlonkostwa"] = firma.Czlonkostwo.ToString(),
                ["czlonkostwo"] = await zakres.JsonAsync("SELECT to_jsonb(c) - 'tenant_id' FROM czlonkostwa c WHERE user_id = @u", userId, cancellationToken).ConfigureAwait(false),
                ["wpisyAudytu"] = await zakres.JsonAsync(
                    $"SELECT COALESCE(jsonb_agg(x), '[]'::jsonb) FROM (SELECT to_jsonb(a) - 'tenant_id' - 'prev_hash' AS x FROM audit_entries a WHERE actor_id = @u ORDER BY seq DESC LIMIT {AuditLimit}) q",
                    userId, cancellationToken).ConfigureAwait(false),
            };
            firmy.Add(element);
        }

        wynik["firmy"] = firmy;
        return wynik;
    }

    public async Task<IReadOnlyList<Guid>> FirmyZJedynymWlascicielemAsync(Guid userId, CancellationToken cancellationToken)
    {
        var wynik = new List<Guid>();
        foreach (var firma in await tenants.ListForUserAsync(new UserId(userId), cancellationToken).ConfigureAwait(false))
        {
            if (firma.Czlonkostwo != StatusCzlonkostwa.Aktywne || firma.Status == StatusTenanta.Usuniety)
            {
                continue;
            }

            await using var zakres = await ScopeAsync(firma.TenantId, userId, cancellationToken).ConfigureAwait(false);
            var licznik = await BackupSql.QueryAsync(
                zakres.Db,
                """
                SELECT count(*) FILTER (WHERE c.user_id = @u), count(*) FILTER (WHERE c.user_id <> @u)
                FROM czlonkostwa c WHERE c.status = 'Aktywne' AND EXISTS (SELECT 1 FROM role r WHERE r.id = ANY(c.role_ids) AND r.kod_szablonu = 'Owner')
                """,
                r => (Moje: r.GetInt64(0), Inni: r.GetInt64(1)), cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
            if (licznik[0].Moje > 0 && licznik[0].Inni == 0)
            {
                wynik.Add(firma.TenantId);
            }
        }

        return wynik;
    }

    public async Task AnonimizujKontoAsync(Guid userId, DateTimeOffset teraz, CancellationToken cancellationToken)
    {
        var email = await BackupSql.ScalarAsync<string>(db, "SELECT email FROM identity_users WHERE id = @u", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false) ?? string.Empty;
        foreach (var firma in await tenants.ListForUserAsync(new UserId(userId), cancellationToken).ConfigureAwait(false))
        {
            await using var zakres = await ScopeAsync(firma.TenantId, userId, cancellationToken).ConfigureAwait(false);
            await BackupSql.ExecAsync(zakres.Db, "DELETE FROM czlonkostwa WHERE user_id = @u", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
            await BackupSql.ExecAsync(zakres.Db, "UPDATE klucze_api SET odwolany = true WHERE utworzony_przez = @u AND NOT odwolany", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
            await BackupSql.ExecAsync(zakres.Db, "UPDATE zaproszenia SET email = '[usunięto]' WHERE lower(email) = lower(@e)", cancellationToken, BackupSql.Text("e", email)).ConfigureAwait(false);
        }

        var pseudonim = $"usuniety-{userId:N}@anonimowy.invalid";
        await BackupSql.ExecAsync(
            db,
            """
            UPDATE identity_users SET email = @e, normalized_email = @ne, user_name = @e, normalized_user_name = @ne, email_confirmed = false, password_hash = NULL,
                   phone_number = NULL, phone_number_confirmed = false, two_factor_enabled = false, lockout_enabled = true,
                   lockout_end = '9999-12-31T00:00:00Z'::timestamptz, security_stamp = @s, is_instance_admin = false
            WHERE id = @u
            """,
            cancellationToken,
            BackupSql.Uuid("u", userId), BackupSql.Text("e", pseudonim), BackupSql.Text("ne", pseudonim.ToUpperInvariant()), BackupSql.Text("s", Guid.CreateVersion7().ToString("N"))).ConfigureAwait(false);
        await BackupSql.ExecAsync(db, "DELETE FROM mfa_konfiguracje WHERE user_id = @u", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
        await BackupSql.ExecAsync(db, "DELETE FROM refresh_tokens WHERE sesja_id IN (SELECT id FROM sesje_uzytkownikow WHERE user_id = @u)", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
        await BackupSql.ExecAsync(
            db, "UPDATE sesje_uzytkownikow SET odwolana = true, odwolano_o = @n WHERE user_id = @u AND NOT odwolana", cancellationToken, BackupSql.Uuid("u", userId), BackupSql.Timestamp("n", teraz)).ConfigureAwait(false);
        foreach (var tabela in new[] { "identity_user_claims", "identity_user_logins", "identity_user_tokens" })
        {
            await BackupSql.ExecAsync(db, $"DELETE FROM {tabela} WHERE user_id = @u", cancellationToken, BackupSql.Uuid("u", userId)).ConfigureAwait(false);
        }
    }

    public async Task<StanPodmiotuRodo> StanKontrahentaAsync(Guid id, CancellationToken cancellationToken)
    {
        var wiersz = await BackupSql.QueryAsync(
            db,
            "SELECT EXISTS (SELECT 1 FROM kontrahenci WHERE id = @id AND tenant_id = @t), EXISTS (SELECT 1 FROM rodo_anonimizacje WHERE typ = 'kontrahent' AND podmiot_id = @id AND tenant_id = @t)",
            r => new StanPodmiotuRodo(r.GetBoolean(0), r.GetBoolean(1)),
            cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", Tenant())).ConfigureAwait(false);
        return wiersz[0];
    }

    public async Task<DataObject> EksportKontrahentaAsync(Guid id, CancellationToken cancellationToken)
    {
        var t = Tenant();
        var dane = await Json("SELECT to_jsonb(k) - 'tenant_id' FROM kontrahenci k WHERE id = @u AND tenant_id = @t", id, cancellationToken, t).ConfigureAwait(false);
        var wynik = new DataObject();
        if (dane is DataObject kontrahent)
        {
            var context = new BackupTransformContext(new TenantId(t), new TenantId(t), new Dictionary<Guid, Guid>(), new NoFiles(), null);
            await new CustomFieldsColumnTransformer(encryptor, "kontrahent").ExportAsync(kontrahent, context, cancellationToken).ConfigureAwait(false);
            if (kontrahent["pola_wlasne"] is DataObject pola)
            {
                foreach (var (klucz, wartosc) in pola.ToList())
                {
                    if (wartosc is DataObject { Count: 1 } mapa && mapa["$plain"] is { } jawna)
                    {
                        pola[klucz] = jawna.DeepClone();
                    }
                }
            }
        }

        wynik["kontrahent"] = dane;
        var rachunki = new DataArray();
        var transformer = new EncryptedColumnTransformer(encryptor, new NoIndexer(), "numer_zaszyfrowany", "kontrahent-rachunek", "numer_indeks");
        var context2 = new BackupTransformContext(new TenantId(t), new TenantId(t), new Dictionary<Guid, Guid>(), new NoFiles(), null);
        foreach (var wiersz in await BackupSql.QueryAsync(
            db, "SELECT (to_jsonb(r) - 'tenant_id')::text FROM kontrahent_rachunki r WHERE kontrahent_id = @id AND tenant_id = @t", r => (DataObject)DataJson.Parse(r.GetString(0))!, cancellationToken,
            BackupSql.Uuid("id", id), BackupSql.Uuid("t", t)).ConfigureAwait(false))
        {
            await transformer.ExportAsync(wiersz, context2, cancellationToken).ConfigureAwait(false);
            rachunki.Add(wiersz);
        }

        wynik["rachunki"] = rachunki;
        wynik["zalaczniki"] = await Json(
            "SELECT COALESCE(jsonb_agg(to_jsonb(z) - 'tenant_id'), '[]'::jsonb) FROM zalaczniki z WHERE wlasciciel_typ = 'kontrahent' AND wlasciciel_id = @u AND tenant_id = @t", id, cancellationToken, t).ConfigureAwait(false);
        wynik["weryfikacje"] = await Json(
            "SELECT COALESCE(jsonb_agg(to_jsonb(w) - 'tenant_id' ORDER BY wykonano_o), '[]'::jsonb) FROM weryfikacje_kontrahentow w WHERE kontrahent_id = @u AND tenant_id = @t", id, cancellationToken, t).ConfigureAwait(false);
        wynik["wpisyAudytu"] = await Json(
            "SELECT COALESCE(jsonb_agg(x), '[]'::jsonb) FROM (SELECT to_jsonb(a) - 'tenant_id' - 'prev_hash' AS x FROM audit_entries a WHERE tenant_id = @t AND resource_type = 'kontrahent' AND resource_id = @s ORDER BY seq) q",
            id, cancellationToken, t, id.ToString()).ConfigureAwait(false);
        return wynik;
    }

    public async Task AnonimizujKontrahentaAsync(Guid id, Guid wykonal, DateTimeOffset teraz, CancellationToken cancellationToken)
    {
        var t = Tenant();
        await BackupSql.ExecAsync(
            db, "UPDATE weryfikacje_kontrahentow SET identyfikator = '[zanonimizowano]', rachunek_maskowany = NULL WHERE kontrahent_id = @id AND tenant_id = @t",
            cancellationToken, BackupSql.Uuid("id", id), BackupSql.Uuid("t", t)).ConfigureAwait(false);
        await BackupSql.ExecAsync(db, "DELETE FROM kontrahent_rachunki WHERE kontrahent_id = @id AND tenant_id = @t", cancellationToken, BackupSql.Uuid("id", id), BackupSql.Uuid("t", t)).ConfigureAwait(false);
        await BackupSql.ExecAsync(
            db,
            """
            UPDATE kontrahenci SET nazwa = '[zanonimizowano]', rodzaj_identyfikatora = 'Brak', identyfikator = NULL, kraj_identyfikatora = NULL, adres = NULL,
                   email = NULL, telefon = NULL, notatki = NULL, pola_wlasne = '{}'::jsonb, zarchiwizowany = true
            WHERE id = @id AND tenant_id = @t
            """,
            cancellationToken, BackupSql.Uuid("id", id), BackupSql.Uuid("t", t)).ConfigureAwait(false);
        await BackupSql.ExecAsync(
            db,
            "INSERT INTO rodo_anonimizacje (id, tenant_id, typ, podmiot_id, wykonal, zanonimizowano_o) VALUES (@i, @t, 'kontrahent', @p, @w, @o)",
            cancellationToken,
            BackupSql.Uuid("i", Guid.CreateVersion7()), BackupSql.Uuid("t", t), BackupSql.Uuid("p", id), BackupSql.Uuid("w", wykonal == Guid.Empty ? null : wykonal), BackupSql.Timestamp("o", teraz)).ConfigureAwait(false);
    }

    private Guid Tenant() => tenant.Current?.Value ?? throw new InvalidOperationException("Operacja wymaga kontekstu tenanta.");

    private async Task<DataNode?> Json(string sql, Guid u, CancellationToken cancellationToken, Guid? t = null, string? s = null)
    {
        var parametry = new List<Npgsql.NpgsqlParameter> { BackupSql.Uuid("u", u) };
        if (t is not null)
        {
            parametry.Add(BackupSql.Uuid("t", t));
        }

        if (s is not null)
        {
            parametry.Add(BackupSql.Text("s", s));
        }

        var wiersze = await BackupSql.QueryAsync(db, sql, r => r.IsDBNull(0) ? null : r.GetValue(0).ToString(), cancellationToken, [.. parametry]).ConfigureAwait(false);
        return wiersze.Count == 0 || wiersze[0] is null ? null : DataJson.Parse(wiersze[0]!);
    }

    private async Task<TenantScope> ScopeAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), new UserId(userId));
        return new TenantScope(scope);
    }

    private sealed class TenantScope(AsyncServiceScope scope) : IAsyncDisposable
    {
        public AppDbContext Db { get; } = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        public async Task<DataNode?> JsonAsync(string sql, Guid u, CancellationToken cancellationToken)
        {
            var wiersze = await BackupSql.QueryAsync(Db, sql, r => r.IsDBNull(0) ? null : r.GetValue(0)?.ToString(), cancellationToken, BackupSql.Uuid("u", u)).ConfigureAwait(false);
            return wiersze.Count == 0 || wiersze[0] is null ? null : DataJson.Parse(wiersze[0]!);
        }

        public ValueTask DisposeAsync() => scope.DisposeAsync();
    }

    private sealed class NoFiles : IBackupFiles
    {
        public bool Contains(string name) => false;

        public Task AddAsync(string name, Stream content, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Stream?> OpenAsync(string name, CancellationToken cancellationToken) => Task.FromResult<Stream?>(null);
    }

    private sealed class NoIndexer : IBlindIndexer
    {
        public Task<string> ComputeAsync(string value, string purpose, TenantId? tenant, CancellationToken cancellationToken) => Task.FromResult(string.Empty);
    }
}
