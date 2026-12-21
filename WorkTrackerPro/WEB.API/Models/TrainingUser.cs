// TrainingUser：PRD 第 4 节的「User（训练数据）」，用种子/模拟数据代表可分配的人。
// 注意它不是认证账号：PRD 明确本期不含正式注册登录与 RBAC，
// 所以类里没有密码、角色、邮箱等字段，Program.cs 也没有 UseAuthentication。
// 表名由 AppDbContext 的 ToTable("Users") 决定，与类名、DbSet 名（Users）都无关。

namespace WEB.API.Models
{
    public class TrainingUser
    {
        public int Id { get; set; }

        // 必填、最长 100（IsRequired().HasMaxLength(100) → nvarchar(100) NOT NULL）。
        public string DisplayName { get; set; } = string.Empty;

        // 是否有效。为 PRD 5.3「负责人必须存在且有效（如果指定负责人）」预留校验依据：
        // 后续 Service 在写入 AssigneeId 前，应同时查存在性与 IsActive，
        // 而不是只靠外键保证「存在」——外键挡不住「已停用用户」。
        public bool IsActive { get; set; }
    }
}
