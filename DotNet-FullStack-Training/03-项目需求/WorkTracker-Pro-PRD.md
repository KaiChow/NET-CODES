# WorkTracker Pro — 项目需求文档

版本：1.0（训练项目）
定位：从简单 CRUD 逐步过渡到企业后台业务模块。不是生产级项目模板。

## 1. 项目目标

构建一个任务管理后台，支持任务创建、分配、状态维护、评论、操作记录和基础统计。通过该项目掌握 ASP.NET Core Web API、EF Core、SQL Server、DTO、Service、分页、验证和测试。

## 2. 范围

### 本期包含
- 任务列表、详情、新增、编辑、删除；
- 标题、描述、状态、优先级、负责人、截止日期；
- 按标题、状态、优先级、负责人筛选；
- 分页、排序；
- 任务评论；
- 操作日志；
- 基础统计；
- 自动化测试。

### 本期不包含
- 正式用户注册 / 登录；
- 复杂 RBAC；
- 实时通知；
- 文件附件；
- Redis、消息队列、微服务；
- 多租户。

## 3. 用户角色

训练阶段使用模拟用户或种子数据：
- 管理员：查看和维护全部任务；
- 普通成员：查看任务、参与评论（权限规则可在后续阶段扩展）。

## 4. 核心实体

### WorkItem
- Id：主键
- Title：必填，长度上限由实现确定并与数据库一致
- Description：可空
- Status：Open / InProgress / Done / Cancelled（状态值应集中定义）
- Priority：Low / Normal / High / Urgent
- AssigneeId：可空
- DueDate：可空
- CreatedAt、UpdatedAt
- IsDeleted：是否软删除（如采用，必须统一查询过滤和恢复策略；第一版可先物理删除并明确说明）

### Comment
- Id、WorkItemId、Content、CreatedBy、CreatedAt

### WorkItemLog
- Id、WorkItemId、Action、OldValue、NewValue、Operator、CreatedAt

### User（训练数据）
- Id、DisplayName、IsActive

## 5. 业务规则

1. 标题不能为空，去除首尾空格后仍不能为空。
2. 任务状态只能取约定枚举值。
3. 负责人必须存在且有效（如果指定负责人）。
4. 完成任务后仍保留历史记录。
5. 删除任务时评论和日志的处理方式必须明确，遵循数据库关系约束。
6. 更新任务时记录关键字段变化。
7. 分页参数必须限制范围；排序字段使用白名单。
8. 所有写操作返回明确成功 / 失败结果。

## 6. API 契约（建议）

| 方法 | 路径 | 用途 |
|---|---|---|
| GET | `/api/workitems` | 分页、筛选、排序 |
| GET | `/api/workitems/{id}` | 详情 |
| POST | `/api/workitems` | 新增 |
| PUT | `/api/workitems/{id}` | 更新 |
| DELETE | `/api/workitems/{id}` | 删除 |
| GET | `/api/workitems/{id}/comments` | 评论列表 |
| POST | `/api/workitems/{id}/comments` | 新增评论 |
| GET | `/api/workitems/{id}/logs` | 操作记录 |
| GET | `/api/workitems/statistics` | 统计 |

分页响应建议：`items`、`total`、`page`、`pageSize`。具体命名与项目现有 API 规范保持一致。

## 7. 前端页面建议

- 任务列表：筛选区、统计摘要、表格、分页；
- 新建 / 编辑：表单；
- 任务详情：基本信息、评论、操作记录；
- 统计：按状态、优先级聚合。

前端可以使用用户熟悉的 Vue，但不得把前端校验当成后端安全边界。

## 8. 验收标准

- CRUD 和筛选分页可用；
- 输入校验和错误响应明确；
- 数据正确持久化到 SQL Server；
- 关键业务逻辑有单元测试；
- API 核心路径有集成测试；
- 能演示新增 → 分配 → 更新状态 → 评论 → 查看日志；
- README 能让另一位开发者按步骤启动项目。

## 9. 需求待确认项

- 删除采用物理删除还是软删除；
- 是否允许任务完成后再次打开；
- 评论是否允许编辑 / 删除；
- 负责人是否必须；
- 时间统一采用 UTC 存储还是沿用团队既有时间策略。

训练实现前先记录决策，不要让 AI 擅自决定。
