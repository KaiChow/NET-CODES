# FreightERP Lite — 货代询价报价训练项目 PRD

版本：1.0（训练项目）
定位：模拟货代后台系统的一个小型业务闭环。用于练习真实业务建模，不代表完整货代系统。

## 1. 业务目标

支持销售 / 操作人员维护客户、登记询价、制作报价、维护费用明细、提交报价、确认报价并生成订单。

## 2. 本期范围

包含：
- 客户基础资料；
- 询价登记、列表、详情；
- 报价主表；
- 报价费用明细；
- 报价版本；
- 报价提交、确认、拒绝；
- 确认报价转订单；
- 查询、分页、基础统计；
- 操作记录和测试。

不包含：
- 船期 / 航线实时查询；
- 承运商接口；
- 财务收付款、发票；
- 复杂审批流；
- 多币种汇率服务；
- 生产级权限体系；
- 微服务和消息队列。

## 3. 角色

训练阶段可使用模拟角色：
- 销售：维护客户、登记询价、创建报价；
- 主管：审核 / 确认报价（具体权限后续实现）；
- 操作：查看已生成订单。

真实权限必须由后端校验。

## 4. 核心实体建议

### Customer
- Id、CustomerCode、Name、ContactName、Phone、Email、Address、IsActive、CreatedAt

### Inquiry
- Id、InquiryNo、CustomerId、TransportMode、Origin、Destination、CargoDescription、CargoWeight、CargoVolume、ExpectedDepartureDate、Status、CreatedAt、CreatedBy

### Quote
- Id、QuoteNo、InquiryId、VersionNo、CurrencyCode、Status、ValidUntil、Subtotal、TotalAmount、CreatedAt、SubmittedAt、ConfirmedAt

### QuoteCharge
- Id、QuoteId、ChargeCode、ChargeName、Unit、Quantity、UnitPrice、Amount、Remark、SortOrder

### FreightOrder
- Id、OrderNo、InquiryId、QuoteId、CustomerId、Status、CreatedAt

### BusinessLog
- Id、EntityType、EntityId、Action、Detail、Operator、CreatedAt

字段、精度、长度、唯一约束和删除策略需在编码前形成数据字典；不要直接把这份建议字段当作已确认的生产业务规则。

## 5. 核心业务规则

1. 询价必须关联有效客户。
2. 报价必须关联询价，费用明细属于某一报价版本。
3. 报价金额由费用明细计算，服务端重新计算，不信任前端提交的合计金额。
4. 金额字段使用 `decimal`，明确小数位和舍入策略。
5. 报价提交后应保留版本快照；修改已提交报价时应创建新版本还是撤回后编辑，需明确规则。
6. 只有满足状态规则的报价才可确认。
7. 确认报价并生成订单必须保证一致性。
8. 同一报价重复确认不得生成多个订单；应通过唯一约束 / 幂等判断等方式防护。
9. 币种必须明确；本训练版可先限制单份报价只使用一种币种，但必须在需求中明示。
10. 状态变化应记录操作日志。

## 6. 建议状态

Inquiry：Draft / Quoting / Converted / Cancelled
Quote：Draft / Submitted / Confirmed / Rejected / Expired
Order：Created / Processing / Completed / Cancelled

状态机只是训练初稿。允许的状态迁移、回退、撤销必须在实现前确认。

## 7. API 建议

| 方法 | 路径 | 用途 |
|---|---|---|
| GET/POST | `/api/customers` | 客户列表 / 新增 |
| GET/PUT | `/api/customers/{id}` | 客户详情 / 更新 |
| GET/POST | `/api/inquiries` | 询价列表 / 新增 |
| GET | `/api/inquiries/{id}` | 询价详情 |
| POST | `/api/inquiries/{id}/quotes` | 创建报价版本 |
| GET | `/api/quotes/{id}` | 报价详情及费用 |
| PUT | `/api/quotes/{id}` | 编辑草稿报价 |
| POST | `/api/quotes/{id}/submit` | 提交报价 |
| POST | `/api/quotes/{id}/confirm` | 确认报价 |
| POST | `/api/quotes/{id}/reject` | 拒绝报价 |
| POST | `/api/quotes/{id}/convert-order` | 转订单 |
| GET | `/api/orders` | 订单列表 |

具体 API 命名遵循实际仓库规范；不要在未确认前同时实现多个重复的确认 / 转单入口。

## 8. 关键业务场景

### 场景 A：登记询价
选择客户，填写运输方式、起运地、目的地、货物信息，保存询价。

### 场景 B：制作报价
为询价创建报价，录入费用明细，服务端计算合计。保存草稿并提交。

### 场景 C：客户确认
检查报价状态、有效期和业务权限。确认后更新状态并记录操作日志。

### 场景 D：转订单
在一个事务中检查报价可转单、创建订单、更新关联状态并写入日志。失败时回滚。重复请求不得生成重复订单。

## 9. 前端页面建议

- 客户列表 / 编辑；
- 询价列表 / 详情；
- 报价编辑页：报价基础信息 + 费用明细表格 + 合计；
- 报价详情：版本、状态、操作记录；
- 订单列表 / 详情。

## 10. 验收标准

- 完成客户 → 询价 → 报价 → 确认 → 订单的端到端闭环；
- 报价合计由后端计算；
- 报价版本可追溯；
- 非法状态迁移被拒绝；
- 重复转单不会生成重复订单；
- 转单失败时数据库无部分写入；
- 关键规则有单元测试和集成测试；
- 提供 API 示例、数据库结构说明和演示步骤。

## 11. 必须先澄清的业务问题

- 运输方式和货物字段有哪些必填规则？
- 费用项目由固定字典还是自由输入？
- 是否允许负数费用、折扣、税费？
- 是否支持多币种？汇率由谁维护？
- 报价版本如何创建、提交、作废？
- 谁能确认报价？确认后能否撤销？
- 一份询价能否生成多个订单？
- 订单编号规则是什么？
- 业务日志需要记录哪些字段？

这些问题未确认前，AI 必须标记为待确认，不得自行补全。
