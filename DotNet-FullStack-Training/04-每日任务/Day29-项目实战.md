# Day 29：前端联调（分页、筛选、表单、异常提示）

## 1. 今天让项目多出什么

今天把 API 与前端真正接起来：API 侧加 CORS 放行，前端侧做一个能跑的联调页面，验证 PRD 第 7 节要求的分页、筛选、表单与异常提示四条链路，并确认「前端校验不是后端安全边界」。

**看到什么算对**：浏览器打开 `http://localhost:5173` 能看到任务列表并翻页；筛选条件改变后 `total` 与 `items` 同步变化；提交空标题时页面显示后端返回的 `ProblemDetails` 文案而不是笼统的「失败」；浏览器 Network 里没有 CORS 报错；`dotnet build` 0 错误、两套测试仍全通过。

**今天在链路的哪一段动刀**：`Browser → Controller → Service → DbContext → SQL Server` 的第一格真正接上 `Browser`，同时在管线入口加 CORS。

**依赖前一天的哪个可运行结果**：Day 28 的集成测试失败 0、Day 26 的统计端点、Day 23 的统一错误响应、Day 19/21 的列表与筛选、Day 20 的 POST、`api/` 可启动且 `appsettings.Development.json` 连接串有效。

**全局地图（沿用 Day 16，只标今天变化）**：链路今天全通（含 Browser）；数据模型不变；API 契约表不变（前端消费已实现的端点）。

## 2. 先跑起来（知其然）

**第一步：只读盘点前端环境**（不联网安装）

```text
node --version
npm --version
npm cache ls vue
npm cache ls vite
```

看到什么算对：`node v22.23.4`、`npm 10.9.9`，而 `npm cache ls vue` / `npm cache ls vite` **无输出**（本机 npm 缓存为空）。基线报告 H 节把 `web/` 留到 Day 29、建议 Vue 3 + Vite + TypeScript（端口 5173），但基线报告 F1 记录本机代理 502、`api.nuget.org` 不可达；npm 侧同样没有缓存，所以 `npm create vue` / `npm install` 会失败。**今天不卡在这上面**：联调要验证的是 API 契约与前端消费逻辑，脚手架只是载体，用一个不需要构建的静态页面 + `python -m http.server` 就能跑通同样的四件事；网络恢复后再按基线报告换成 Vue 3 + Vite，页面里的 fetch 逻辑可以原样迁移。

若想先确认这个判断，可以试一次（允许失败，看到 `ENOTFOUND` / `ETIMEDOUT` 或代理 502 就是预期结果）：

```text
npm create vue@latest web -- --yes
```

**第二步：API 侧加 CORS**。编辑 `api/Program.cs`，在 `builder.Services.AddControllers()` 附近加注册、在 `UseHttpsRedirection()` 之后 `MapHealthChecks` 之前加使用（顺序要正确）：

```csharp
builder.Services.AddCors(options =>
{
    options.AddPolicy("WebDev", policy => policy
        .WithOrigins("http://localhost:5173")
        .AllowAnyHeader()
        .AllowAnyMethod());
});

// ... var app = builder.Build(); 之后
app.UseCors("WebDev");
```

只放行 `http://localhost:5173` 这一个来源，不用 `AllowAnyOrigin()`——本期是本地训练联调，最小放行面是 `AGENTS.md` 的安全习惯。改完 `dotnet build api/WorkTrackerPro.Api.csproj` 确认 0 错误。

**第三步：写联调页面**。建 `web/index.html`（不需要构建工具，原生 `fetch` + ES 模块即可）：

```html
<!DOCTYPE html>
<html lang="zh-CN">
<head>
  <meta charset="UTF-8" />
  <title>WorkTracker Pro 联调</title>
  <style>
    body { font-family: system-ui, sans-serif; margin: 24px; max-width: 900px; }
    .row { display: flex; gap: 8px; flex-wrap: wrap; margin-bottom: 12px; }
    table { border-collapse: collapse; width: 100%; }
    th, td { border: 1px solid #ccc; padding: 6px 8px; text-align: left; }
    .error { color: #b00; margin: 8px 0; min-height: 20px; }
  </style>
</head>
<body>
  <h1>任务列表（Day 29 联调）</h1>

  <div class="row">
    <select id="status">
      <option value="">全部状态</option>
      <option value="0">Open</option>
      <option value="1">InProgress</option>
      <option value="2">Done</option>
      <option value="3">Cancelled</option>
    </select>
    <select id="priority">
      <option value="">全部优先级</option>
      <option value="0">Low</option><option value="1">Normal</option>
      <option value="2">High</option><option value="3">Urgent</option>
    </select>
    <button id="reload">查询</button>
    <button id="prev">上一页</button>
    <button id="next">下一页</button>
    <span id="pager"></span>
  </div>

  <div class="row">
    <input id="title" placeholder="新任务标题" />
    <button id="create">新建</button>
  </div>
  <div class="error" id="error"></div>

  <table>
    <thead><tr><th>Id</th><th>标题</th><th>状态</th><th>优先级</th><th>负责人</th><th>创建时间</th></tr></thead>
    <tbody id="rows"></tbody>
  </table>

  <script type="module">
    const API = 'https://localhost:7029';
    let page = 1;
    const pageSize = 5;

    // 统一消费 Day 23 的 ProblemDetails：把 detail / errors 变成人能看懂的提示
    async function readProblem(resp) {
      const body = await resp.json().catch(() => null);
      if (!body) return `请求失败（${resp.status}）`;
      const details = body.errors
        ? Object.values(body.errors).flat().join('；')
        : (body.detail || body.title || '请求失败');
      return details;
    }

    async function load() {
      const status = document.getElementById('status').value;
      const priority = document.getElementById('priority').value;
      const params = new URLSearchParams({ page, pageSize });
      if (status !== '') params.set('status', status);
      if (priority !== '') params.set('priority', priority);

      const resp = await fetch(`${API}/api/workitems?${params}`);
      const error = document.getElementById('error');
      if (!resp.ok) { error.textContent = await readProblem(resp); return; }
      error.textContent = '';

      const data = await resp.json();
      document.getElementById('rows').innerHTML = data.items.map(x => `
        <tr><td>${x.id}</td><td>${x.title}</td><td>${x.status}</td>
        <td>${x.priority}</td><td>${x.assigneeId ?? '未分配'}</td>
        <td>${x.createdAt}</td></tr>`).join('');
      document.getElementById('pager').textContent =
        `第 ${data.page} 页 / 共 ${data.total} 条（每页 ${data.pageSize}）`;
    }

    document.getElementById('reload').onclick = () => { page = 1; load(); };
    document.getElementById('prev').onclick = () => { if (page > 1) { page--; load(); } };
    document.getElementById('next').onclick = () => { page++; load(); };
    document.getElementById('create').onclick = async () => {
      const title = document.getElementById('title').value;
      // 前端不做「空标题」判断：故意让请求到后端，验证后端校验与异常提示链路
      const resp = await fetch(`${API}/api/workitems`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ title, status: 0, priority: 1 })
      });
      const error = document.getElementById('error');
      if (!resp.ok) { error.textContent = await readProblem(resp); return; }
      error.textContent = '';
      document.getElementById('title').value = '';
      page = 1;
      load();
    };

    load();
  </script>
</body>
</html>
```

**第四步：启动两端并验证**

```text
dotnet build api/WorkTrackerPro.Api.csproj
dotnet run --project api/WorkTrackerPro.Api.csproj --launch-profile https
python -m http.server 5173 --directory web
```

打开 `http://localhost:5173`（`python -m http.server` 本机已可用）。逐项验证：

- 页面默认显示第一页 5 条（或当前库里的实际条数），`pager` 显示总数；点「下一页」`page` 递增、`items` 变化；
- 选状态 `InProgress` 后点「查询」，`total` 变小，与 `curl -k "https://localhost:7029/api/workitems?status=1"` 的 `total` 一致；
- 「新任务标题」留空点「新建」，页面显示 `errors` 里的「标题不能为空」（来自 Day 23 模型校验），而不是笼统报错；
- 填合法标题点「新建」，列表刷新后能看到新行；
- 浏览器 Network 面板里 `OPTIONS` 预检返回 204/200 且带 `Access-Control-Allow-Origin: http://localhost:5173`，无 CORS 报错。

注意：新建会在训练库留下一行。按 `AGENTS.md`「不得为了通过测试修改真实业务数据」，联调产出的这条属于明确的自建演示数据，验证完记得用 `curl -k -X DELETE https://localhost:7029/api/workitems/{id}` 清理，或留作 Day 30 演示数据并在 README 里说明。

## 3. 再看为什么（所以然）

**数据流**：拿 `load()` 看，浏览器 `fetch` 到 `https://localhost:7029/api/workitems?...` → 因为端口不同（5173 vs 7029）触发**跨域**，带自定义头或 `POST` 时先发 `OPTIONS` 预检 → `UseCors("WebDev")` 按 `WithOrigins` 放行 → 走 Day 23 的 `UseExceptionHandler`、Day 18 中间件链、Day 19/21 的 `List`、Day 17 的索引、SQL Server → 返回 `PagedResult` JSON → 前端用 `data.items` 渲染表格、用 `data.total` 渲染分页。提交表单则是 `POST` → 模型校验或服务校验 → 成功 201 或失败 400 `ProblemDetails` → `readProblem` 把 `errors` / `detail` 摊成人话。

**为什么「前端校验不是后端安全边界」**：PRD 第 7 节明确写了这句。上面页面**故意不判断空标题**，就是为了让请求打到后端，亲眼看到 Day 23 的 400 与 `errors`。如果前端做了 `required`，绕过页面直接 `curl` 或改 JS 仍能发非法请求，后端那两道关（DataAnnotations + Service `Validate`）才是真正的边界；前端校验只是体验优化。同理，枚举值、长度、负责人有效性的最终判定都在服务端。

`WithOrigins("http://localhost:5173")` 而不是 `AllowAnyOrigin()`：CORS 是浏览器端的保护，服务端按来源白名单放行能避免任意站点带着用户凭据调用 API；本期没有认证（PRD 第 3 节），但仍按最小放行面配置。`UseCors` 必须放在 `UseHttpsRedirection` 之后、`MapControllers` 之前，否则预检请求可能被重定向或路由处理掉——这又是中间件顺序决定行为。

**为什么不写更简单的那种**：新手直觉是「页面里直接拼字符串查后端」「把错误统一显示成『失败』」：

```javascript
// 新手直觉版本：拼字符串 + 吞掉错误细节
const url = `${API}/api/workitems?status=${status}&keyword=${keyword}`;
fetch(url).then(r => r.json()).catch(() => alert('失败'));
```

具体崩在哪：

- 拼字符串不做编码，关键字里的 `&`、`%` 会破坏查询串；`URLSearchParams` 才是正确写法，也和 Day 21 的参数化思路一致（服务端不拼 SQL，前端不拼 URL）。
- 把 400 吞成「失败」，PRD 第 7 节要求的「异常提示」就没实现；Day 23 花一整天统一的 `ProblemDetails` 也就白做了。`readProblem` 把 `errors` 摊平、用 `detail` 兜底，才是把后端契约真正消费掉。
- 前端硬编码状态数字 0/1/2/3：与 Day 16 集中定义的枚举是两份真相，后端加一个状态值前端就错位。Day 26 提过可配置 `JsonStringEnumConverter` 让接口返回名字，或由 `/api/workitems/statistics` 之类端点提供字典——今天先在注释里标明这份映射待统一，**不要假装它不存在**。

**失败路径**：CORS 未放行 → 浏览器控制台 CORS 报错、`fetch` 抛 `TypeError`（Network 里可能看不到响应体）；后端 400 → 页面显示具体文案；500 → 显示 Day 23 的固定文案「请稍后重试或联系开发者」且不泄漏内部信息；分页超出范围 → Day 21 的兜底值让页面显示空列表而不是报错；时间显示按 Day 16 决策 5 的口径，前端不擅自做时区转换。

**按 Day 16 决策记录取用的分支写法**：

- 决策 5 **UTC**：`createdAt` 是 UTC，前端展示要显式标明或按团队策略格式化；**非 UTC** 则按记录里的口径展示。今天页面直接显示原始值，是为了暴露口径问题而不是掩盖它，Day 30 审查时定最终展示方式。
- 决策 1 **软删除**：删除后列表自动过滤，前端无需改；物理删除则级联会带走评论与日志，页面若以后做详情页要注意 404。
- 网络恢复后改用 Vue 3 + Vite：`web/` 里的 fetch 逻辑可原样迁到组件里，端口仍是 5173，CORS 白名单不用改；把脚手架升级记作环境改善，不是业务规则变化。

## 4. 自己改一遍

不动页面骨架，做同结构的一件事：加一个「按负责人筛选」的下拉（`assigneeId`）与「关键字」输入框，并让它们与状态、优先级、分页一起进 `URLSearchParams`；再加一个「统计摘要」区域，用 `GET /api/workitems/statistics` 的 `byStatus` 渲染一段文字。

**自我检查信号**：多个筛选同时选中时，页面 `total` 与对应 `curl` 的 `total` 一致；清空条件后回到全部数据；统计摘要的分组数之和等于页面 `total`。能说出「为什么筛选参数要统一走 URLSearchParams」，就说明看懂了前端不拼 URL 与后端不拼 SQL 是同一条纪律的两面。卡住时再要提示。

## 5. 预期会踩的坑

**坑 1**
现象：浏览器控制台报 `Access to fetch ... has been blocked by CORS policy`，Network 里 `OPTIONS` 返回 404 或被重定向。
根因：`UseCors` 没加、加在 `MapControllers` 之后，或 `WithOrigins` 里写的来源与实际页面地址不一致（末尾斜杠、http/https、端口）。
修复：按第 2 段顺序加 `AddCors` / `UseCors`；核对来源字符串完全等于 `http://localhost:5173`；用 `-i` 或 Network 看 `Access-Control-Allow-Origin` 响应头。
下次如何识别：CORS 报错先看预检响应头与中间件顺序，不是先改前端 fetch。

**坑 2**
现象：`npm create vue` / `npm install` 报 `ENOTFOUND`、`ETIMEDOUT` 或代理 502。
根因：本机 npm 缓存为空、代理不可达（基线报告 F1 同类问题）。
修复：今天走第 2 段的静态页面路径，不联网安装；网络恢复后再按基线报告 H 节建 Vue 3 + Vite。不要为了联调去改 `api/` 的依赖或框架版本。
下次如何识别：前端脚手架装不上先分清「环境问题」和「联调目标」，别让工具链卡住业务验证。

**坑 3**
现象：页面显示的状态/优先级数字与下拉选项对不上，或多了 `99` 之类的值。
根因：前端硬编码的 0/1/2/3 与后端枚举是两份真相；或库里有绕过 API 写入的脏数据（Day 26 第 5 段提过）。
修复：按 Day 26 的说明统一序列化口径（如 `JsonStringEnumConverter`）或提供字典端点；用只读 SQL 查非法枚举值并按 `AGENTS.md` 处理训练数据。
下次如何识别：枚举展示错位先查「是不是两边各维护了一份」，再查脏数据。

**坑 4**
现象：时间显示比预期差 8 小时，或提交表单后 400 但页面只显示「失败」。
根因：决策 5 的 UTC 口径没在前端统一处理；`readProblem` 没被使用或 `catch` 把响应体吞了。
修复：按决策记录统一时间展示口径；确保 `!resp.ok` 分支调用 `readProblem` 并展示 `errors` / `detail`；不要让 `catch` 覆盖掉 HTTP 错误分支。
下次如何识别：联调问题先对照后端响应体实际形状，再改前端展示。

## 6. 这一遍留下了什么

现在能独立做的事：给 API 配置最小放行面的 CORS 并排查预检；用不需要构建工具的页面验证分页、筛选、表单、异常提示四条链路；统一消费 `ProblemDetails`；在离线约束下换用可跑的载体而不卡住联调目标；联调产出的数据明确清理或登记。

现在能解释的事：同源策略与 `OPTIONS` 预检；`UseCors` 顺序为什么影响结果；为什么前端校验不是安全边界；`URLSearchParams` 与后端不拼 SQL 是同一条纪律；枚举数字口径为什么是隐患；UTC 决策怎么传导到前端展示；脚手架不可用时要保住的目标是什么。

**还不理解的点**（自己填）：
-
-
