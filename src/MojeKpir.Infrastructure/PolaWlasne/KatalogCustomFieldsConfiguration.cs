using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Domain.Katalog;

namespace MojeKpir.Infrastructure.PolaWlasne;

/// <summary>Opt-in pozycji katalogu do pól własnych: kolumna JSONB <c>pola_wlasne</c> + indeks GIN (bez zmian w klasie domenowej).</summary>
internal sealed class KatalogCustomFieldsConfiguration : IEntityTypeConfiguration<PozycjaKatalogu>
{
    public void Configure(EntityTypeBuilder<PozycjaKatalogu> builder) => builder.HasCustomFields("ix_pozycje_katalogu_pola_wlasne_gin");
}
