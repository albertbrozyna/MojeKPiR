using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.PolaWlasne;

public static class PolaWlasneInfrastructureExtensions
{
    public static IServiceCollection AddPolaWlasneInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IDefinicjaPolaRepository, DefinicjaPolaRepository>();
        services.AddScoped<ICustomFieldsAccessor, CustomFieldsAccessor>();
        services.AddSingleton<IReencryptable, PolaWlasneReencryptor>();
        services.AddSingleton<IFieldNodeParser, FieldNodeParser>();
        return services;
    }
}

/// <summary>Stałe mapowania: nazwa właściwości cieniowej (z <c>_</c> → trafia do audytu) i nazwa kolumny JSONB.</summary>
public static class CustomFieldsModel
{
    public const string PropertyName = "_PolaWlasne";
    public const string ColumnName = "pola_wlasne";

    private static readonly ValueConverter<CustomFieldValues, string> Converter = new(v => v.ToJson(), s => CustomFieldValues.FromNode(string.IsNullOrWhiteSpace(s) ? null : FieldNodeJson.Parse(s)));

    private static readonly ValueComparer<CustomFieldValues> Comparer = new(
        (a, b) => (a == null && b == null) || (a != null && a.Equals(b)), v => v.GetHashCode(), v => v);

    /// <summary>
    /// Opt-in encji do pól własnych (wywołać w <c>IEntityTypeConfiguration</c> encji): kolumna JSONB <c>pola_wlasne</c> (właściwość cieniowa,
    /// bez zmian w klasie domenowej), wartość domyślna <c>{}</c> i indeks GIN (<c>jsonb_path_ops</c>) pod filtrowanie po zawieraniu.
    /// Kolumnę, indeks i ewentualne RLS dodaje migracja encji — wzór: migracja <c>PolaWlasne</c>.
    /// </summary>
    public static EntityTypeBuilder<T> HasCustomFields<T>(this EntityTypeBuilder<T> builder, string? indexName = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Property<CustomFieldValues>(PropertyName)
            .HasColumnName(ColumnName)
            .HasColumnType("jsonb")
            .IsRequired()
            .HasConversion(Converter, Comparer)
            .HasDefaultValueSql("'{}'::jsonb");
        var index = builder.HasIndex(PropertyName).HasMethod("gin").HasOperators("jsonb_path_ops");
        if (indexName is not null)
        {
            index.HasDatabaseName(indexName);
        }

        return builder;
    }
}

/// <summary>Funkcje SQL (tworzone w migracji) używane tylko w <c>ORDER BY</c> — wyciągają skalar z JSONB po kluczu (klucz jako parametr).</summary>
public static class CustomFieldsSql
{
    public static string? Text(CustomFieldValues values, string key) => throw new NotSupportedException("Tylko do tłumaczenia na SQL.");

    public static decimal? Number(CustomFieldValues values, string key) => throw new NotSupportedException("Tylko do tłumaczenia na SQL.");

    public static decimal? MoneyAmount(CustomFieldValues values, string key) => throw new NotSupportedException("Tylko do tłumaczenia na SQL.");

    internal static void Register(IMutableModel model)
    {
        Add(model, nameof(Text), "pola_wlasne_tekst");
        Add(model, nameof(Number), "pola_wlasne_liczba");
        Add(model, nameof(MoneyAmount), "pola_wlasne_kwota");
    }

    private static void Add(IMutableModel model, string method, string name)
    {
        var info = typeof(CustomFieldsSql).GetMethod(method, [typeof(CustomFieldValues), typeof(string)])!;
        if (model.FindDbFunction(info) is not null)
        {
            return;
        }

        var function = model.AddDbFunction(info);
        function.Name = name;
        function.Schema = null;
        function.Parameters[0].StoreType = "jsonb";
    }
}

internal sealed class DefinicjaPolaConfiguration : IEntityTypeConfiguration<DefinicjaPola>
{
    public void Configure(EntityTypeBuilder<DefinicjaPola> builder)
    {
        CustomFieldsSql.Register(builder.Metadata.Model);
        builder.ToTable("pola_wlasne_definicje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.TypEncji).HasMaxLength(40);
        builder.Property(x => x.Klucz).HasMaxLength(DefinicjaPola.MaksymalnaDlugoscKlucza);
        builder.Property(x => x.Etykieta).HasMaxLength(DefinicjaPola.MaksymalnaDlugoscEtykietyZapisu);
        builder.Property(x => x.Typ).HasMaxLength(32);
        builder.Property(x => x.DomyslnaJson).HasColumnType("jsonb");
        builder.Property(x => x.OpcjeJson).HasColumnType("jsonb");
        builder.Property(x => x.Grupa).HasMaxLength(DefinicjaPola.MaksymalnaDlugoscGrupy);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.TypEncji, x.Klucz }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.TypEncji, x.Kolejnosc });
    }
}

internal sealed class DefinicjaPolaRepository(AppDbContext db) : IDefinicjaPolaRepository
{
    public void Add(DefinicjaPola definicja) => db.Set<DefinicjaPola>().Add(definicja);

    public async Task<DefinicjaPola?> GetAsync(DefinicjaPolaId id, CancellationToken cancellationToken) =>
        await db.Set<DefinicjaPola>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<DefinicjaPola>> ListAsync(string? typEncji, bool? zarchiwizowane, CancellationToken cancellationToken)
    {
        var q = db.Set<DefinicjaPola>().AsQueryable();
        if (typEncji is not null)
        {
            q = q.Where(d => d.TypEncji == typEncji);
        }

        if (zarchiwizowane is { } z)
        {
            q = q.Where(d => d.Zarchiwizowana == z);
        }

        return await q.OrderBy(d => d.Kolejnosc).ThenBy(d => d.Klucz).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Dostęp do właściwości cieniowej JSONB przez śledzoną encję EF (także dla encji dopiero dodanej do kontekstu).</summary>
internal sealed class CustomFieldsAccessor(AppDbContext db) : ICustomFieldsAccessor
{
    public CustomFieldValues Get(object entity) =>
        db.Entry(entity).Property(CustomFieldsModel.PropertyName).CurrentValue as CustomFieldValues ?? CustomFieldValues.Empty;

    public void Set(object entity, CustomFieldValues values) =>
        db.Entry(entity).Property(CustomFieldsModel.PropertyName).CurrentValue = values;
}

/// <summary>Re-szyfrowanie zaszyfrowanych wartości pól własnych po rotacji DEK tenanta (dla wszystkich zarejestrowanych encji).</summary>
internal sealed class PolaWlasneReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    private static readonly MethodInfo Generic = typeof(PolaWlasneReencryptor).GetMethod(nameof(ReencryptSetAsync), BindingFlags.Static | BindingFlags.NonPublic)!;

    public string Name => "pole-wlasne";

    public IReadOnlyCollection<string> Kolumny
    {
        get
        {
            using var scope = scopes.CreateScope();
            var model = scope.ServiceProvider.GetRequiredService<AppDbContext>().Model;
            return [.. scope.ServiceProvider.GetServices<ICustomFieldsHost>().Select(h =>
            {
                var typ = model.FindEntityType(h.EntityClrType)!;
                return $"{typ.GetTableName()}.{typ.FindProperty(CustomFieldsModel.PropertyName)!.GetColumnName()}";
            })];
        }
    }

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var host in sp.GetServices<ICustomFieldsHost>())
        {
            var remaining = batchSize - done;
            if (remaining <= 0)
            {
                break;
            }

            done += await ((Task<int>)Generic.MakeGenericMethod(host.EntityClrType).Invoke(null, [db, encryptor, tenant, host.EntityType, remaining, cancellationToken])!).ConfigureAwait(false);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }

    private static async Task<int> ReencryptSetAsync<T>(
        AppDbContext db, IFieldEncryptor encryptor, TenantId tenant, string entityType, int batchSize, CancellationToken cancellationToken)
        where T : class
    {
        var done = 0;
        foreach (var entity in await db.Set<T>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize)
            {
                break;
            }

            var entry = db.Entry(entity);
            var id = ((IStronglyTypedId)entry.Property("Id").CurrentValue!).Value;
            var values = entry.Property(CustomFieldsModel.PropertyName).CurrentValue as CustomFieldValues ?? CustomFieldValues.Empty;
            var updated = values;
            foreach (var (key, value) in values.Stored)
            {
                if (!CustomFieldValues.IsEncrypted(value, out var cipher) || !await encryptor.NeedsReencryptionAsync(cipher!, tenant, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                var context = new EncryptionContext(tenant, "pole-wlasne", $"{entityType}:{id}:{key}");
                var plain = await encryptor.DecryptAsync(cipher!, context, cancellationToken).ConfigureAwait(false);
                updated = updated.With(key, CustomFieldValues.WrapEncrypted(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false)));
                done++;
            }

            if (!ReferenceEquals(updated, values))
            {
                entry.Property(CustomFieldsModel.PropertyName).CurrentValue = updated;
            }
        }

        return done;
    }
}
