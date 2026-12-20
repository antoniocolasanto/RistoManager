using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RistoManager.Infrastructure.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Phase6Menu : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MenuDishes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 160, nullable: false),
                    RecipeId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Price = table.Column<decimal>(type: "TEXT", nullable: false),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                    Revision = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MenuDishes", x => x.Id);
                    table.CheckConstraint("CK_MenuDish_Name", "length(trim(Name)) BETWEEN 1 AND 160");
                    table.CheckConstraint("CK_MenuDish_Price", "CAST(Price AS NUMERIC) > 0");
                    table.ForeignKey(
                        name: "FK_MenuDishes_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalTable: "Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MenuDishes_IsArchived_Name",
                table: "MenuDishes",
                columns: new[] { "IsArchived", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_MenuDishes_RecipeId",
                table: "MenuDishes",
                column: "RecipeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MenuDishes");
        }
    }
}
