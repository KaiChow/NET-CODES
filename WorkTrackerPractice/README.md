# WorkTrackerPractice

这是课程中的最小完整 ASP.NET Core + EF Core + SQL Server 练习项目，统一使用 `.NET 10` 与 EF Core `10.0.15`。

## 项目结构

```text
WorkTrackerPractice/
├─ WorkTrackerPractice.slnx          Visual Studio 解决方案入口
├─ WorkTrackerPractice.csproj        目标框架和 NuGet 包
├─ Program.cs                        应用启动、服务注册、中间件和端点
├─ appsettings.json                  所有环境的公共配置
├─ appsettings.Development.json      本机开发数据库配置
├─ Properties/
│  └─ launchSettings.json            本机启动地址和 Development 环境
├─ .config/
│  └─ dotnet-tools.json              锁定 dotnet-ef 版本
├─ Models/
│  └─ WorkItemEntity.cs              数据库实体
├─ Contracts/
│  ├─ CreateWorkItemRequest.cs       创建请求 DTO
│  └─ WorkItemResponse.cs            API 响应 DTO
├─ Data/
│  └─ TrackerDb.cs                   EF Core DbContext 和表映射
├─ Migrations/                       EF 自动生成的结构版本记录
├─ wwwroot/
│  └─ index.html                     浏览器练习页面
├─ bin/                              编译输出，不手工编辑
├─ obj/                              构建中间文件，不手工编辑
└─ .vs/                              Visual Studio 本机状态，不属于业务源码
```

## 一次创建请求经过哪些文件

```text
wwwroot/index.html
  fetch POST /api/work-items
        ↓
Program.cs
  模型绑定为 CreateWorkItemRequest，校验标题
        ↓
Models/WorkItemEntity.cs
  创建需要保存的实体
        ↓
Data/TrackerDb.cs
  跟踪实体并生成 INSERT
        ↓
SQL Server / WorkTrackerPracticeLab
  保存一行并生成 Id
        ↓
Contracts/WorkItemResponse.cs
  返回 201 和响应 JSON
```

## 首次准备

```powershell
Set-Location 'E:\LearnCode\NetProject\WorkTrackerPractice'
dotnet restore
dotnet tool restore
dotnet build
```

确认 `appsettings.Development.json` 中的实例名与本机一致。当前训练配置使用：

```text
Server=.\MSSQLSERVER01
Database=WorkTrackerPracticeLab
```

## 迁移与建库

迁移是“数据库结构的版本记录”：实体或映射改变后，先生成可检查的迁移源码，再把尚未执行的迁移应用到目标数据库。详细原理、文件作用、增量升级、撤销和生产安全边界见课程[第03章迁移详解](../../../code-study/training/全能型前端-整合版/03-全栈与数据/第二篇-持久化与业务可靠性/第03章-关系建模与持久化.md#9-迁移给数据库结构建立版本记录)。

当前项目已经包含 `InitialCreate`，新电脑或新数据库不应再次创建同名迁移。先查看并应用已有迁移：

```powershell
dotnet ef migrations list
dotnet ef migrations script
dotnet ef database update
```

只有自己从完全没有 `Migrations` 目录的空项目开始时，才首次生成：

```powershell
dotnet ef migrations add InitialCreate
```

每次修改实体或映射后新增一个有意义名称的迁移，不修改已经应用到其他环境的历史迁移。

## 启动与验证

```powershell
dotnet run
```

使用终端输出的实际地址验证：

```text
GET  /health
GET  /ready
GET  /api/work-items
POST /api/work-items
GET  /api/work-items/{id}
```

浏览器打开根地址可以使用 `wwwroot/index.html` 创建和刷新工单。

## 常用包管理命令

```powershell
dotnet list package
dotnet list package --outdated
dotnet add package Microsoft.EntityFrameworkCore.SqlServer --version 10.0.15
dotnet add package Microsoft.EntityFrameworkCore.Design --version 10.0.15
dotnet remove package 包名
dotnet tool update dotnet-ef --version 10.0.15
```

不要因为工具提示 EF 11 可用就单独升级。目标框架、EF provider、Design 包和 `dotnet-ef` 必须按项目基线一起评估和更新。
