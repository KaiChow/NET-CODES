using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WEB.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateModelsAndContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Comments_WorkItems_WorkItemId1",
                table: "Comments");

            migrationBuilder.DropIndex(
                name: "IX_Comments_WorkItemId1",
                table: "Comments");

            migrationBuilder.DropColumn(
                name: "WorkItemId1",
                table: "Comments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WorkItemId1",
                table: "Comments",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Comments_WorkItemId1",
                table: "Comments",
                column: "WorkItemId1");

            migrationBuilder.AddForeignKey(
                name: "FK_Comments_WorkItems_WorkItemId1",
                table: "Comments",
                column: "WorkItemId1",
                principalTable: "WorkItems",
                principalColumn: "Id");
        }
    }
}
