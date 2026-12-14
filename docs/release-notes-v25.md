# AltTabPlus v25.0.0 · .NET 10 Native AOT 正式版

本次为**编译与发布方式升级**，功能与界面相较 v23 一行未改。

## 下载哪个

- `AltTabPlus-x64.exe`：给绝大多数 **Intel / AMD 的 Windows 电脑**用；本包即常用版本。
- `AltTabPlus-arm64.exe`：给 **Windows on ARM 设备**（骁龙 X 系列等）用，更省电、略快。
- 两个 exe 均为 **Native AOT 自包含单文件**，目标机**无需安装 .NET 运行时**，双击即用。

> 普通 x64 电脑上，arm64 那个包靠系统模拟也能跑，但看不出优势；反之 arm64 电脑可以用模拟跑 x64 版，此时建议优先用 arm64 版。

## 本版做了什么

- **技术栈升级**：从 .NET 8 升到 **.NET 10 LTS**（.NET 8 已于 2026-11-09 停止支持，不再收安全补丁；.NET 10 支持到 2028-11）。
- **发布形态改变**：改为 **Native AOT 自包含单文件**，原来的 full（自带运行时，66.3 MB）与 lite（依赖目标机运行时）两个包**合并为一版**，不必再按"要不要装运行时"分发包。
- **体积**：66.3 MB → 约 **15.6 MB（x64）/ 15.9 MB（arm64）**，约为原来的 23%。
- **启动更快**：AOT 无 JIT 预热，冷启动更快；也不再产生 `%TEMP%\.net\` 那份运行时解压缓存。

## AOT 适配（共 5 处，均为写法等价替换）

- **虚拟桌面判断**：原 `[ComImport]` 组件在 AOT 下必定抛异常（会被异常兜底吞掉、静默退化成"不过滤"），已改为用 `CoCreateInstance` 取接口指针后按 vtable 手动调用，纯 P/Invoke、AOT 安全。
- `Marshal.SizeOf(typeof(T))` → `Marshal.SizeOf<T>()`，共 5 处。
- `Enum.GetValues(typeof(T))` → `Enum.GetValues<T>()` 并补 `Enum` 约束，1 处。
- 面板、缩略图、键盘钩子、设置页**未改动**。

## 自动构建

- 由 GitHub Actions 在 GitHub 提供的 Windows 运行器上编译，**一次运行产出 x64 与 arm64 两个架构**（`windows-latest` 编 x64、`windows-11-arm` 编 arm64，各自原生编译，不走交叉）。
- 本 Release 的两个附件即由同一次构建产出，来源可追溯。

## 已知限制

- 每个 exe 与架构强绑定；x64 与 ARM64 无法合并进同一个可执行文件。
- 卡顿、缩略图滚动闪烁、开机自动提权等既有问题**与本次升级无关，未在此版修复**。
- 版本仅经交叉环境编译校验（产物格式 PE32+ x86-64 / Aarch64），界面行为需在 Windows 实机验证。
