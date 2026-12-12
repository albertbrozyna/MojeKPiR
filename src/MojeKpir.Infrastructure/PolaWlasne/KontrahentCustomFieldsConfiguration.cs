using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Domain.Kontrahenci;

namespace MojeKpir.Infrastructure.PolaWlasne;

/// <summary>Opt-in kontrahenta do pól własnych: kolumna JSONB <c>pola_wlasne</c> + indeks GIN (bez zmian w klasie domenowej).</summary>
internal sealed class KontrahentCustomFieldsConfiguration : IEntityTypeConfiguration<Kontrahent>
{
    public void Configure(EntityTypeBuilder<Kontrahent> builder) => builder.HasCustomFields("ix_kontrahenci_pola_wlasne_gin");
}
