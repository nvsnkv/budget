using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NVs.Budget.Infrastructure.Persistence.EF.Migrations
{
    /// <inheritdoc />
    public partial class Forecasting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Raw SQL instead of AddColumn: an empty-string default is not valid jsonb and would fail
            // on databases that already contain budget rows (mirrors the LogbookCriteriaCollection migration).
            migrationBuilder.Sql("""
                ALTER TABLE budget."Budgets" ADD COLUMN "Expectations" jsonb NOT NULL DEFAULT '[]'::jsonb;
                ALTER TABLE budget."Budgets" ALTER COLUMN "Expectations" DROP DEFAULT;
                """);

            migrationBuilder.CreateTable(
                name: "ForecastSnapshots",
                schema: "budget",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BudgetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    LogbookCriteriaName = table.Column<string>(type: "text", nullable: false),
                    OutputCurrency = table.Column<string>(type: "text", nullable: true),
                    From = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Till = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<string>(type: "text", nullable: true),
                    Cells = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ForecastSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ForecastSnapshots_Budgets_BudgetId",
                        column: x => x.BudgetId,
                        principalSchema: "budget",
                        principalTable: "Budgets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ForecastSnapshots_BudgetId",
                schema: "budget",
                table: "ForecastSnapshots",
                column: "BudgetId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ForecastSnapshots",
                schema: "budget");

            migrationBuilder.DropColumn(
                name: "Expectations",
                schema: "budget",
                table: "Budgets");
        }
    }
}
