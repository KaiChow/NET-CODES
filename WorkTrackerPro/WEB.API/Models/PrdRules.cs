// ─────────────────────────────────────────────────────────────────────────────
// PrdRules：把 PRD 第 5 节的业务规则集中成「纯函数」。
// 设计原理：不依赖 HTTP 上下文、不依赖 AppDbContext、无副作用，
// 因此既能被 Controller/Service 复用，又能在不启动 Web 主机、不连数据库的情况下单测
// （Day27 的 PrdRulesTests 正是这个思路）。
// 位置意义：它是 API 层的第一道防线。数据库列只是 int，没有 CHECK 约束，
// 枚举合法性只能靠这里 + DTO 的 DataAnnotations 校验挡住（PRD 5.2）。
// ─────────────────────────────────────────────────────────────────────────────

namespace WEB.API.Models
{
    public static class PrdRules
    {
        // PRD 5.1「标题不能为空，去除首尾空格后仍不能为空」。
        // 用 IsNullOrWhiteSpace 而不是 Trim() == "" 的原因：
        // ① 一次调用同时覆盖 null、""、"   "、\t 和全角空格等 Unicode 空白；
        // ② 只判断、不修改入参（校验与规范化是两件事，Trim 存库应由 Service/DTO 决定）；
        // ③ 纯判断无分配，便于用 [Theory] + InlineData 覆盖边界用例。
        public static bool IsTitleValid(string? title) => !string.IsNullOrWhiteSpace(title);
    
        // PRD 5.2「任务状态只能取约定枚举值」。
        // Enum.IsDefined 检查该整数是否真的在枚举定义里，能挡住 99、-1 这类越界值；
        // 原理是枚举底层为 int，模型绑定时任意 int 都能进来，而 HasConversion<int>()
        // 只负责「怎么存」，不负责「能不能存」——合法性必须在这一层判定。
        // 为什么按类型拆成两个方法：WorkItemStatus 与 WorkItemPriority 的值域恰好都是 0~3，
        // 若写成 IsDefined(Status) || IsDefined(Priority)，任意 0~3 都会通过，
        // 校验等于失效；分开后调用方才能明确表达「我在校验哪个字段」。
        public static bool IsStatusEnumValid(int value) => Enum.IsDefined(typeof(WorkItemStatus), value);

        // 同上：优先级字段单独校验，避免与状态枚举值域混淆。
        public static bool IsPriorityEnumValid(int value) => Enum.IsDefined(typeof(WorkItemPriority), value);
    }
}
