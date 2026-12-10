using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProgLab.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProvisionalScore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_provisional",
                table: "answers",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_provisional",
                table: "answers");
        }
    }
}
