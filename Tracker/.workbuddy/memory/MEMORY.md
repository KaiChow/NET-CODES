# Tracker 项目长期笔记

## 技术基线
- ASP.NET Core Web API，目标框架 `net10.0`；EF Core / SqlServer / Design / Tools 统一 `10.0.15`；Swashbuckle `10.3.1`。本机 SDK 为 11.0.100，但不要单独把 EF 或目标框架升到 11（沿用旧项目 WorkTrackerPractice README 的约定：框架、provider、Design 包、dotnet-ef 必须一起评估）。
- 数据库：SQL Server，连接串键名 `Tracker`，仅存于 `appsettings.Development.json`（仓库根 .gitignore 会忽略该文件）。克隆后需自行补连接串，否则 Program.cs 会在启动时抛异常。

## 工程约定与已知问题
- Git 仓库根是 `D:/Work/NET-CODES`，不是 Tracker 子目录。Tracker、MallWebDay1 目前都未纳入版本控制；旧项目 WorkTrackerPractice 的删除也未提交。
- 构建必须显式指定项目：`dotnet build Tracker.csproj`。目录里的 `Mall.EFCore.slnx`（空解决方案）和 `Mall.EFCore/`（空目录）是残留，会导致无参数 build 报 MSB1011。
- 缺少 `.config/dotnet-tools.json`，`dotnet ef` 迁移命令可能不可用。
- 项目定位为课程练习/最小骨架，业务功能目前只覆盖查询与新增，未含更新、删除、状态流转。
