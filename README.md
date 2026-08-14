# AceShell.TerminalKit

跨平台(C# / .NET 10)终端模拟器库,采用 **xterm.js 模式**(core + addon):终端渲染与输入控制
(VT 解析、屏幕缓冲、Skia 渲染、键盘/IME/鼠标、剪贴板)内置,**不内置任何传输层**
(SSH/Telnet/PTY/WebSocket 皆由使用方通过数据源接口接入)。

```
TerminalKit.Abstractions          仅接口契约,零实现
      ↑          ↑          ↑
TerminalKit   TerminalKit.Avalonia   TerminalKit.Pty
(VT+屏幕+渲染)  (TerminalView 控件)    (本地 PTY 数据源)
      ↑          ↑          ↑
      └──────────┴── Sample.Avalonia ──┘   唯一组合点
```

## 项目结构

| 包 | 内容 |
|---|---|
| `TerminalKit.Abstractions` | `ITerminalDataSource`、`TerminalSize`、事件参数(零实现) |
| `TerminalKit` | `Terminal` 门面、VT 解析器、屏幕缓冲、Unicode、文本整形、Skia 渲染器 |
| `TerminalKit.Avalonia` | `TerminalView` 控件、组合渲染宿主、键盘/IME/鼠标输入适配 |
| `TerminalKit.Pty` | `PtySession`(Windows ConPTY / Unix forkpty)、`ShellDetector` |

## 快速开始(Demo)

```sh
dotnet run --project samples/Sample.Avalonia
```

数据流接线(与 Demo 及使用方通用):

```csharp
var pty = PtySession.Start(80, 24);
var terminal = new Terminal(80, 24);
pty.OutputReceived += (_, e) => terminal.Write(e.Data);
terminal.DataReceived += (_, e) => pty.Write(e.Data);
terminal.SizeChanged += (_, e) => pty.Resize(e.Size.Columns, e.Size.Rows);
```

## 使用示例(纯内核,无 UI)

```csharp
using TerminalKit;

var terminal = new Terminal(80, 24);
terminal.Write("\x1b[31mHello, \x1b[1mWorld!\x1b[0m\r\n");
Console.WriteLine(terminal.GetScreenText());
```

## 现代化终端特性

| 领域 | 能力 |
|---|---|
| 光标 | DECSCUSR 动态样式与闪烁节奏跟随、失焦隐藏、`AllowApplicationCursorStyle` 优先级控制 |
| 剪贴板 | OSC 52 读写协议(注入桥接)、bracketed paste、路径拖放注入 |
| 标题/通知 | OSC 0/1/2 窗口标题、OSC 9 桌面通知 |
| 选择 | 双击选词/三击选行(Unicode 词边界)、Shift 扩展、拖出视口自动滚动 |
| 搜索 | 终端内搜索(回滚+视口、大小写/正则)、匹配导航与滚动定位、高亮渲染 |
| 滚动 | `ScrollOffset`/`MaxScrollOffset` 双向 API + 事件,宿主可接滚动条 |
| IME | 内联预编辑(组合中文本光标处绘制) |
| 双向文本 | 完整 UAX #9(隔离符嵌套/括号配对 BD16/数字规则/显式覆盖/镜像) |
| Emoji | 彩色 emoji 字体回退渲染 |
| 字体 | 合成粗体/斜体(缺字形时 faux bold/italic) |
| 查询协议 | XTVERSION / XTGETTCAP / DA1 / DA2 / DA3 / DSR / CPR |

## 构建与测试

```sh
dotnet build AceShell.TerminalKit.slnx -c Release   # 0 错误 0 警告
dotnet test AceShell.TerminalKit.slnx -c Release
dotnet pack src/TerminalKit -c Release              # 4 个包可打
```

## 许可证合规

- 本仓库以 **LGPL-2.1-or-later** 授权(见 `LICENSE`)。
- 终端模拟器内核(屏幕缓冲/VT 解析)、Skia 渲染器、Avalonia 控件宿主与本地 PTY 数据源,
  基于 **RoyalTerminal 0.5.0(MIT License, Copyright (c) 2026 Royal Apps Contributors)** 源码改造;
  每个吸收文件保留原 MIT 版权头并追加改造声明,整体声明见 `NOTICE`。
- 公共 API 设计参考 **xterm.js(Apache-2.0)** 的 core + addon 模式。
- LGPL 合规路径:动态引用(进程隔离)无需额外动作;静态链接时需提供 relink 或对应源码,
  详见 LGPL 2.1 第 6 条。

## 代码规范

- StyleCop 全量规则集(SA1201 元素顺序 / SA1210 using 排序 / SA1600 文档注释),豁免项见 `.editorconfig`。
- 中文注释,公共 API 必带 `<summary>`/`<param>`/`<returns>`。
- 吸收自 RoyalTerminal 的源码不强制 StyleCop(与 AceShell 整合方式一致),但保留原 MIT 版权头。
- 提交信息:`feat:`/`fix:`/`refactor:`/`docs:` + 中文描述。
