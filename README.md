<p align="center">
  <img src="Assets/app_icon.png" alt="ClipTyper Icon" width="96" height="96" />
</p>

<h1 align="center">ClipTyper</h1>

<p align="center">
  <strong>轻量、清爽、零落盘的 Windows 密码延迟模拟输入工具</strong><br/>
  解决远程桌面、虚拟机、企业客户端与网页禁用 <code>Ctrl+V</code> 粘贴密码的痛点
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/Platform-Windows%2010%2F11-2563EB?style=flat-square" />
  <img alt="Runtime" src="https://img.shields.io/badge/.NET-10.0%20WPF-512BD4?style=flat-square" />
  <img alt="Dependencies" src="https://img.shields.io/badge/NuGet%20Deps-0-059669?style=flat-square" />
  <img alt="License" src="https://img.shields.io/badge/License-MIT-6B7280?style=flat-square" />
</p>

---

## 为什么做 ClipTyper？

在日常运维、开发和办公中，很多 **RDP / VNC / VMware 虚拟机控制台、企业 VPN、安全登录框或特定网页** 会屏蔽剪贴板粘贴（`Ctrl+V`），手动照着密码管理器逐字敲击 20+ 位复杂随机密码既痛苦又极易出错。

**ClipTyper** 的定位非常克制——只做**“安全输入的最后一公里”**：
- **不做密码库、不联网、不落盘**：密码仅停留在内存或系统剪贴板中，绝不写入配置文件或日志。
- **只管输入、绝不自动按回车**：自动过滤换行符且硬性禁止发送回车键，最终提交始终交由用户手动确认。
- **零外部 NuGet 依赖**：纯原生 C# + WPF + Win32 API 构建，启动迅速，单文件轻量版仅 **~0.6 MB**。

---

## 核心特性

### 1. 灵活的密码来源与编辑
- **剪贴板自动同步**：监听系统剪贴板变更（`WM_CLIPBOARDUPDATE`），复制密码即自动就绪。
- **支持直接输入与局部修改**：密码框支持直接打字、选中修改或手动 `Ctrl+V` 粘贴；手动编辑后自动锁定为「手动内容」，不会被外部剪贴板操作意外覆盖。
- **内嵌显隐切换**：输入框内嵌明文/掩码切换图标，一键核对或修改，支持「同步剪贴板」与「一键清空」。

### 2. 双模式底层模拟输入引擎
- **Unicode 模式（默认推荐）**：基于 `SendInput` + `KEYEVENTF_UNICODE`，**绕开中文输入法（IME）与 CapsLock 状态干扰**，精准输入各类特殊符号。
- **ScanCode 兼容模式**：基于 `VkKeyScanExW` + `MapVirtualKeyExW` + 硬件扫描码（自动补偿 Shift 与 CapsLock 大小写），兼容忽略 Unicode 注入的远程桌面、虚拟机与老旧客户端。
- **可控打字节奏**：支持 `0ms` / `15ms` / `40ms` 或自定义字符间隔，可选**类人随机抖动**；自动等待全局热键残留的物理修饰键（`Ctrl/Alt/Shift/Win`）松开后再输入。

### 3. 无需硬编码坐标的锚点定位
- **当前焦点模式（默认）**：触发后在 `x` 秒倒计时内把光标放进目标输入框即可，零配置。
- **拖拽准星拾取**：按住界面「拾取」按钮拖到目标输入框松开，拖动期间通过 **UI Automation** 实时高亮目标控件边框；锚点记录**顶层窗口句柄 + 窗口相对坐标**，即使移动或缩放目标窗口依然精准命中。
- **全局热键一键打点（`Ctrl+Alt+A`）**：鼠标悬停目标输入框按下即锁定锚点，适合全屏或不便拖拽的场景。
- **按应用记忆预设**：可选保存常用客户端的锚点相对位置（仅存非敏感窗口坐标，绝不存密码），并支持锚点闪烁预览与点击后恢复鼠标位置。

### 4. 多重安全与防误操作保护
- **前台窗口突变熔断**：逐字输入前持续校验前台顶层窗口；若输入中途被微信、钉钉或系统弹窗抢走焦点，**立即中止输入**防止密码明文泄露。
- **无焦点悬浮提示**：采用 `WS_EX_NOACTIVATE | WS_EX_TRANSPARENT` 悬浮胶囊实时显示倒计时与输入进度，**绝不抢占目标输入框焦点**。
- **全程 `Esc` 紧急中止**：倒计时与模拟键入期间随时按 `Esc` 立即停止。
- **超长文本保护**：超过安全阈值（默认 256 字符）时弹出二次确认，防止误复制整篇文章导致键盘失控。
- **一键管理员提权**：普通权限启动不弹 UAC；当检测到目标窗口为管理员权限（UIPI 隔离）时自动提示，并支持顶栏一键以管理员身份重启。
- **原生双主题与托盘常驻**：内置「清透浅色」与「中性炭黑」双主题（同步切换 Windows 11 原生标题栏深浅色），支持窗口置顶与最小化到系统托盘。

---

## 快速上手

1. **准备密码**：从密码管理器复制密码到剪贴板，或直接在 ClipTyper 输入框中粘贴/修改。
2. **选择定位方式与延迟**：
   - 使用默认「当前焦点」模式，设置延迟（如 `3s`）；
   - 或按住「拾取」拖到目标密码框（也可将鼠标移至目标框按 `Ctrl+Alt+A`）锁定锚点。
3. **触发输入**：点击 **「开始倒计时输入」** 或按下全局热键 `Ctrl+Alt+V`。倒计时归零后自动逐字输入，输入完毕由你手动确认回车登录。

### 全局快捷键

| 快捷键 | 功能 |
| :--- | :--- |
| `Ctrl + Alt + V` | 触发延迟模拟输入（进行中再次按下可取消） |
| `Ctrl + Alt + A` | 将当前鼠标所在位置的输入框锁定为锚点 |
| `Esc` | 紧急中止倒计时或正在进行的键盘输入 |

### 命令行参数（方便外部联动）

支持通过命令行参数快速唤起，适合与 KeePass、Bitwarden、PowerToys Run 或快捷方式配合使用：

```powershell
# 设置 2 秒延迟、输完自动清空、启动即触发且最小化运行
ClipTyper.exe --delay 2 --auto-clear --trigger --minimized
```

| 参数 | 说明 |
| :--- | :--- |
| `--delay <秒>` | 覆盖本次启动的延迟输入秒数（如 `--delay 2.5`） |
| `--auto-clear` | 本次输入完成后自动清空输入框与系统剪贴板 |
| `--trigger` | 启动后立即触发一次延迟输入任务 |
| `--minimized` | 启动后直接最小化到系统托盘 |

---

## 从源码构建与打包

### 环境要求
- Windows 10 (20H1+) / Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)（含 Windows Desktop 组件）

### 本地开发运行
```powershell
dotnet run --project ClipTyper.csproj
```

### 一键打包单文件 `.exe`
项目根目录内置了打包脚本 [`build.ps1`](./build.ps1)，提供两种分发模式：

```powershell
# 1. 轻量单文件版（约 0.6 MB，需目标机已安装 .NET 10 Desktop Runtime）
.\build.ps1 -Mode framework-dependent

# 2. 独立便携单文件版（约 72 MB，内置运行时，目标机开箱即用）
.\build.ps1 -Mode self-contained
```

构建产物将分别输出至 `dist/framework-dependent/ClipTyper.exe` 与 `dist/self-contained/ClipTyper.exe`。

---

## 项目结构与扩展性

```text
ClipTyper/
├── Assets/                    # 多分辨率透明 app.ico 与 app_icon.png
├── Models/
│   ├── AnchorTarget.cs        # 运行时锚点与按应用持久化坐标预设模型
│   ├── AppSettings.cs         # 非敏感用户偏好设置
│   └── TypingState.cs         # 状态机阶段与结果枚举
├── Native/
│   ├── Win32Api.cs            # user32 / kernel32 / advapi32 / dwmapi P/Invoke
│   ├── ITypingTransport.cs    # 可插拔输出后端抽象（预留 USB/ESP32 硬件 HID 扩展）
│   └── SendInputTransport.cs  # Unicode / ScanCode 双引擎与焦点熔断实现
├── Services/
│   ├── AnchorService.cs       # 窗口探测、UIA 控件高亮、相对坐标换算与激活聚焦
│   ├── ClipboardService.cs    # 剪贴板安全读取、过滤换行符与清空
│   ├── ElevationService.cs    # 进程提权状态检测与 UAC 重启
│   ├── GlobalHotkeyService.cs # 全局热键与剪贴板变化消息挂接
│   ├── SettingsService.cs     # 非敏感配置 JSON 持久化
│   ├── TrayService.cs         # 系统托盘生命周期管理
│   └── TypingOrchestrator.cs  # 倒计时 -> 锚点聚焦 -> 输入 -> 清理状态机
├── Views/
│   ├── MainWindow.xaml(.cs)   # 双页签清爽主界面与双主题切换
│   ├── OverlayWindow.xaml(.cs)# 无焦点悬浮倒计时与进度胶囊
│   └── HighlightOverlayWindow.xaml(.cs) # 拖拽控件高亮框与锚点闪烁预览
└── build.ps1                  # 单文件 EXE 一键构建脚本
```

> **后端扩展预留**：模拟输出层已抽象为 [`ITypingTransport`](Native/ITypingTransport.cs)。如未来需要面向内核级反注入场景接入硬件 HID（例如 ESP32 / USB 模拟物理键盘），只需实现该接口即可复用全部 UI、锚点与安全状态机。

---

## 隐私、安全与能力边界

1. **零敏感数据落盘**：配置文件仅保存在 `%LocalAppData%\ClipTyper\settings.json`，且仅记录延迟、主题、引擎、开关及非敏感窗口坐标预设，**绝不保存任何剪贴板或密码内容**。
2. **零网络请求与常驻钩子**：程序不发起任何网络连接；除输入/倒计时瞬间轮询 `Esc` 中止外，**不挂接常驻全局键盘记录钩子**。
3. **管理员权限窗口（Windows UIPI）**：当目标窗口以管理员身份运行时，普通权限程序调用 `SendInput` 会被 Windows 静默拦截。请点击主界面右上角**盾牌图标**以管理员身份重启后再试。
4. **内核级反注入控件说明**：本程序基于 Windows 标准用户态 `SendInput` API，可覆盖绝大多数禁用粘贴的软件、网页与远程桌面；极少数依赖内核驱动过滤 `LLKHF_INJECTED` 标志的网银安全控件或强反外挂登录器会拦截所有软件层键盘模拟（此类场景通常需借助硬件 USB HID）。

---

## 开源协议

本项目基于 [MIT License](./LICENSE) 开源，欢迎提交 Issue 与 Pull Request。
