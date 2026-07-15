# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 项目概述

C盘清理助手 — Windows 桌面磁盘清理工具，扫描 C 盘常见垃圾文件位置，展示大小并允许用户选择性清理。UI 语言为中文。

## 两套实现

本项目包含同一应用的两种实现：

1. **`CleanerApp.ps1`** — PowerShell + WPF 原型，单文件自包含脚本（约700行），内嵌 XAML UI 定义
2. **`AutoClean.Desktop/`** — C# WPF 正式项目（.NET 8），采用 code-behind 模式（无 MVVM 框架、无 DI 容器）

修改功能时，需确认要改动哪套实现，或两套都改。

## 构建与运行命令

```bash
# PowerShell 原型
powershell -ExecutionPolicy Bypass -File .\CleanerApp.ps1

# C# 项目（在 AutoClean.Desktop/ 目录下执行）
dotnet build
dotnet run
dotnet publish .\AutoClean.Desktop\AutoClean.Desktop.csproj -c Release
```

无测试、无 lint、无 CI/CD。

## C# 项目架构

**技术栈：** C# / .NET 8 / WPF / net8.0-windows / 无第三方依赖

**目录结构：**

```
AutoClean.Desktop/
  App.xaml / App.xaml.cs        — WPF 入口
  MainWindow.xaml / .xaml.cs    — 主窗口 XAML + 所有 UI 事件处理（code-behind）
  Models/
    ObservableObject.cs         — INotifyPropertyChanged 基类，提供 SetProperty<T>
    CleanupCategory.cs          — 不可变清理类别定义（Id, Name, Paths, AccentColor 等）
    CategoryScanResult.cs       — 可观察的扫描结果包装器（SizeBytes, FileCount, IsSelected）
    LargeFileItem.cs            — 大文件条目数据类
  Services/
    CleanerService.cs           — 核心业务逻辑（扫描、清理、报告、大文件分析）
```

**关键设计：**
- `CleanerService` 是普通类，在 code-behind 中直接实例化，不走 DI
- 异步操作使用 `async/await` + `CancellationToken`
- `CategoryScanResult` 继承 `ObservableObject` 实现属性变更通知，XAML 中通过 DataTemplate 绑定
- Release 构建配置为 `PublishSingleFile=true`、`win-x64`

## 功能模块

1. **清理扫描** — 9 个垃圾文件类别（用户临时文件、Windows temp、prefetch、缩略图缓存、Chrome/Edge/IE 缓存、下载目录、回收站）。下载目录默认不勾选
2. **大文件分析** — 扫描桌面、文档、下载、视频目录，展示 Top 15 大文件
3. **扫描报告** — 生成文本报告，导出到桌面（备选：文档目录、应用目录、临时目录）

## UI 页面（左侧导航切换）

- 清理扫描 — 类别卡片 + 复选框
- 大文件分析 — ListView 展示大文件，支持打开位置和删除
- 扫描报告 — 文本预览 + 导出按钮
