# AceShell-Terminal 终端模拟器库 — 实施方案

> 版本:1.0 ｜ 状态:待执行 ｜ 面向:独立仓库执行者
> 目标仓库:`AceShell-terminal`(已 git init,LICENSE=LGPL 2.1)
> 源码基底:`RoyalTerminal 0.5.0`(MIT License, Copyright (c) 2026 Royal Apps,位于 AceShell 仓库 external/RoyalTerminal)
> 设计参照:xterm.js(core + addon 模式,Apache-2.0)

---

## 1. 项目概述

### 1.1 目标

构建一个 **xterm.js 模式**的跨平台终端模拟器 C# 库:

- **终端渲染 + 输入控制**(VT 解析、屏幕缓冲、Skia 渲染、键盘/IME/鼠标、剪贴板)
- **不内置任何传输层**(SSH/Telnet/PTY/WebSocket 皆由使用方通过数据源接口接入)
- 可发布为 NuGet 包供其他 C# 项目下载引用
- 附带跨平台本地 PTY 数据源(可选包)与 Avalonia Demo

### 1.2 源码策略

**吸收 RoyalTerminal 源码进新仓库并扁平化重构**(非依赖引用——RoyalTerminal 未稳定,不能作为依赖):

- 复制其模拟器内核/渲染/控件/PTY 源码到新仓库
- 命名空间 `RoyalTerminal.*` → `TerminalKit.*`
- 23 个分散项目合并为 4 个库项目
- 删除传输绑定层(SSH/Telnet/Serial/Pipe/Raw)与会话服务
- **每个吸收文件保留 MIT 版权头**,仓库附 NOTICE 声明致谢

### 1.3 范围

| 做 | 不做 |
|---|---|
| VT 解析、屏幕缓冲、Unicode、文本整形 | 内置 SSH/Telnet/Serial 连接 |
| Skia 渲染器、Avalonia 控件宿主 | 标签页/分屏/会话管理(宿主应用职责) |
| 键盘/IME/鼠标输入 → 字节流出 | 与 AceShell 任何代码耦合 |
| 跨平台本地 PTY 数据源(可选包) | 修改 AceShell 仓库任何代码 |
| NuGet 打包发布 | |

---

## 2. 技术栈与工程约束

| 项 | 约定 |
|---|---|
| 目标框架 | `net10.0`(库可后续补 `net8.0` 多目标) |
| UI | Avalonia 12.x + `AvaloniaUseCompiledBindingsByDefault=true`(NativeAOT 必需) |
| 渲染 | SkiaSharp(经 Avalonia 组合渲染或直接 SKCanvas) |
| MVVM | CommunityToolkit.Mvvm(可选,内核不强制) |
| 测试 | xunit + Avalonia.Headless.XUnit |
| 代码分析 | StyleCop(与 AceShell 相同规则集:SA1201 元素顺序/SA1210 using 排序/SA1600 文档/禁 target-typed new) |
| NativeAOT | 禁止反射绑定;序列化/DI 用源生成 |
| 警告 | 0 警告(warnings-as-errors) |

---

## 3. 架构设计

### 3.1 分层与依赖方向(严格单向)

```
TerminalKit.Abstractions          仅接口契约,零实现
      ↑          ↑          ↑
TerminalKit   TerminalKit.Avalonia   TerminalKit.Pty
(VT+屏幕+渲染)  (TerminalView 控件)    (本地 PTY 数据源)
      ↑          ↑          ↑
      └──────────┴── Sample.Avalonia ──┘   唯一组合点
```

**硬性规则**:
- `TerminalKit` 与 `TerminalKit.Avalonia` **禁止引用** `TerminalKit.Pty`
- `TerminalKit.Pty` **只允许引用** `TerminalKit.Abstractions`(连核心实现都不引)
- 任何项目禁止引用 AceShell 命名空间/项目

### 3.2 仓库结构

```
AceShell-terminal/
├─ LICENSE                        # LGPL 2.1(已有)
├─ NOTICE                         # ★ RoyalTerminal MIT 版权声明
├─ README.md                      # 项目说明 + 致谢 + 使用示例
├─ Directory.Build.props          # 公共编译配置
├─ AceShell.TerminalKit.sln
├─ src/
│  ├─ TerminalKit.Abstractions/
│  ├─ TerminalKit/
│  ├─ TerminalKit.Avalonia/
│  └─ TerminalKit.Pty/
├─ samples/
│  └─ Sample.Avalonia/
└─ tests/
   └─ TerminalKit.Tests/
```

### 3.3 命名空间规划

| 命名空间 | 内容 |
|---|---|
| `TerminalKit.Abstractions` | `ITerminalDataSource`、`TerminalSize`、事件参数 |
| `TerminalKit` | `Terminal` 公共门面、`TerminalCursorStyle` 等公共枚举 |
| `TerminalKit.Vt` | VT 解析器 |
| `TerminalKit.Screen` | 屏幕缓冲/行/单元格 |
| `TerminalKit.Rendering` | Skia 渲染器、GlyphCache、shader、sixel |
| `TerminalKit.Avalonia` | `TerminalView` 控件、组合渲染宿主、输入适配 |
| `TerminalKit.Pty` | `PtySession`、`ShellDetector` |

---

## 4. 公共 API 规范(完整签名,冻结)

> 公共面收敛:以下签名即 1.0 冻结 API。后续演进用 `[Obsolete]` 渐进,禁止破坏性变更。

### 4.1 TerminalKit.Abstractions

```csharp
namespace TerminalKit.Abstractions;

/// <summary>终端尺寸(列/行)。</summary>
public readonly record struct TerminalSize(int Columns, int Rows);

/// <summary>外部数据源契约:把数据流入终端(等价 xterm.js terminal.write)。</summary>
public interface ITerminalDataSource
{
    void Write(ReadOnlySpan<byte> data);
}

/// <summary>终端输出事件参数(终端内按键/IME/粘贴编码后的字节)。</summary>
public sealed class TerminalDataEventArgs : EventArgs
{
    public TerminalDataEventArgs(byte[] data);
    public byte[] Data { get; }
}

/// <summary>终端尺寸变化事件参数。</summary>
public sealed class TerminalResizeEventArgs : EventArgs
{
    public TerminalResizeEventArgs(TerminalSize size);
    public TerminalSize Size { get; }
}
```

### 4.2 TerminalKit.Terminal(核心门面)

```csharp
namespace TerminalKit;

public sealed class Terminal : IDisposable
{
    // —— 构造 ——
    public Terminal(int columns = 80, int rows = 24, int scrollbackLimit = 10_000);
    public Terminal(TerminalOptions options);   // 可选:Options record 承载高级配置

    // —— 输出(外部数据流写入,线程安全;可从任意线程调用)——
    public void Write(ReadOnlySpan<byte> data);
    public void Write(string text, Encoding? encoding = null);

    // —— 输入(终端内产生,UI 线程触发)——
    public event EventHandler<TerminalDataEventArgs>? DataReceived;
    public event EventHandler<TerminalResizeEventArgs>? SizeChanged;

    // —— 屏幕/尺寸 ——
    public int Columns { get; }
    public int Rows { get; }
    public void Resize(int columns, int rows);

    // —— 控制 ——
    public void Clear();
    public void Reset();
    public void Bell();

    // —— 剪贴板(外部注入,平台差异由使用方实现)——
    public Func<Task<string?>>? ClipboardRead { get; set; }
    public Func<string, Task>? ClipboardWrite { get; set; }

    // —— 选择 ——
    public string? GetSelection();
    public void ClearSelection();

    // —— 屏幕快照(调试/测试/无障碍)——
    public string GetScreenText();          // 视口文本(含回滚?由参数控制)
    public string GetScreenText(bool includeScrollback);

    public void Dispose();
}
```

**行为约定**:
- `Write` 幂等、线程安全(内部锁/队列),可被后台线程高频调用
- `DataReceived` 在 UI 线程触发(由渲染宿主 marshal);无 UI 宿主时(控制台使用)由调用线程触发
- `Resize` 立即更新 `Columns/Rows` 并触发 `SizeChanged`
- `Dispose` 后所有方法为 no-op,事件不再触发

### 4.3 TerminalKit.Avalonia.TerminalView(渲染宿主控件)

```csharp
namespace TerminalKit.Avalonia;

public class TerminalView : Control
{
    // —— 绑定内核 ——
    public Terminal? Terminal { get; set; }          // 设置后接管渲染与输入

    // —— 外观 ——
    public string FontFamily { get; set; }           // 默认 "Cascadia Mono"(缺失回退系统默认)
    public double FontSize { get; set; }             // 点(默认 12)
    public Color Foreground { get; set; }
    public Color Background { get; set; }
    public Color CursorColor { get; set; }
    public Color SelectionColor { get; set; }
    public bool CursorBlink { get; set; }            // 默认 true
    public TerminalCursorStyle CursorStyle { get; set; }   // Block/Underline/Bar/BlockHollow
    public double Opacity { get; set; }              // 0~1,作用于终端像素层

    // —— 剪贴板(未注入时尝试系统剪贴板)——
    public void Paste(string text);
    public void CopySelection();
    public Task<string?> ReadClipboardAsync();
    public Task WriteClipboardAsync(string text);

    // —— 焦点 ——
    public void FocusTerminal();
    public void BlurTerminal();

    // —— 尺寸自适应 ——
    // 布局变化时按 cell 尺寸计算 cols/rows → Terminal.Resize(自动)
}
```

**输入到输出的完整链路**(核心职责):
```
键盘 KeyDown(handledEventsToo) ─┐
IME TextInput                    ├→ VT 编码(含模式状态:应用光标键/退格等)
鼠标(滚轮/报告模式)             ┘→ Terminal.DataReceived(字节)
粘贴 → bracketed-paste 包装(若启用)→ Terminal.DataReceived
```

### 4.4 TerminalKit.Pty(本地 PTY 数据源)

```csharp
namespace TerminalKit.Pty;

public sealed class PtySession : IDisposable
{
    // —— 启动(自动探测可用 shell)——
    public static PtySession Start(int columns = 80, int rows = 24);
    public static PtySession Start(string shellPath, int columns = 80, int rows = 24);

    // —— 输入(终端 DataReceived → pty)——
    public void Write(ReadOnlySpan<byte> data);

    // —— 输出(pty → 终端 Write)——
    public event EventHandler<TerminalDataEventArgs>? OutputReceived;

    // —— 生命周期 ——
    public event EventHandler<int>? Exited;
    public bool HasExited { get; }
    public int ExitCode { get; }

    // —— 尺寸 ——
    public void Resize(int columns, int rows);

    public void Dispose();          // 终止进程 + 释放句柄
}

public static class ShellDetector
{
    /// <summary>扫描第一个可用 shell 完整路径;无可用返回 null。</summary>
    public static string? DetectFirstAvailable();
    // Windows 顺序:pwsh → powershell → cmd
    // Unix 顺序:bash → zsh → sh(经 PATH 与可执行性检查)
}
```

---

## 5. 源码吸收与重构映射

### 5.1 源文件映射(23 项目 → 4 项目)

| RoyalTerminal 项目 | 关键文件 | 去向 |
|---|---|---|
| `RoyalTerminal.Terminal` | `Rendering/TerminalCell.cs`(TerminalScreen/TerminalRow/TerminalCell) | `TerminalKit/Screen/` |
| `RoyalTerminal.Terminal.Vt.Managed` | Managed VT 处理器 | `TerminalKit/Vt/` |
| `RoyalTerminal.Terminal.Vt.Default` | 默认 VT 处理器 | `TerminalKit/Vt/` |
| `RoyalTerminal.Unicode` | Unicode/字符宽度 | `TerminalKit/Unicode/` |
| `RoyalTerminal.Rendering.Text` | ShapedRunCache/整形 | `TerminalKit/Text/` |
| `RoyalTerminal.Rendering.Skia` | SkiaTerminalRenderer/GlyphCache | `TerminalKit/Rendering/` |
| `RoyalTerminal.Rendering.Contracts` | 渲染契约 | `TerminalKit/Rendering/` |
| `RoyalTerminal.Shaders` | shader 后处理 | `TerminalKit/Rendering/` |
| `RoyalTerminal.Sixel` | sixel 支持 | `TerminalKit/Rendering/` |
| `RoyalTerminal.Avalonia` | Controls/TerminalControl.cs、TerminalPresenter.cs、Rendering/TerminalDrawHandler.cs | `TerminalKit.Avalonia/` |
| `RoyalTerminal.Terminal.Pty.Windows` | Terminal/WindowsPty.cs(ConPTY) | `TerminalKit.Pty/` |
| `RoyalTerminal.Terminal.Pty.Unix` | Terminal/UnixPty.cs(forkpty) | `TerminalKit.Pty/` |
| `RoyalTerminal.Terminal.Pty.Platform` | 平台抽象 | 合并进 `TerminalKit.Pty/` |
| `RoyalTerminal.Terminal.Transport.Pty` | PTY 传输适配 | 合并进 `TerminalKit.Pty/` |
| `RoyalTerminal.Terminal.Services` / `Services.Contracts` | 会话服务(端点 attach/鼠标模式) | **删除**,逻辑并入控件 |
| `RoyalTerminal.Terminal.Transport.Ssh.*` / `Telnet` / `Serial` / `Pipe` / `Raw` | 传输绑定 | **删除**(xterm.js 模式不需要) |

### 5.2 全局替换规则

1. 命名空间:`RoyalTerminal.*` → `TerminalKit.*`(逐文件)
2. `x:Class`、`x:DataType`、`avares://` 资源路径同步
3. `RoyalTerminal.Avalonia.Controls.TerminalControl` → `TerminalKit.Avalonia.TerminalView`
4. 每文件保留原 MIT 版权头,并追加一行:`// 基于 RoyalTerminal(MIT)源码改造,见 NOTICE`

### 5.3 核心重构点(必须)

1. **去会话服务**:`TerminalControl` 现依赖 `TerminalSessionService`(AttachEndpoint/DetachEndpoint/鼠标模式/光标闪烁)。改造为:
   - 删除 `AttachEndpoint`/`DetachEndpoint` 公共 API
   - 键盘/IME/鼠标输入 → 内部 VT 编码 → **直接触发 `Terminal.DataReceived`**
   - 光标闪烁、鼠标报告模式等内部状态自持
2. **渲染宿主保持**:组合渲染(composition visual + TerminalDrawHandler + SKSurface)原样移植;`TerminalDrawHandler` 的脏行/清行/溢出逻辑保留(含既有修复:全视口失效重绘、cell 高度 Ceiling、PropagateDirtyToAdjacentRows→InvalidateViewport)
3. **Pty 合并**:`WindowsPty`(ConPTY)+ `UnixPty`(forkpty)+ 平台抽象合并为 `PtySession` 单类双实现(内部按平台分文件)
4. **尺寸链路**:`TerminalView` 布局 → cell 尺寸 → `Terminal.Resize` → `PtySession.Resize`(ConPTY `ResizePseudoConsole` / `TIOCSWINSZ`)

---

## 6. 模块详细设计

### 6.1 TerminalKit(核心)

**Screen/**(移植 `TerminalCell.cs`):
- `TerminalScreen`:视口行 + 滚动缓冲、`AddRow`(滚动)、`InvalidateViewport`、主题/调色板、alternate buffer
- `TerminalRow`/`TerminalCell`:宽字符/组合字符/装饰/超链接

**Vt/**(移植 VT 处理器):
- 状态机:CSI/OSC/DCS/ESC 解析、SGR、光标、滚动区、bracketed paste、键盘增强协议(KP)
- 保留既有 bug 修复(顶部空行、光标行平移)

**Text/**(整形):HarfBuzz 整形缓存、连字

**Rendering/**:
- `SkiaTerminalRenderer`:行级 clip(±overflow)、背景/文本分离绘制、光标、选择、sixel、kitty graphics
- `GlyphCache`:字形缓存;**cell 高度 Ceiling(向上取整,VTE 语义)保证字形完整容纳**
- 脏行渲染 + `ClearDirtyViewportRows` + **全视口失效重绘**(对齐 VTE GTK4)

**Terminal.cs(门面,新写)**:
- 持有 `TerminalScreen` + VT 处理器 + 可选渲染器引用
- `Write`:输入缓冲 → VT 解析 → 屏幕更新 → 脏行标记 → 触发渲染宿主刷新
- `DataReceived`:由渲染宿主调用(键盘/IME 编码后)
- 无渲染宿主时(控制台使用):仅解析,不渲染

### 6.2 TerminalKit.Avalonia(控件)

文件结构:
```
TerminalKit.Avalonia/
├─ TerminalView.cs            # 控件:模板/外观/尺寸自适应/输入转发
├─ Rendering/
│  ├─ TerminalDrawHandler.cs  # composition 渲染(移植)
│  └─ TerminalPresenter.cs    # 渲染表面管理(移植)
└─ Input/
   ├─ TerminalKeyEncoder.cs   # 键盘→VT 编码(含模式状态)
   ├─ ImeAdapter.cs           # IME 组合文本
   └─ MouseAdapter.cs         # 鼠标报告/滚轮
```

关键实现:
- **渲染**:composition custom visual + SKSurface(与现有 `TerminalDrawHandler` 一致);headless 测试可绕过 composition 直接调 `renderer.Render(canvas, screen)`
- **输入**:`TerminalView` 捕获 KeyDown/TextInput/Pointer(handledEventsToo 模式,确保按键不被吞);编码结果 `Terminal.DataReceived`
- **光标闪烁**:DispatcherTimer(530ms 周期),可见/隐藏交替标脏光标行
- **选择**:拖选 → `GetSelection()`;`SelectionFinalized` → 剪贴板注入或系统剪贴板
- **尺寸自适应**:`MeasureOverride`/布局回调 → `Terminal.Resize(cols, rows)`(取整,不小于 1×1)

### 6.3 TerminalKit.Pty

**PtySession(统一接口,平台分实现)**:

Windows(ConPTY):
```
CreatePseudoConsole(PTY 尺寸, 输入/输出管道) → CreateProcess(shell, EXTENDED_STARTUPINFO_PRESENT)
Read/Write:管道同步读写(后台线程读 → OutputReceived)
Resize:ResizePseudoConsole
退出:WaitForSingleObject 进程句柄 → Exited
```

Unix(forkpty):
```
posix_openpt/PTY 打开 → fork → 子进程 setsid+login_tty+execvp(shell)
Read/Write:fd 读写(后台线程)
Resize:ioctl(TIOCSWINSZ)
退出:waitpid → Exited
```

**ShellDetector**:
```
Windows:依次检查 %ProgramFiles%/PowerShell/7/pwsh.exe → PowerShell/5.1/powershell.exe
         → System32/cmd.exe;取第一个 File.Exists 的
Unix:PATH 中 which/可执行检查 bash → zsh → sh
```

**数据流接线**(Demo 与使用方通用):
```csharp
var pty = PtySession.Start(80, 24);
var terminal = new Terminal(80, 24);
pty.OutputReceived += (_, e) => terminal.Write(e.Data);
terminal.DataReceived += (_, e) => pty.Write(e.Data);
terminal.SizeChanged += (_, e) => pty.Resize(e.Size.Columns, e.Size.Rows);
```

### 6.4 Sample.Avalonia(Demo)

- 窗口:可缩放(`SizeToContent=Manual`,`CanResize=true`),`TerminalView` 填充全部内容区
- 启动:`ShellDetector.DetectFirstAvailable()` → `PtySession.Start(shell, 80, 24)` → 接线(如上)
- **窗口缩放 → 终端跟随**:TerminalView 布局变化 → `Terminal.Resize` → `pty.Resize` → shell 自适应(如 `vim` 重排)
- 标题栏显示当前 shell 名与终端尺寸
- 关闭窗口 → `Dispose`(终止 pty 进程)

---

## 7. 测试计划

### 7.1 从 AceShell 迁移(已验证的回归资产)

| 测试 | 覆盖 |
|---|---|
| `DirtyPropagationTests` | 脏行传播/全视口失效 |
| `GlyphDescentClipDiagnosticTests` | 多字体字形 vs cell/clip 边界 |
| `TerminalControlGlyphOverlayDiagnosticTests` | 输入重绘字形保留(完整链路) |
| `SshTests` 中终端部分 | 终端挂载/尺寸/焦点/释放 |
| `SplitTreeTests`/`PaneMinSizeTests`(若涉及屏幕) | 可选 |
| 终端外观/主题相关 | `TerminalThemeBackgroundTests`(改造成核心级) |

### 7.2 新增测试

| 测试类 | 覆盖 |
|---|---|
| `TerminalWriteTests` | Write 线程安全/幂等/缓冲 |
| `TerminalResizeTests` | Resize 尺寸/SizeChanged 事件 |
| `TerminalInputEncodingTests` | 键盘/IME → DataReceived 字节(VT 编码正确性) |
| `TerminalScreenTextTests` | GetScreenText/回滚/宽字符 |
| `ClipboardTests` | 剪贴板注入/选择复制 |
| `PtySessionTests` | 启动/输入输出回环/Resize/退出(标记需真实环境) |
| `ShellDetectorTests` | 探测逻辑(注入 PATH 模拟) |
| `TerminalViewHeadlessTests` | 控件渲染/输入(headless) |

### 7.3 门禁

```
dotnet build AceShell.TerminalKit.sln -c Release    # 0 错误 0 警告
dotnet test AceShell.TerminalKit.sln -c Release     # 全绿(需真实 shell 的测试可跳过标记)
dotnet pack src/TerminalKit -c Release              # 4 包可打
```

---

## 8. 打包与分发(NuGet)

### 8.1 包定义

| 包 | PackageId | 依赖 |
|---|---|---|
| 契约 | `TerminalKit.Abstractions` | 无 |
| 核心 | `TerminalKit` | TerminalKit.Abstractions + SkiaSharp |
| 控件 | `TerminalKit.Avalonia` | TerminalKit + Avalonia |
| PTY | `TerminalKit.Pty` | TerminalKit.Abstractions |

### 8.2 csproj 打包配置(每个库)

```xml
<PropertyGroup>
  <PackageId>TerminalKit</PackageId>
  <Version>1.0.0</Version>
  <Description>终端模拟器内核:VT 解析/屏幕缓冲/Skia 渲染(xterm.js 模式)</Description>
  <Authors>…</Authors>
  <RepositoryUrl>…</RepositoryUrl>
  <PackageLicenseExpression>LGPL-2.1-or-later</PackageLicenseExpression>
  <PackageReadmeFile>README.md</PackageReadmeFile>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
  <GeneratePackageOnBuild>false</GeneratePackageOnBuild>
</PropertyGroup>
```

- nupkg 内附 `LICENSE`、`NOTICE`(MIT 声明)、`README.md`
- 多 TFM:`net8.0` + `net10.0`(Pty 需条件编译分平台,`net8.0` 起即可)
- **NativeAOT 兼容**:无反射、编译绑定、源生成序列化

### 8.3 CI(GitHub Actions)

```
workflow:
  push/PR → build(Release)+ test + pack
  tag v* → 发布 4 包到 NuGet.org
```

---

## 9. 许可证合规(必须)

1. 仓库 LICENSE = **LGPL 2.1**(已有)
2. 吸收文件**逐文件保留 MIT 版权头**(Copyright (c) 2026 Royal Apps)
3. `NOTICE` 集中声明:本库模拟器内核/渲染/PTY 基于 RoyalTerminal(MIT)源码改造
4. `README.md` 显式致谢 + 注明 API 设计参考 xterm.js(Apache-2.0)
5. LGPL 合规说明写入 README(动态引用合规;静态链接需提供 relink/源码)

---

## 10. 里程碑与验收标准

| 里程碑 | 内容 | 验收 |
|---|---|---|
| M1 骨架 | sln/4 项目/Directory.Build.props/README/NOTICE/许可证头 | build 通过,NOTICE 齐全 |
| M2 内核 | TerminalKit 合并(VT/屏幕/Unicode/整形)+ Terminal 门面 | 控制台回环测试:写 VT 序列 → 屏幕文本正确 |
| M3 渲染 | Skia 渲染器并入 + 渲染测试 | DirtyPropagation/GlyphDescent 迁移通过 |
| M4 控件 | TerminalKit.Avalonia 解耦会话服务 → DataReceived | headless 输入 → 事件字节正确 |
| M5 PTY | TerminalKit.Pty(ConPTY/forkpty)+ ShellDetector | 真实 shell 启动/回环/Resize/退出通过 |
| M6 Demo | Sample.Avalonia 完整跑通 | 自动 shell、双向数据、窗口缩放终端跟随 |
| M7 发布 | 测试门禁 + pack + CI | 4 包可打,门禁全绿 |

---

## 11. 代码规范(对齐 AceShell 习惯)

- StyleCop 全量规则集:SA1201(字段→构造→事件→枚举→属性→方法)、SA1210(using 排序)、SA1600(公共成员 XML 文档)、禁 target-typed new
- 中文注释(项目既有一致性),公共 API 必带 `<summary>`/`<param>`/`<returns>`
- 提交信息规范:`feat:`/`fix:`/`refactor:`/`docs:` + 中文描述
- 每移植文件保留 MIT 头 + 追加改造声明

---

## 12. 风险与对策

| 风险 | 对策 |
|---|---|
| 控件解耦会话服务工作量大 | 输入链路先直出 DataReceived(保留内部实现),公共 API 优先冻结 |
| 组合渲染在 headless 不可测 | 渲染器可直接 `Render(canvas, screen)` 调用,测试绕过 composition |
| ConPTY/forkpty 平台差异 | 双实现 + 平台条件编译;Demo 在本机平台验证 |
| LGPL 影响下载量 | README 明示合规路径;如用户后续改 MIT 仅换 LICENSE 文件 |
| 吸收代码与 AceShell 同步演进 | 新仓库独立演进;如 RoyalTerminal 修复,按需 cherry-pick 并更新 NOTICE |
