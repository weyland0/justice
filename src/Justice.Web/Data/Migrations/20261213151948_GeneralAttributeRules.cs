using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Justice.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class GeneralAttributeRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScaleOptions_ScaleId_Novelty_Qualification",
                table: "ScaleOptions");

            migrationBuilder.AddColumn<string>(
                name: "AttributesKey",
                table: "ScaleOptions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""UPDATE "ScaleOptions" SET "AttributesKey"=upper(encode(sha256(convert_to("AttributesJson",'UTF8')),'hex'));""");

            migrationBuilder.CreateIndex(
                name: "IX_ScaleOptions_ScaleId_AttributesKey",
                table: "ScaleOptions",
                columns: new[] { "ScaleId", "AttributesKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ScaleOptions_ScaleId_AttributesKey",
                table: "ScaleOptions");

            migrationBuilder.DropColumn(
                name: "AttributesKey",
                table: "ScaleOptions");

            migrationBuilder.CreateIndex(
                name: "IX_ScaleOptions_ScaleId_Novelty_Qualification",
                table: "ScaleOptions",
                columns: new[] { "ScaleId", "Novelty", "Qualification" },
                unique: true);
        }
    }
}
