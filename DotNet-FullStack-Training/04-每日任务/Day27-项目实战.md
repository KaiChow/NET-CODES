# Day 27：为核心逻辑编写单元测试

## 1. 今天让项目多出什么

今天建起第一个测试项目 `tests/WorkTrackerPro.Tests`，用 xUnit 覆盖 PRD 5.1 / 5.2 的边界、DTO 模型校验与 `Result<T>` 契约，让「规则正确」第一次有自动化证据。

**看到什么算对**：`dotnet test tests/WorkTrackerPro.Tests.csproj` 输出「失败: 0，通过: 15，已跳过: 0，总计: 15」；测试项目通过 `ProjectReference` 引用 `api/WorkTrackerPro.Api.csproj`；`dotnet build` 0 错误；Day 19–26 的端点不受影响。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 之外的新支路——测试项目直接引用 `api` 程序集，验证 `Models` / `Services` / `DTOs` 里的纯逻辑，不启动服务、不连数据库。

**依赖前一天的哪个可运行结果**：Day 26 的统计接口、Day 22 的 `Result<T>` 与 `PrdRules`、Day 23 的 DTO 校验特性、Day 16 重建的 `api/` 项目（测试项目要引用它，若 `api/` 还没按 Day 16 建好，先回去走完那条命令链）。

**全局地图（沿用 Day 16，只标今天变化）**：链路不变；数据模型不变；API 契约表不变；今天新增 `tests/` 测试项目作为并行验证支路。

## 2. 先跑起来（知其然）

**第一步：确认离线缓存里有哪些测试包**（不联网、不装新包）：

```text
ls ~/.nuget/packages/xunit
ls ~/.nuget/packages/xunit.runner.visualstudio
ls ~/.nuget/packages/microsoft.net.test.sdk
ls ~/.nuget/packages/coverlet.collector
```

看到什么算对：`xunit 2.9.3`、`xunit.runner.visualstudio 3.1.5`（模板会用 `3.1.4`，本机离线可还原）、`microsoft.net.test.sdk 17.14.1`、`coverlet.collector 6.0.4` 都在。**`Moq` 与 `Microsoft.EntityFrameworkCore.InMemory` 都不在缓存里**——这个事实决定今天的测试策略，第 3 段会讲清。

**第二步：建测试项目并加项目引用**

```text
dotnet new xunit -n WorkTrackerPro.Tests -o tests -f net10.0 --no-restore
```

编辑 `tests/WorkTrackerPro.Tests.csproj`，在已有 `<ItemGroup>` 之后再插入一段项目引用（**这一步不能漏**，否则测试文件里 `using WorkTrackerPro.Api.Models;` 会报 `CS0246`）：

```text
  <ItemGroup>
    <ProjectReference Include="../api/WorkTrackerPro.Api.csproj" />
  </ItemGroup>
```

删掉模板自带的 `UnitTest1.cs`（只留自己的测试文件，避免留一个永远通过的占位测试）。

**第三步：写测试文件** `tests/PrdRulesTests.cs`（下面代码已在本机 `net10.0` 实跑验证，15 个用例全部通过）：

```csharp
using System.ComponentModel.DataAnnotations;
using WorkTrackerPro.Api.DTOs;
using WorkTrackerPro.Api.Models;
using WorkTrackerPro.Api.Services;

public class PrdRulesTests
{
    // 四类场景之「正常 / 非法输入 / 边界」：PRD 5.1 去首尾空格后仍不能为空
    [Theory]
    [InlineData("写讲义", true)]
    [InlineData("  写讲义  ", true)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("\t", false)]
    [InlineData("　", false)]                       // 全角空格也是 Unicode 空白
    public void IsTitleValid_边界用例(string? title, bool expected)
        => Assert.Equal(expected, PrdRules.IsTitleValid(title));

    // 四类场景之「边界 / 非法输入」：PRD 5.2 状态只能取约定枚举值
    [Theory]
    [InlineData(0, true)]                            // 0 是合法值 Open
    [InlineData(3, true)]
    [InlineData(99, false)]
    [InlineData(-1, false)]
    public void 状态值_必须过枚举白名单(int raw, bool defined)
        => Assert.Equal(defined, Enum.IsDefined(typeof(WorkItemStatus), raw));

    // Day 22 的结果契约：成功与失败都要有明确值
    [Fact]
    public void Result_成功与失败契约明确()
    {
        var ok = Result<int>.Ok(42);
        Assert.True(ok.IsSuccess);
        Assert.Equal(42, ok.Data);
        Assert.Null(ok.Error);

        var fail = Result<int>.Fail("任务不存在", "NotFound");
        Assert.False(fail.IsSuccess);
        Assert.Equal("NotFound", fail.Code);
        Assert.Equal("任务不存在", fail.Error);
    }

    // Day 23 的 DataAnnotations 校验：不启动 Web 主机也能验证 DTO 规则
    [Theory]
    [InlineData("", 1, false)]
    [InlineData("合法标题", 99, false)]
    [InlineData("合法标题", 1, true)]
    public void DTO_模型校验边界(string title, int status, bool expected)
    {
        var dto = new WorkItemCreateDto { Title = title, Status = status };
        var results = new List<ValidationResult>();
        var valid = Validator.TryValidateObject(
            dto, new ValidationContext(dto), results, validateAllProperties: true);
        Assert.Equal(expected, valid);
    }
}
```

**第四步：运行并看真实结果**

```text
dotnet restore tests/WorkTrackerPro.Tests.csproj
dotnet test tests/WorkTrackerPro.Tests.csproj
dotnet build api/WorkTrackerPro.Api.csproj
```

看到什么算对（已实跑验证）：

```text
已通过! - 失败:     0，通过:    15，已跳过:     0，总计:    15
```

`dotnet test` 会连带构建被引用的 `api` 项目；若报 `CS0246 未能找到类型或命名空间名 "WorkTrackerPro"`，一定是 `ProjectReference` 没加或路径写错（相对路径以 `tests/` 为基准是 `../api/...`）。

## 3. 再看为什么（所以然）

**数据流**：拿 `DTO_模型校验边界` 看，测试进程直接 `new WorkItemCreateDto` → `Validator.TryValidateObject` 读 `[Required]` / `[Range]` 特性并给出 `ValidationResult` → 断言 expected。全程没有 HTTP、没有容器、没有 `AppDbContext`、没有 SQL Server。这和 Day 28 的集成测试正好互补：单元测试验证「规则本身对不对」，集成测试验证「规则在真实请求链路上有没有被正确接上」。

**为什么今天的测试只覆盖纯逻辑**：`WorkItemService` 依赖具体的 `AppDbContext`（不是接口），要给它做隔离单元测试通常需要 Moq 或 EF Core InMemory provider，而**这两包都不在本机离线缓存里**（第 2 段第一步已确认）。按 `AGENTS.md`「不擅自升级 SDK / 框架 / 依赖」与「不引入当前任务不需要的复杂度」，今天不联网拉包、不为了测试重构生产代码去加一层 `IRepository`；把 Service 里依赖数据库的行为留给 Day 28 用 `WebApplicationFactory` 做集成测试覆盖。这是离线约束下的真实工程取舍，不是偷懒——公司里遇到内网/离线环境同样要这么判断。

`AGENTS.md` 第 6 节要求至少覆盖「正常、非法输入、数据不存在、边界 / 重复请求」四类场景。今天覆盖到前三类中的正常、非法输入、边界（`IsTitleValid` 的 7 个 InlineData、枚举白名单的 4 个、DTO 的 3 个），以及 `Result<T>` 的成功/失败契约；「数据不存在」与「重复请求」涉及数据库与端点，由 Day 28 的集成测试补上。四类场景在两天里合起来覆盖完整，不要为了凑数写永远通过的假测试。

**为什么不写更简单的那种**：新手直觉是「只测一个 happy path」或「测试里连真实训练库」：

```csharp
// 新手直觉版本：测试里连库，或断言永远为真
[Fact]
public void Test1() { Assert.True(true); }
```

具体崩在哪：

- `Assert.True(true)` 这类占位测试会混进通过数里，掩盖真实缺口；`AGENTS.md` 第 6 节禁止删除或跳过失败测试来伪造通过，占位测试是同一种自欺。
- 单元测试连真实训练库，会把「测试」变成「集成测试」：结果依赖库里当前数据，别人跑就失败，且 `AGENTS.md` 明确「不得为了通过测试修改真实业务数据」；`dotnet test` 也不该产生数据库副作用。
- 只测 `"写讲义"` 一个正常输入，就漏掉了 `"   "`（`[Required]` 挡不住）、全角空格、枚举 `0` 合法但 `99` 非法这些真正会出事的边界；`[Theory] + [InlineData]` 正是为了把边界摊开。

**失败路径**：`ProjectReference` 缺失 → `CS0246`；测试包版本与离线缓存不符 → `NU1301` / `NU1101`（本机模板生成的 `3.1.4` 可离线还原）；断言失败 → `dotnet test` 明确列出失败用例名与实际值，按 `AGENTS.md` 不得跳过或删掉它来「通过」；生产代码规则改了但测试没改 → 测试失败是**正确信号**，说明契约变了。

**按 Day 16 决策记录取用的分支写法**：

- 决策 2 **不允许完成后重开**：Day 22 Service 里那段状态流转判断今天没有单元测试覆盖（依赖 DbContext），Day 28 集成测试要用一个已 Done 的任务验证 400；允许重开则不需要这条用例。
- 决策 1 **软删除**：`HasQueryFilter` 的行为属于 EF Core 查询层，今天测不到，Day 28 用集成测试验证「删除后列表/统计不含该行」。
- 决策 5 非 UTC：今天没有时间断言，不受影响；Day 28 若加时间戳相关断言，口径要按记录走。

## 4. 自己改一遍

不动测试项目骨架，做同结构的一件事：给 `WorkItemUpdateDto` 的 `Operator` 与 `[StringLength]` 补一组 `[Theory]` 边界用例（空串、超长 101 字符、正常名字），用 `Validator.TryValidateObject` 断言；再给 `WorkItemPriority` 的白名单补一组 `InlineData`。

**自我检查信号**：`dotnet test` 的通过数从 15 增加且失败仍为 0；101 字符的用例确实返回 `false`（不是因为别的字段干扰）；`validateAllProperties: true` 不能漏，否则只验部分特性。能说出「为什么 `TryValidateObject` 要传 `validateAllProperties: true`」，就说明看懂了模型校验的执行方式。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：测试文件报 `CS0246 未能找到类型或命名空间名 "WorkTrackerPro"`。
根因：`tests/WorkTrackerPro.Tests.csproj` 里没有 `ProjectReference`，或路径写成了 `../WorkTrackerPro.Api.csproj`（少了 `api/` 一层）。
修复：按第 2 段加 `<ProjectReference Include="../api/WorkTrackerPro.Api.csproj" />`；用 `dotnet build tests/WorkTrackerPro.Tests.csproj` 单独确认引用是否解析。
下次如何识别：测试项目找不到生产代码的命名空间，先查项目引用，不是查 `using`。

**坑 2**
现象：`dotnet restore` 报 `NU1301` 或 `NU1101 找不到包 xunit.runner.visualstudio 3.1.4`。
根因：本机代理 502（基线报告 F1），模板引用的版本不在离线缓存里。
修复：确认 `~/.nuget/packages/xunit.runner.visualstudio` 下有 `3.1.5`，把 csproj 里的版本对齐到缓存里实际有的版本；**不要**改为联网安装或升级 `Microsoft.NET.Test.Sdk`。
下次如何识别：离线环境的包版本问题先查缓存目录，别急着改框架版本。

**坑 3**
现象：`dotnet test` 通过了但数量只有 1，或出现「已跳过」。
根因：模板的 `UnitTest1.cs` 没删；或测试类/方法命名不符合 xUnit 发现规则；或误加了 `[Fact(Skip = "...")]`。
修复：删掉占位测试；确认方法是 `public void` 且带 `[Fact]` / `[Theory]`；`AGENTS.md` 禁止跳过失败测试来伪造通过。
下次如何识别：通过数与预期不符，先看测试发现（discovery）结果，不是看断言。

**坑 4**
现象：某个断言失败，改测试期望值后就「通过」了。
根因：把测试当成要迁就的对象，而不是契约的守护者。
修复：先判断是生产代码规则变了还是测试写错了；按 `AGENTS.md`「新增业务规则必须新增或更新测试」，契约变化要两边同步并说明原因，不能单方面改期望值。
下次如何识别：断言失败先读实际值与 PRD 依据，不要直接改 expected。

## 6. 这一遍留下了什么

现在能独立做的事：在离线约束下建 xUnit 测试项目并引用 Web API 程序集；用 `[Theory]` / `[InlineData]` 摊开边界用例；用 `Validator.TryValidateObject` 不启主机地验证 DTO 规则；跑 `dotnet test` 并读懂通过/失败/跳过数。

现在能解释的事：单元测试与集成测试的分工；为什么 Moq / InMemory 不在缓存时不做隔离单测；`AGENTS.md` 四类测试场景在两天里怎么合起来覆盖；为什么占位测试和连真实库的「单测」都是坏味道；为什么断言失败不能直接改期望值；项目引用为什么是测试能编译的前提。

**还不理解的点**（自己填）：
-
-
