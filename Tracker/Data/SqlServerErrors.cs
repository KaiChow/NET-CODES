using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Tracker.Data
{
    // ========================================================================
    // SqlServerErrors：把 SQL Server 的「错误编号」翻译成业务可读的语义判断
    // ----------------------------------------------------------------------------
    // 【为什么需要它】EF Core 会把数据库驱动抛出的原始异常包在
    // DbUpdateException.InnerException 里。业务代码若直接写
    //   exception.InnerException is SqlException { Number: 2601 or 2627 }
    // 就把"魔法数字"和 provider 细节散落在控制器里，换数据库或改版本都要到处改。
    // 集中成 internal static 的语义化方法后，控制器只表达"这是唯一键冲突吗"。
    //
    // internal：只在当前程序集内可见，不对外暴露成公共 API；
    // static：无状态，只是一组纯判断函数，不需要实例化。
    // ========================================================================
    internal static class SqlServerErrors
    {
        // 2601：唯一索引上出现重复键（Cannot insert duplicate key in unique index）。
        // 2627：主键或唯一约束冲突（Violation of PRIMARY KEY or UNIQUE KEY constraint）。
        // 两者都是"想插入重复值"，ProductsController.Create 用它把异常转成 HTTP 409 Conflict。
        //
        // `is SqlException { Number: 2601 or 2627 }` 是 C# 的属性模式（property pattern）：
        // 一次完成「类型判断 + 取 Number 属性 + 或模式比较」，比连写 as / if 更紧凑。
        // 它同时保证 InnerException 为 null 时安全返回 false，不会空引用。
        public static bool IsUniqueViolation(DbUpdateException exception) =>
            exception.InnerException is SqlException { Number: 2601 or 2627 };

        // 547：约束冲突，常见于外键引用了不存在的行，或 CHECK 约束被违反。
        // 本项目两张表之间没有外键，因此这个方法目前只是预留：
        // 将来给 WorkItem 加"所属商品"等关联时，可直接复用来返回 409/400。
        public static bool IsConstraintViolation(DbUpdateException exception) =>
            exception.InnerException is SqlException { Number: 547 };

        // 【配套用法：异常过滤器】ProductsController 里写的是
        //   catch (DbUpdateException exception) when (SqlServerErrors.IsUniqueViolation(exception))
        // when 是异常过滤器，条件不成立时这个 catch 块「根本不进入」，
        // 异常继续向上抛给全局处理，原始堆栈保持完整。
        // 若改成在 catch 内部 if 判断再 throw，会重置堆栈、影响排查。
    }

}
