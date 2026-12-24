using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RistoManager.Infrastructure.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Phase8Expenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Category = table.Column<string>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsVoided = table.Column<bool>(type: "INTEGER", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                    table.CheckConstraint("CK_Expense_Amount", "CAST(Amount AS NUMERIC) > 0");
                    table.CheckConstraint("CK_Expense_Category", "length(trim(Category)) BETWEEN 1 AND 80");
                    table.CheckConstraint("CK_Expense_Description", "length(trim(Description)) BETWEEN 1 AND 300");
                    table.ForeignKey(
                        name: "FK_Expenses_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_Date_Category",
                table: "Expenses",
                columns: new[] { "Date", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_InvoiceId_IsVoided",
                table: "Expenses",
                columns: new[] { "InvoiceId", "IsVoided" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Expenses");
        }
    }
}
