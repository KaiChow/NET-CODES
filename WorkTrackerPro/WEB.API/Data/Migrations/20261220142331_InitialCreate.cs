using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

// ─────────────────────────────────────────────────────────────────────────────
// 【人工审查备注，非 EF 生成内容；重新生成/remove 迁移时这些注释会丢失】
//
// Migration 的本质：EF 把「当前模型」与 AppDbContextModelSnapshot.cs 做差异比较，
// 把差异固化成 Up()/Down() 两段 C# 操作，再由 migrations script 翻译成 T-SQL。
// 应用迁移时，除了执行 SQL，还会往 __EFMigrationsHistory 插入 MigrationId，
// 数据库据此判断哪些已应用（migrations list 里看到的 (Pending) 就是差集）。
// 因此「已应用的迁移」不能改、不能删：改了不会重跑，还会让快照与库结构永久分歧。
//
// AGENTS.md 第 3 节要求生成后逐段检查 Up/Down；本文件已按此审查，结论：
//  · 四张表、外键约束、索引齐全，符合 PRD 第 4 节；
//  · Down 的 DROP TABLE 顺序正确（先从表后主表）；
//  · 唯一异常是 Comments 表多出 WorkItemId1 列（详见 Up 内注释），是模型缺陷的历史产物。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 建表顺序是「先主表、后从表」：Users → WorkItems → Comments / WorkItemLogs。
            // 原因：从表的 FOREIGN KEY 必须引用已存在的表及其主键列，反过来会直接建表失败。
            // Id 列上的 .Annotation("SqlServer:Identity", "1, 1") 对应主键自增 IDENTITY(1,1)。
            //
            // 关系与删除行为对照 AppDbContext：
            //  · FK_WorkItems_Users_AssigneeId      → ON DELETE SET NULL（删用户，任务保留）
            //  · FK_Comments_WorkItems_WorkItemId   → ON DELETE CASCADE（删任务，带走评论）
            //  · FK_WorkItemLogs_WorkItems_WorkItemId → ON DELETE CASCADE（删任务，带走日志）
            // 两类从表都用 Cascade，避免行为不一致；SetNull 也避开 SQL Server 多级联路径限制。
            //
            // 索引：IX_WorkItems_Status_CreatedAt（组合，最左前缀 Status）
            //       IX_WorkItems_AssigneeId、IX_Comments_WorkItemId、IX_WorkItemLogs_WorkItemId
            //       （外键列建索引，支撑筛选与删除时找从表行）。
            //
            // ⚠ 已知历史缺陷：Comments 表里的 WorkItemId1 列及
            // FK_Comments_WorkItems_WorkItemId1 / IX_Comments_WorkItemId1 是多余的。
            // 成因：当时 AppDbContext 用 HasOne<WorkItem>() 配关系，而 Comment 类又有
            // WorkItem 导航属性，EF 判定为两条关系，给第二条自动生成了影子属性。
            // 模型侧已修复为 HasOne(cm => cm.WorkItem)，但本迁移已应用到库，
            // 清理需新增一条含 DROP COLUMN/DROP INDEX/DROP CONSTRAINT 的迁移；
            // 按 AGENTS.md 与「数据库变更安全提示词」，未经用户确认不生成、不执行。
            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WorkItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    AssigneeId = table.Column<int>(type: "int", nullable: true),
                    DueDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkItems_Users_AssigneeId",
                        column: x => x.AssigneeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Comments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkItemId = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedBy = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    WorkItemId1 = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Comments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Comments_WorkItems_WorkItemId",
                        column: x => x.WorkItemId,
                        principalTable: "WorkItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Comments_WorkItems_WorkItemId1",
                        column: x => x.WorkItemId1,
                        principalTable: "WorkItems",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "WorkItemLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkItemId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OldValue = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NewValue = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Operator = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkItemLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkItemLogs_WorkItems_WorkItemId",
                        column: x => x.WorkItemId,
                        principalTable: "WorkItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Comments_WorkItemId",
                table: "Comments",
                column: "WorkItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Comments_WorkItemId1",
                table: "Comments",
                column: "WorkItemId1");

            migrationBuilder.CreateIndex(
                name: "IX_WorkItemLogs_WorkItemId",
                table: "WorkItemLogs",
                column: "WorkItemId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_AssigneeId",
                table: "WorkItems",
                column: "AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkItems_Status_CreatedAt",
                table: "WorkItems",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // 回滚必须与 Up 严格逆序：先删从表（Comments、WorkItemLogs），
            // 再删 WorkItems，最后删 Users。若先删主表，SQL Server 会因为
            // 仍有外键引用而报「无法删除对象，因为该对象正由 FOREIGN KEY 约束引用」。
            // 这也是 Day17 第 4 节自我检查信号里强调的审查点。
            migrationBuilder.DropTable(
                name: "Comments");

            migrationBuilder.DropTable(
                name: "WorkItemLogs");

            migrationBuilder.DropTable(
                name: "WorkItems");

            migrationBuilder.DropTable(
                name: "Users");
        }
    }
}
