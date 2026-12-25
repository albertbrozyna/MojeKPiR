using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WersjeWydrukowBezUsuwania : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Wersje ustawień wydruku są niezmienne: trigger blokuje UPDATE, a DELETE był przyznany przez pomyłkę (purge_tenant działa jako właściciel).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    REVOKE DELETE ON wydruki_ustawienia FROM mojekpir_app;
                  END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT DELETE ON wydruki_ustawienia TO mojekpir_app;
                  END IF;
                END $$;
                """);
        }
    }
}
