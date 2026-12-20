# Day 30：代码审查、README、演示数据与阶段复盘

## 1. 今天让项目多出什么

今天不新增功能，而是把 15 天的成果变成**可交付、可复核**的东西：按 `06-Codex规范/03-代码审查提示词.md` 做一次只读审查并输出分级问题清单、写一份能让另一位开发者按步骤启动的 `README.md`、整理一份可重复执行的演示数据脚本，并对照 `07-验收标准/阶段验收清单.md` 做阶段复盘。

**看到什么算对**：`git status --short` 里能看到本次产出的文件清单；审查报告按 P0–P3 分级、每条含文件路径与触发条件；`README.md` 里的启动命令逐条可执行（`dotnet restore` / `dotnet build` / `dotnet test` / `dotnet run` / 前端 5173）；演示数据脚本执行后能演示 PRD 第 8 节要求的「新增 → 分配 → 更新状态 → 评论 → 查看日志」闭环；两套测试仍失败 0。

**今天在链路的哪一段动刀**：不改动 `Browser → Controller → Service → DbContext → SQL Server` 的任何一段，只做**只读审查 + 文档与数据交付**。审查阶段按提示词要求不修改代码。

**依赖前一天的哪个可运行结果**：Day 29 的联调页面四条链路可用、Day 28 的集成测试与 Day 27 的单元测试全通过、Day 26 统计端点、Day 16 起的 `api/` 项目与已应用的 Migration。

**全局地图（沿用 Day 16，收尾）**：链路 15 天从最左端一路点亮到 Browser，今天不再改动；数据模型与 API 契约表定稿，作为 README 与阶段复盘的基准。

## 2. 先跑起来（知其然）

**第一步：只读盘点与审查输入**

```text
git status --short
git diff --stat
dotnet build api/WorkTrackerPro.Api.csproj
dotnet test tests/WorkTrackerPro.Tests.csproj
dotnet test tests/WorkTrackerPro.IntegrationTests/WorkTrackerPro.IntegrationTests.csproj
```

看到什么算对：build 0 错误，两套测试「失败 0」。把这些真实输出记进当日学习记录，不要把未运行的检查写成通过（`AGENTS.md` 第 6 节）。

**第二步：按审查提示词做只读审查**。把 `06-Codex规范/03-代码审查提示词.md` 的 12 条逐条对照，输出按 P0–P3 分级的问题清单。下面是本阶段**已知风险**的核对表，逐条确认现状并写进报告（有证据的判为问题，没证据的标「待验证」，审查阶段不改代码）：

| 核对项 | 依据 | 当前现状（需你复核） |
| --- | --- | --- |
| 幂等 / 重复提交 | 提示词第 7 条 | POST 重复提交会产生两条任务/评论，本期 PRD 不含幂等要求，列 P2 已知风险 |
| 并发写入 / 状态流转 | 提示词第 7 条、`AGENTS.md` 第 5 节 | 无乐观并发令牌，后写覆盖先写；状态流转按 Day 16 决策 2 在 Service 里有判断 |
| 认证与操作人 | PRD 第 3 节 | `CreatedBy` / `Operator` 由请求传入、默认 `system`，本期不含登录，列 P2 简化 |
| 时间口径 | Day 16 决策 5 | `DateTime.UtcNow` 与前端展示口径需在 README 明确，列 P2 待统一 |
| 枚举序列化口径 | Day 26 / Day 29 | 枚举默认序列化为数字，前端硬编码了一份映射，列 P2 待统一 |
| 依赖版本差异 | `AGENTS.md` 第 2 节 | `Microsoft.AspNetCore.Mvc.Testing 10.0.0` 与训练基线 10.0.15 不同，离线约束下已记录 |
| 模板残留 | 基线报告 F3 | `WeatherForecastController` / `WeatherForecast.cs` / `UseAuthorization()` 空跑是否仍在，列 P3 |
| 测试覆盖 | 提示词第 10 条 | 单元 15 例 + 集成 4 例起，四类场景是否齐全 |
| 无关重构 / 依赖升级 | 提示词第 11 条 | `git diff --stat` 里是否有超出当天任务的改动 |

审查报告每条按提示词要求写：文件路径、行号（可定位时）、触发条件、影响、修复建议。**没有证据的疑点标为「待验证」**，不要直接判定为缺陷。

**第三步：写 `api/README.md`**（让另一位开发者按步骤启动，PRD 第 8 节要求）。内容按下面的骨架填真实路径与命令，端口以 `Properties/launchSettings.json` 为准：

```text
# WorkTracker Pro API

## 环境
- .NET SDK 11.0.101，目标框架 net10.0
- SQL Server 本机具名实例，训练库 WorkTrackerPro_Training（Windows 集成认证）
- 连接串：appsettings.Development.json 的 ConnectionStrings:Tracker（该文件被 .gitignore 忽略，需自行创建，不提交）

## 启动
dotnet restore api/WorkTrackerPro.Api.csproj
dotnet build api/WorkTrackerPro.Api.csproj
dotnet ef database update --project api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https

## 验证
curl -k https://localhost:7029/openapi/v1.json
curl -k https://localhost:7029/health
curl -k "https://localhost:7029/api/workitems?page=1&pageSize=20"
dotnet test tests/WorkTrackerPro.Tests.csproj
dotnet test tests/WorkTrackerPro.IntegrationTests/WorkTrackerPro.IntegrationTests.csproj

## 前端联调
python -m http.server 5173 --directory web
打开 http://localhost:5173（CORS 白名单已包含该来源）

## 关键约定
- 业务规则以 03-项目需求/WorkTracker-Pro-PRD.md 为准；Day 16 的 5 个决策记录在 05-学习记录/
- 时间口径、删除方式、状态流转、枚举序列化按决策记录执行
- Migration 生成后必须审查 Up/Down；执行数据库更新前按 06-Codex规范/04-数据库变更安全提示词.md 检查
```

**第四步：整理可重复执行的演示数据脚本** `api/Data/SeedDemo.sql`（执行前按 `04-数据库变更安全提示词.md` 确认目标是本地训练库、说明预期变更；脚本只插入、不删除、不 DROP）：

```sql
SET NOCOUNT ON;
-- 演示数据：用于走通 PRD 第 8 节的「新增 → 分配 → 更新状态 → 评论 → 查看日志」闭环
-- 重复执行前请先核对是否已有同名数据，避免重复插入
INSERT INTO [User] (DisplayName, IsActive)
SELECT N'演示成员', 1
WHERE NOT EXISTS (SELECT 1 FROM [User] WHERE DisplayName = N'演示成员');

INSERT INTO [WorkItem]
    (Title, Description, Status, Priority, AssigneeId, DueDate, CreatedAt, UpdatedAt)
SELECT N'演示任务：从需求到交付', N'阶段复盘用', 0, 2,
       (SELECT TOP 1 Id FROM [User] WHERE DisplayName = N'演示成员'),
       '2026-12-31T00:00:00', '2026-12-20T09:00:00', '2026-12-20T09:00:00'
WHERE NOT EXISTS (SELECT 1 FROM [WorkItem] WHERE Title = N'演示任务：从需求到交付');
```

用 `WHERE NOT EXISTS` 让脚本可重复执行，避免「跑两次就多两行」——这是演示数据脚本与业务写操作的区别。

**第五步：演示闭环并核对**

```text
curl -k -i -X POST https://localhost:7029/api/workitems -H "Content-Type: application/json" -d '{"title":"复盘演示","status":0,"priority":1,"assigneeId":1}'
curl -k -i -X PUT https://localhost:7029/api/workitems/{id} -H "Content-Type: application/json" -d '{"title":"复盘演示","status":1,"priority":1,"assigneeId":1,"operator":"演示成员"}'
curl -k -i -X POST https://localhost:7029/api/workitems/{id}/comments -H "Content-Type: application/json" -d '{"content":"开始联调","createdBy":"演示成员"}'
curl -k "https://localhost:7029/api/workitems/{id}/logs"
curl -k "https://localhost:7029/api/workitems/statistics"
```

看到什么算对（把 `{id}` 换成 POST 返回的真实 id）：201 → 204 → 201 → 日志里有 `Status` 变化记录 → 统计 `total` 包含这条。逐条对照 `07-验收标准/阶段验收清单.md` 的阶段 3 六项：端到端 CRUD、筛选分页排序、评论日志统计、校验和错误处理、单元与集成测试、Vue 联调（本期以静态联调页面完成，需在复盘里注明载体差异）。

## 3. 再看为什么（所以然）

**数据流**：今天不产生新的请求链路，但审查的 12 条几乎每一条都能映射到这 15 天点亮的某一格——Controller/Service/EF Core 职责（Day 22）、DTO 与 Entity 是否混用（Day 19/20）、SQL 安全与分页排序白名单（Day 19/21）、事务与并发（Day 25）、时间/NULL/长度/外键（Day 16/17）、异常响应不泄漏内部信息（Day 23）、测试覆盖（Day 27/28）、无关重构与依赖升级（全程 `AGENTS.md`）。所以「复盘」不是写感想，是拿链路逐格核对证据。

**为什么审查阶段不改代码**：`03-代码审查提示词.md` 明确「审查阶段不修改代码」，因为审查产出的是**证据与优先级**，修复是另一次要列影响范围、等确认的变更；`AGENTS.md` 第 4 节也要求实施前说明准备修改的文件和原因。混在一起做，就无法说清「这个问题是原本就有的，还是修的时候引入的」。

**为什么不写更简单的那种**：新手直觉是「README 写一句 `dotnet run` 就行」「审查就是看代码顺不顺眼」「演示数据直接插几行」：

```sql
-- 新手直觉版本：不可重复执行、不说明目标库
INSERT INTO [WorkItem] (...) VALUES (...);
```

具体崩在哪：

- README 只写 `dotnet run`：另一位开发者会卡在连接串（被 `.gitignore` 忽略）、Migration 未应用、CORS 端口、测试命令上；PRD 第 8 节明确要求「README 能让另一位开发者按步骤启动项目」，这也是 `README.md` 第 7 节每日完成定义的延伸。
- 审查不分级、不带文件路径与触发条件：P0（数据丢失/安全）和 P3（建议优化）混在一起，无法决定先修什么；提示词要求「没有证据的疑点标为待验证」，凭感觉判定缺陷会误导修复方向。
- 演示数据脚本不带 `WHERE NOT EXISTS`、不说明目标库：跑两次就重复，且按 `04-数据库变更安全提示词.md` 任何 SQL 执行前都要确认目标库与预期变更；`AGENTS.md` 禁止未经确认执行破坏性操作。
- 把已知风险（幂等、并发、Operator 模拟、时间/枚举口径）藏起来不写：阶段复盘的价值正是把「本期没做但知道」的东西显式登记，Day 31 起的 FreightERP Lite 与阶段 5 企业级能力会接着处理这些点（路线阶段 5 的「并发和幂等有基本方案」）。

**失败路径与回滚**：审查发现 P0/P1 → 记录证据与修复建议、等确认后另起变更；`SeedDemo.sql` 执行前目标库不明确 → 按提示词第 8 条立即停止并询问；演示闭环里任一步 4xx/5xx → 用 Day 23 的 `ProblemDetails` 定位，不要改数据绕过；两套测试失败 → 按 `AGENTS.md` 不得跳过，先复现再修。

**按 Day 16 决策记录取用的分支写法**：复盘里把 5 个决策的**最终取值**逐条写进 README 的「关键约定」，并核对代码是否与之一致——决策 1 决定删除与级联、决策 2 决定状态流转判断、决策 3 决定评论端点数量、决策 4 决定 `AssigneeId` 可空性与校验、决策 5 决定时间赋值与前端展示。若某处代码与决策记录不一致，那是审查要报的 P1 问题，不是顺手改掉的小事。

## 4. 自己改一遍

不动交付物骨架，做同结构的一件事：把 `07-验收标准/阶段验收清单.md` 阶段 3 的六项逐条写成「验收项 → 证据文件/命令 → 结论（通过/待验证/未覆盖）」三列，并对每项给出一条可复跑的验证命令。再把审查报告里的 P2 已知风险按「影响面 → 建议放到哪一天处理」排序（对照 `01-学习路线/60天学习计划.md` 阶段 4/5 的主题）。

**自我检查信号**：六项都有证据命令且能复跑；「Vue 联调」一项如实标注「本期以静态联调页面完成」而不是写成 Vue 已建；风险排序能对应到路线里后续某天的主题。能说出「为什么『待验证』和『未覆盖』要分开写」，就说明看懂了证据与结论的区别。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：`git status --short` 里出现大量生成文件（`bin/`、`obj/`、`api/appsettings.Development.json`），或审查 diff 里混进无关改动。
根因：`.gitignore` 规则与生成目录、`appsettings.Development.json` 的忽略范围；`AGENTS.md` 禁止输出或提交敏感信息。
修复：`git check-ignore -v api/appsettings.Development.json` 确认；已被跟踪的用 `git rm --cached` 只移出索引；审查前先看清 diff 范围。
下次如何识别：交付前先看工作区状态，别把生成物当成果提交。

**坑 2**
现象：README 里的命令别人跑不通（连接串缺失、Migration 未应用、端口不对）。
根因：把本机特定的 `appsettings.Development.json`（被忽略）与 `launchSettings.json` 端口当成通用事实；基线报告 D 节标注过端口是推断值。
修复：README 里写明连接串需自行创建、端口以 `launchSettings.json` 为准；按 PRD 第 8 节让另一位开发者按步骤验证一遍。
下次如何识别：文档里的「本机恰好如此」要标成「需确认」，不能写成事实。

**坑 3**
现象：`SeedDemo.sql` 跑两次后演示数据重复，统计 `total` 与预期不符。
根因：脚本缺少 `WHERE NOT EXISTS` 或唯一性判断。
修复：按第 2 段的写法加存在性判断；重复数据按 `AGENTS.md` 处理训练库，不要为了对齐数字删真实业务数据。
下次如何识别：演示脚本要能重复执行，先看有没有幂等保护。

**坑 4**
现象：审查报告里把「感觉可能有问题」写成缺陷，或 P0 与 P3 混排。
根因：没按 `03-代码审查提示词.md` 要求给文件路径、触发条件、影响与证据，也没按严重程度排序。
修复：每条补证据，无证据标「待验证」；按 P0 数据丢失/安全、P1 主要功能错误、P2 边界/维护性/测试不足、P3 建议优化排序；审查阶段不改代码。
下次如何识别：审查结论要能被别人用同一条命令复现。

## 6. 这一遍留下了什么

现在能独立做的事：按 12 条审查清单做只读审查并输出 P0–P3 分级问题；写一份能让别人按步骤启动的 README；整理可重复执行、说明目标库的演示数据脚本；用演示闭环与阶段验收清单逐项对照证据。

现在能解释的事：审查 12 条分别对应链路哪一格；为什么审查阶段不改代码；为什么 README 要写连接串与 Migration 而不是只写 `dotnet run`；为什么演示脚本要幂等；为什么已知风险要显式登记而不是藏起来；5 个决策怎么在收尾时核对代码一致性。

**还不理解的点**（自己填）：
-
-
