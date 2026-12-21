using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

// ─────────────────────────────────────────────────────────────────────────────
// 【人工审查备注】空迁移（Empty Migration）
// Up/Down 都没有任何操作：应用它时唯一的实际变化是在 __EFMigrationsHistory
// 里插入一行 MigrationId，表结构一行不动。
// 常见成因：执行 migrations add 时的模型与快照没有差异（改了模型又改回去，
// 或只是想占一个迁移位）。它无害，但会让迁移历史多一条无内容记录。
// 注意：本迁移已被 migrations list 证实「已应用到库」，因此不能随手删除 ——
// 删除文件会让 __EFMigrationsHistory 里的记录找不到对应代码，
// 后续 migrations script / 回滚都会出错（AGENTS.md 第 3 节：已应用迁移不可 remove）。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChangeLengs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
