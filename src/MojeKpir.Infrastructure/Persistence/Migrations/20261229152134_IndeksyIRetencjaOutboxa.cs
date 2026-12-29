using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MojeKpir.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IndeksyIRetencjaOutboxa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_pending",
                table: "outbox_messages");

            migrationBuilder.CreateIndex(
                name: "ix_vat_zapisy_oczekujace",
                table: "vat_zapisy",
                columns: new[] { "tenant_id", "data_vat" },
                filter: "status = 'Oczekujacy'");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_pending",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL AND dead_lettered_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_processed",
                table: "outbox_messages",
                column: "processed_at",
                filter: "processed_at IS NOT NULL AND dead_lettered_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_kpir_autoksiegowanie_ostatnie",
                table: "kpir_autoksiegowanie",
                columns: new[] { "tenant_id", "zmieniono_o", "id" },
                descending: new[] { false, true, false });

            // Retencja przetworzonych zdarzeń (ADR-008, ADR-106): rola aplikacji miała dotąd tylko odczyt i dopisywanie.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'mojekpir_app') THEN
                    GRANT DELETE ON outbox_messages, inbox_consumed TO mojekpir_app;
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
                    REVOKE DELETE ON outbox_messages, inbox_consumed FROM mojekpir_app;
                  END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "ix_vat_zapisy_oczekujace",
                table: "vat_zapisy");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_pending",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_outbox_messages_processed",
                table: "outbox_messages");

            migrationBuilder.DropIndex(
                name: "ix_kpir_autoksiegowanie_ostatnie",
                table: "kpir_autoksiegowanie");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_pending",
                table: "outbox_messages",
                columns: new[] { "processed_at", "next_attempt_at" },
                filter: "processed_at IS NULL AND dead_lettered_at IS NULL");
        }
    }
}
