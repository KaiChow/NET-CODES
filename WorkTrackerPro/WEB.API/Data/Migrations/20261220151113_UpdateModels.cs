using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

// ─────────────────────────────────────────────────────────────────────────────
// 【人工审查备注】AlterColumn 型迁移
// 成因链：把 AppDbContext 里的 HasMaxLength 从 1000 改成 2000（WorkItem.Description
// 与 Comment.Content）→ 当前模型与 AppDbContextModelSnapshot.cs 出现差异
// → EF 生成两条 AlterColumn，并同步更新快照与 .Designer.cs。
//
// 风险判断（数据库变更安全检查第 5 条）：
//  · 这是「列放宽」nvarchar(1000) → nvarchar(2000)，已有数据不会被截断，风险低；
//  · Down() 是「列收窄」，若库中已有超过 1000 字符的数据，回滚会失败或丢数据；
//  · oldClrType / oldType / oldMaxLength 记录了旧状态，是 Down 能精确还原的依据。
// 这也印证了 Day17 的说明：快照是累积的，反复改长度会留下一串翻转脚本，
// 所以长度这类契约应尽量在建模时一次定好。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "WorkItems",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Content",
                table: "Comments",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "WorkItems",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(2000)",
                oldMaxLength: 2000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Content",
                table: "Comments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(2000)",
                oldMaxLength: 2000);
        }
    }
}
