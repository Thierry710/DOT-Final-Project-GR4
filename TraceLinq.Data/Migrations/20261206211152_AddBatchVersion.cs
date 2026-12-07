using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TraceLinq.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBatchVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Batches");

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "Batches",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "Batches");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Batches",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }
    }
}
