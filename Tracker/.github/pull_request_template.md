## 改了什么

<!-- 一句话说明本次改动的范围；一个 PR 只做一件事 -->

## 为什么改

<!-- 需求/问题背景，方案取舍，以及"为什么不用另一种做法" -->
<!-- 涉及设计决策时，先写 docs/ 下的设计说明（格式参考 08-optimistic-concurrency.md：代价 / 触发条件 / 回滚方式） -->

## 怎么验证

<!-- 编译、实跑冒烟、边界/异常/并发用例；贴出关键命令与结果 -->

- [ ] `dotnet build Tracker.csproj` 0 警告 0 错误
- [ ] 实跑冒烟：`/health`、`/openapi/v1.json`、`/api/products`、`/api/WorkItems` 均 200
- [ ] 正常 / 边界 / 异常 / 并发 四类用例
- [ ] 老接口回归（分页、并发、错误语义未受影响）

## 风险与回滚

<!-- 影响面、观察指标、回滚方式；数据库变更必须写明 Down() 与数据回填/双写方案 -->

## 自查清单

<!-- 完整版见 docs/09-enterprise-workflow.md 第 3.2 节与 docs/11-on-the-job-playbook.md 第 3 节 -->

- [ ] 入参校验完整，错误语义正确（400/404/409/412/428），未直接绑定/返回实体
- [ ] 数据库：索引、`AsNoTracking`、投影、分页上限、`Skip` 前稳定排序
- [ ] 并发与事务：唯一约束、幂等、并发令牌、`OriginalValue` 覆盖、事务边界
- [ ] 异步：`CancellationToken` 透传，无 `.Result` / `.Wait()`
- [ ] 日志与可观测：关键失败有结构化日志，可用 traceId 串联
- [ ] 配置/密钥不进仓库，新配置项有缺省回退
- [ ] 改过 `OnModelCreating` 已配套迁移，`Down()` 可回滚
- [ ] 未改动 `appsettings*.json` 与 `Properties/launchSettings.json`
