# AltTabPlus 实现说明

本目录是「多屏 Alt+Tab 切换器」的**可编译实现**（.NET 10 Native AOT 版，主干 `main`，内部版本 **28.0.1.0**）。面板默认只列出鼠标所在屏幕的窗口，也可扩大为所有屏幕；界面为实色底 + 双缓冲自绘，配色与几何由 `UiTheme.cs` 统一给出。

---

## 技术栈

- 语言 / 框架：C# + .NET 10（`net10.0-windows`）+ Windows Forms（Native AOT 编译）
- 目标平台：`win-x64` 与 `win-arm64`（Native AOT 按架构分别编译），Per-Monitor V2 DPI 感知
- 分发形态：Native AOT 自包含**单文件 exe**（约 15 MB），目标机免装 .NET 运行时
- 权限：`app.manifest` 声明 `asInvoker` 普通权限，需要时可在托盘一键提权重启
- 单实例：以命名互斥体限制，重复启动只提示「已在运行」，避免两个实例互抢 Alt+Tab 与窗口类冲突

---

## 源码文件职责

| 文件 | 职责 |
|------|------|
| `Program.cs` | 程序入口：单实例互斥、设置 DPI 模式、未捕获异常写日志、启动主体 |
| `SwitcherContext.cs` | 程序主体：专用线程安装低级键盘钩子、按范围筛选窗口、调度面板、非阻塞激活重试、托盘菜单 |
| `MsgWindow.cs` | message-only 隐藏窗口，把钩子事件异步投递到 UI 线程 |
| `WindowEnumerator.cs` | 枚举应出现在 Alt+Tab 的顶层窗口，做多重过滤与虚拟桌面过滤 |
| `WindowInfo.cs` | 窗口条目模型；进程友好名按 pid 缓存 |
| `UiTheme.cs` | 全局配色板：面板 / 卡片 / 文字 / 控件 / 菜单色集中定义，深浅两套供三处界面共用 |
| `UiControls.cs` | 自绘控件：开关、下拉、组合键录入框、按钮（不再依赖原生控件外观） |
| `ThumbnailPanel.cs` | 缩略图面板：固定三档卡片、16:9 网格、列数收敛、缩略图池化、选中态绘制、悬停与点击、滚轮滚动 |
| `SettingsForm.cs` | 单页设置窗口（外观 / 切换范围 / 快捷键 / 常规 四段，分组与控件全部自绘） |
| `HotkeySpec.cs` | 快捷键模型：修饰键位掩码 + 主键虚拟键码，默认值与显示文本 |
| `AppSettings.cs` | 设置的读写与持久化（`%AppData%\AltTabPlus\settings.ini`）与开机自启注册 |
| `AppResources.cs` | 从嵌入资源加载应用 / 托盘图标 |
| `Native.cs` | 全部 P/Invoke 与常量封装（含虚拟桌面判断、DWM 缩略图、提权与激活） |
| `app.manifest` | 应用清单（asInvoker、长路径、Win10/11 兼容声明） |
| `app.ico` | 程序图标，嵌入程序集，运行时从内存加载 |

---

## 已实现能力

### 接管与切换

- **低级键盘钩子接管 Alt+Tab**：`WH_KEYBOARD_LL`，钩子跑在专用线程并自建消息循环，回调只做判断 + 投递消息，避免 UI 忙时被系统摘钩。
- **正 / 反向选择**：Alt+Tab 向后、Shift+Alt+Tab 向前；松开 Alt 提交切换。
- **取消**：Esc 关闭面板，回到触发前的窗口，不切换。
- **非阻塞激活**：窗口切前台单次尝试不成功时，由 UI 线程定时器补拍重试（40ms 两拍 + 强制兜底），不做同步 Sleep；目标为高权限窗口且仍失败时，托盘气泡提示一次「以管理员身份重启」。

### 窗口范围

- **跟随鼠标所在屏（默认）**：按下瞬间以鼠标所在显示器为准，只列该屏窗口；最小化窗口按“还原后应在哪块屏”归位。
- **全部屏**：可在设置中默认开启，或在面板打开时按 Alt+` 临时切换。此时复用同一个面板、仍然只在鼠标所在屏居中弹出，只是把窗口集合扩大到所有屏幕。
- **虚拟桌面**：默认只显示当前虚拟桌面；按 Alt+V 或改设置可临时 / 默认包含其他虚拟桌面窗口（跨桌面窗口在卡片上带桌面标识）。
- **排序**：按 Z 序（近似 MRU，最近使用靠前），同应用窗口逐个展示、不折叠。

### 缩略图

- **DWM 实时缩略图**：普通、最小化、其他虚拟桌面（cloaked）三类窗口统一走 `DwmRegisterThumbnail`，与原生 Alt+Tab 同源；仅当 DWM 注册失败时才退回 `PrintWindow` 静态快照 / 图标占位。
- **池化复用**：缩略图按窗口句柄在面板存活期内复用，每次弹出只增量注册新窗口、清理已消失窗口；布局（列数 / 面板尺寸）变化时整体重建，避免挂错卡片。
- **内存控制**：静态快照只对 DWM 不可用的窗口按需后台抓取（线程池限流，上限 960×640），面板隐藏即释放；普通窗口不抓。

### 面板与交互

- **无边框置顶面板**：`WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW`（不加 `WS_EX_LAYERED`），不抢焦点、不进任务栏。
- **深 / 浅两套配色**：跟随系统 / 深色 / 浅色三选一（深色选中描边 `#4CC2FF`、浅色 `#0A66C2`）；面板为实色底 + 双缓冲自绘，滚动与切换不闪屏。
- **卡片内容**：缩略区 + 底部信息栏（应用图标 + 窗口标题 + 可选应用名副标题）；可选 1..9 序号角标（单张卡片时自动去掉角标）。
- **选中态**：整圈亮色描边 + 内发光（卡片底色转蓝调），全部画在卡片内部、不外扩，避免残影。
- **鼠标**：移入卡片即选中（含弹出瞬间约 8 DIP 的“装弹”保护，防止合成鼠标移动抢走键盘选中），点击直接切换，滚轮滚动。
- **键盘**：Alt+1~9 直选；Alt+方向键按行 / 列移动、PageUp / PageDown 翻页、Home / End 到首 / 尾；面板自动把选中项滚进视野。
- **关闭窗口**：卡片右上角有 × 按钮，点击即关闭该窗口；也可按 Alt+W 关闭当前选中窗口。两种方式都向目标发 WM_CLOSE（等效点它自己的关闭按钮），关掉后卡片即时移除、面板按原基准重排，列表清空即退出面板。
- **快捷键可自定义**：修饰键与各动作键（切换 / 关闭 / 显示范围 / 虚拟桌面范围）都可在设置页录入，默认值保持 Alt+Tab / Alt+W / Alt+` / Alt+V。

### 其它

- **设置页**：无边框圆角分组版式。外观（卡片大小 / 配色主题 / 序号角标 / 应用名副标题）、切换范围（默认全部屏 / 显示其他虚拟桌面）、快捷键（四个动作的按键录制）、常规（开机自启）四段；分组底、行分隔线、说明文字与开关 / 下拉 / 组合键框全部自绘，切换「配色主题」时设置页即时换色；两个外观下拉为自绘弹层，选中即写回并立即作用到面板。含「确定 / 应用 / 取消」，左下角另有「恢复默认」按钮，经确认后一键恢复全部默认值并立即生效。
- **托盘菜单**：设置… / 使用说明 / 以管理员身份重启（或提示已是管理员）/ 退出；套自绘渲染器（圆角、悬停高亮、配色跟随主题，去掉左侧图标栏）；双击托盘图标打开设置。
- **开机自启**：写入 HKCU 的 Run 项，无需管理员权限。
- **日志**：未捕获异常与诊断信息写入 `%TEMP%\AltTabPlus.log`。

---

## 构建

本项目以 **.NET 10 Native AOT** 方式发布：编译期即把 IL 预编译成本机机器码，产出**自包含单文件 exe**（约 15 MB，目标机免装 .NET 运行时），启动也比 JIT 更快。

```bash
cd src/AltTabPlus

# 编译：一步即出成品，按目标架构各出一个自包含单文件（无需再分「完整版 / 精简版」）
dotnet publish -c Release -r win-x64    # x64
dotnet publish -c Release -r win-arm64  # arm64
```

关键工程配置（见 `AltTabPlus.csproj`）：

| 配置 | 作用 |
|------|------|
| `<PublishAot>true</PublishAot>` | 启用 Native AOT 预编译 |
| `<_SuppressWinFormsTrimError>true</_SuppressWinFormsTrimError>` | 跳过 SDK 对「WinForms + 裁剪」的前置拦截（官方未公开的内部开关） |
| `<BuiltInComInteropSupport>true</BuiltInComInteropSupport>` | AOT 下启用内建 COM 互操作 |
| `<RuntimeIdentifiers>win-x64;win-arm64</RuntimeIdentifiers>` | AOT 按架构分别发布，实际目标由命令行 `-r` 指定 |
| `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` | 虚拟桌面 COM 调用改用函数指针（见下） |
| `PackageReference PublishAotCross.Tools` | 交叉 / 免 VS 的原生链接工具链，仅编译期生效、不进产物 |

> **AOT 适配要点**：`Marshal.SizeOf(typeof(T))` 改为 `Marshal.SizeOf<T>()`；`Enum.GetValues(typeof(T))` 改为 `Enum.GetValues<T>()` 并给泛型补 `Enum` 约束；虚拟桌面判断原本用 `[ComImport]` 的 coclass（AOT 下构造函数必然抛异常），改为 `CoCreateInstance` 取接口指针后按 vtable 偏移用函数指针调用。

自动化：推送 `main` 分支或推送 `v*` 标签会触发 GitHub Actions（`.github/workflows/build.yml`），在 **x64 与 arm64 两台 Windows 运行器上分别原生编译**，一次运行即产出两个架构的 exe——可分别取构件 `AltTabPlus-windows-x64-aot` / `AltTabPlus-windows-arm64-aot`，也可取合并构件 `AltTabPlus-windows-aot` 一次拿到两个文件；本地无需搭环境。推送 `v*` 标签时还会自动创建 GitHub Release（附件为 x64 / arm64 两个 exe），并在发布任务末尾把同一版同步到 Gitee 发行版（未配 `GITEE_TOKEN` 时自动跳过）。

也可以在 Visual Studio 2022 打开 `AltTabPlus.csproj` 编译运行。

---

## 运行

1. 双击 `AltTabPlus.exe`（或发布产物），托盘出现图标即已在后台待命。
2. 把鼠标放到目标屏，按住 **Alt 再按 Tab**，弹出的面板默认只含这块屏的窗口。
3. 松开 **Alt** 切换；`Shift+Alt+Tab` 反向；鼠标悬停选中、点击直接切；滚轮翻页；`Esc` 取消。
4. 面板打开时还可：`Alt+1~9` 直选、`Alt+方向键 / PageUp / PageDown` 移动选择、`Alt+` ` 切换「当前屏 / 全部屏」、`Alt+V` 切换是否包含其他虚拟桌面窗口。
5. 关闭窗口：点卡片右上角 ×，或按 `Alt+W` 关闭当前选中窗口（关的是该窗口自身；有未保存内容则由它弹确认框）。
6. 右键托盘图标：设置… / 使用说明 / 以管理员身份重启 / 退出；双击托盘图标直接打开设置。

> 首次运行若被杀毒软件或 SmartScreen 拦截，属未签名程序的正常提示，选择“仍要运行 / 允许”即可。
