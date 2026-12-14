using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NVs.Budget.Infrastructure.Persistence.EF.Migrations
{
    /// <inheritdoc />
    public partial class BackfillTransferDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Rows created before StartedAt/CompletedAt were populated on write store 0001-01-01;
            // restore the values from the underlying operations so date-range filtering works.
            migrationBuilder.Sql("""
                UPDATE budget."Transfers" AS t
                SET "StartedAt" = src."Timestamp",
                    "CompletedAt" = snk."Timestamp"
                FROM budget."Operations" AS src, budget."Operations" AS snk
                WHERE t."SourceId" = src."Id"
                  AND t."SinkId" = snk."Id"
                  AND t."StartedAt" = TIMESTAMPTZ '0001-01-01T00:00:00Z'
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data backfill is not reversible - reverting would lose the restored dates.
        }
    }
}
