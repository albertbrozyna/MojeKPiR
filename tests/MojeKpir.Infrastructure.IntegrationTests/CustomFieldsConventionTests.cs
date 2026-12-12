using Microsoft.EntityFrameworkCore;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.IntegrationTests;

/// <summary>Każda encja zadeklarowana jako rozszerzalna (<see cref="ICustomFieldsHost"/>) ma w modelu EF kolumnę JSONB pól własnych z indeksem GIN.</summary>
public sealed class CustomFieldsConventionTests(PgFixture pg) : IClassFixture<PgFixture>
{
    [Fact]
    public void Kazdy_host_pol_wlasnych_ma_zmapowana_kolumne_jsonb_i_indeks_gin()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(pg.OwnerConnectionString).UseSnakeCaseNamingConvention().Options;
        using var db = new AppDbContext(options, new ModelAssemblies([typeof(AppDbContext).Assembly]));

        var hosts = typeof(ICustomFieldsHost).Assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false } && typeof(ICustomFieldsHost).IsAssignableFrom(t))
            .Select(t => (ICustomFieldsHost)Activator.CreateInstance(t)!)
            .ToList();
        hosts.ShouldNotBeEmpty();

        foreach (var host in hosts)
        {
            var entity = db.Model.FindEntityType(host.EntityClrType);
            entity.ShouldNotBeNull(host.EntityType);
            var property = entity.FindProperty(CustomFieldsModel.PropertyName);
            property.ShouldNotBeNull($"{host.EntityType}: brak właściwości {CustomFieldsModel.PropertyName} (HasCustomFields)");
            property.GetColumnName().ShouldBe(CustomFieldsModel.ColumnName);
            property.GetColumnType().ShouldBe("jsonb");
            property.IsNullable.ShouldBeFalse();
            entity.GetIndexes().ShouldContain(i => i.Properties.Contains(property) && i.GetMethod() == "gin", $"{host.EntityType}: brak indeksu GIN");
        }
    }
}
