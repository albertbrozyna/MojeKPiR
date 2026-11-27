namespace MojeKpir.Infrastructure.Persistence;

/// <summary>
/// SQL włączający wymuszone RLS dla tabeli z kolumną <c>tenant_id</c> (ADR-015). Użycie w migracji:
/// <c>migrationBuilder.Sql(TenantRls.Enable("faktury"))</c>. Test migracji pilnuje, że każda taka tabela ma RLS i politykę.
/// </summary>
public static class TenantRls
{
    public const string TenantSetting = "app.current_tenant";
    public const string UserSetting = "app.current_user";

    private const string CurrentTenantExpression = "NULLIF(current_setting('app.current_tenant', true), '')::uuid";

    /// <summary>Izolacja wyłącznie po tenancie (USING + WITH CHECK).</summary>
    public static string Enable(string table) => $"""
        ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
        ALTER TABLE {table} FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON {table}
            USING (tenant_id = {CurrentTenantExpression})
            WITH CHECK (tenant_id = {CurrentTenantExpression});
        """;

    /// <summary>
    /// Jak <see cref="Enable"/>, ale odczyt dopuszcza też wiersze użytkownika (<c>user_column = app.current_user</c>) — np. „moje firmy”
    /// bez kontekstu tenanta. Zapis nadal wymaga zgodności z bieżącym tenantem.
    /// </summary>
    public static string EnableWithUserRead(string table, string userColumn) => $"""
        ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
        ALTER TABLE {table} FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_isolation ON {table}
            USING (tenant_id = {CurrentTenantExpression} OR {userColumn} = NULLIF(current_setting('app.current_user', true), '')::uuid)
            WITH CHECK (tenant_id = {CurrentTenantExpression});
        """;
}
