# AltTabPlus

**面向 Windows 10 / 11 的多显示器 Alt+Tab 切换工具** —— 默认只列出鼠标所在那块屏幕上的窗口，也可一键扩大为全部屏幕；面板为实色卡片界面，带实时缩略图，操作习惯完全沿用原生 Alt+Tab。

> A multi-monitor Alt+Tab switcher for Windows. List only the windows on the display your cursor is on, with live thumbnails and an Alt-Tab-Terminator-style panel.

[![build](https://github.com/cuiweihua12/AltTabPlus/actions/workflows/build.yml/badge.svg)](https://github.com/cuiweihua12/AltTabPlus/actions/workflows/build.yml)
[![release](https://img.shields.io/github/v/release/cuiweihua12/AltTabPlus?sort=semver&label=release)](https://github.com/cuiweihua12/AltTabPlus/releases/latest)
[![downloads](https://img.shields.io/github/downloads/cuiweihua12/AltTabPlus/total?label=downloads)](https://github.com/cuiweihua12/AltTabPlus/releases)
[![license](https://img.shields.io/github/license/cuiweihua12/AltTabPlus)](LICENSE)
[![platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)](#系统要求)

---

## 界面预览

<p align="center">
  <img src="docs/images/panel-light.png" width="49%" alt="主面板（浅色）：鼠标所在屏幕的窗口网格">
  <img src="docs/images/panel-dark.png" width="49%" alt="主面板（深色）：窗口较多时自动换行并滚动">
</p>
<p align="center">
  <img src="docs/images/settings-dark.png" width="49%" alt="设置页（深色）">
  <img src="docs/images/tray-menu.png" width="49%" alt="托盘右键菜单">
</p>

---

## 下载与安装

前往 [Releases 页面](https://github.com/cuiweihua12/AltTabPlus/releases/latest) 下载对应架构的单文件 exe，**双击即用，无需安装 .NET 运行时**。

| 架构 | 文件 | 适用设备 |
|------|------|----------|
| x64 | `AltTabPlus-x64.exe` | 绝大多数 Windows 电脑 |
| arm64 | `AltTabPlus-arm64.exe` | Windows on ARM 设备（如骁龙 X 平台笔记本） |

- 国内镜像仓库：[Gitee · alt-tab-plus](https://gitee.com/blithesome/alt-tab-plus)
- 程序未做代码签名，首次运行可能被 SmartScreen 拦截：点「更多信息」→「仍要运行」即可。

> 程序为绿色单文件，不写注册表、不进系统目录；设置与日志落点及清理方法见 [docs/程序落盘位置与清理说明.md](docs/程序落盘位置与清理说明.md)。

---

## 特性亮点

- **光标屏聚焦**：按下 Alt+Tab 只看鼠标所在屏幕的窗口，其余屏幕不受干扰。
- **全部屏范围**：面板打开时按 `Alt+`` 即时把全部屏幕的窗口纳入同一面板（面板仍在鼠标所在屏居中弹出）。
- **虚拟桌面可控**：默认只看当前虚拟桌面，按 `Alt+V` 临时纳入其他桌面的窗口。
- **实时缩略图**：普通、最小化、跨桌面窗口统一走系统实时画面，选中项高亮醒目。
- **三档卡片尺寸**：紧凑 / 标准 / 大卡片，卡片尺寸固定，窗口多了自动换行并滚动。
- **深 / 浅配色**：跟随系统 / 深色 / 浅色三选一。
- **快捷直选**：`Alt+数字 1~9` 直选，方向键 / 翻页键移动，`Esc` 取消。
- **一键关窗**：卡片右上角 × 或 `Alt+W` 关闭选中窗口（向该窗口发 WM_CLOSE）。
- **快捷键可改**：切换 / 关闭 / 显示范围 / 虚拟桌面范围四组快捷键均可自定义。
- **托盘常驻 + 单页设置**：托盘右键进入设置页，支持开机自启。

---

## 快捷键

| 操作 | 行为 |
|------|------|
| 按住 Alt + 点按 Tab | 向后循环选中下一个窗口 |
| 按住 Alt + Shift + Tab | 向前循环选中上一个窗口 |
| 按住 Alt + 数字 1~9 | 直选对应序号窗口 |
| 按住 Alt + 方向键 | 按行 / 列移动选中项 |
| 按住 Alt + PageUp / PageDown | 翻页移动选中项 |
| 按住 Alt + `（Tab 上方） | 切换「当前屏 / 全部屏」范围 |
| 按住 Alt + V | 切换是否包含其他虚拟桌面窗口 |
| 按住 Alt + W | 关闭当前选中的窗口 |
| 鼠标移入卡片 / 点击卡片 | 选中 / 直接切换到该窗口 |
| 点击卡片右上角 × | 关闭该窗口 |
| 滚轮 | 窗口较多时滚动 |
| Esc | 取消，回到触发前窗口 |
| 松开 Alt | 切到当前选中窗口 |

---

## 系统要求

- Windows 10（1809 及以上）或 Windows 11
- x64 或 arm64 架构
- 单文件自包含，无需安装 .NET 运行时

---

## 从源码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)：

```powershell
dotnet publish src/AltTabPlus/AltTabPlus.csproj -c Release -r win-x64
```

产物为 Native AOT 单文件 exe。仓库已配置 GitHub Actions：推送到 `main` 或推送 `v*` 标签时，自动在 Windows 运行器上编译 x64 与 arm64 两个版本，标签触发时还会自动创建 Release。

---

## 项目结构

```
├── src/AltTabPlus/                    # WinForms 源码（另附实现说明 README）
├── assets/icons/                      # 应用图标（.ico 与多档 PNG）
├── docs/                              # 开发文档（踩坑记录、待办计划、落盘说明等）
│   └── images/                        # 界面预览图
├── .github/workflows/build.yml        # GitHub Actions 自动构建
├── 多屏Alt-Tab切换器UI设计规范.md      # 界面与交互设计规范
└── LICENSE                            # MIT 开源许可证
```

---

## 贡献与反馈

- 问题反馈与功能建议：请提交 [Issue](https://github.com/cuiweihua12/AltTabPlus/issues)。
- 代码贡献：Fork 本仓库，从 `main` 新建分支，改动完成并自测后提交 Pull Request。

---

## 开源许可

本项目采用 **MIT License** 发布，版权归 **cuiweihua** 所有。任何人都可以免费使用、修改、分发本项目（包括用于商业用途），唯一要求是在软件的所有副本中保留版权声明与许可证原文。

许可证全文见仓库根目录的 [LICENSE](LICENSE) 文件。
