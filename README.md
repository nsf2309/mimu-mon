# mimu-mon

**Mini and Multiple Resource Monitor** · 迷你多主机资源监控器

Lightweight headless agents for Windows / macOS that expose local hardware metrics over a tiny HTTP API, plus a single-file mobile web dashboard that can watch up to three hosts at once.

极简无头本机监控服务（Windows / macOS 各自原生实现）通过 HTTP API 发布硬件指标；配套单文件网页端，手机上一屏最多同时看 3 台主机。

---

## English

### Features

- **Headless agents** — no tray icon, no always-on window; configure via a separate Settings app
- **Native stacks** — Windows (.NET) and macOS (Swift), not Electron / Tauri / Flutter
- **Anonymous HTTP API** — default port `18888`, in-process cache + per-IP rate limit
- **Metrics** — hostname, CPU, memory, swap/pagefile, GPU (best-effort), disks (capacity + R/W rate), network
- **Web UI** — one HTML file, bilingual (中文 / English), up to 3 hosts, ~1s polling

### Repository layout

| Path | Description |
|------|-------------|
| [`docs/api.md`](docs/api.md) | Shared API contract |
| [`web/`](web/) | Dashboard (`index.html` + `manifest.json`) |
| [`windows/`](windows/) | .NET service + WinForms settings |
| [`macos/`](macos/) | Swift LaunchAgent + SwiftUI settings |

### Quick start — Windows

```powershell
cd windows
dotnet build MimuMon.slnx -c Release
# or: .\publish.ps1
```

1. Run **`MimuMon.Settings.exe` as Administrator**
2. Point it at `MimuMon.Service.exe` → **Install service**
3. Set bind to `0.0.0.0` (not `127.0.0.1`) if phones on LAN need access → **Save & apply**

Config: `%ProgramData%\mimu-mon\config.json`  
Service name: `MimuMon`

Allow firewall (example):

```powershell
netsh advfirewall firewall add rule name="mimu-mon" dir=in action=allow protocol=TCP localport=18888
```

Smoke test:

```powershell
curl http://127.0.0.1:18888/api/v1/health
curl http://127.0.0.1:18888/api/v1/stats
```

### Quick start — macOS

```bash
cd macos
chmod +x build.sh && ./build.sh
```

Open Settings, select the `MimuMonService` binary, enable autostart (LaunchAgent).

- Plist: `~/Library/LaunchAgents/com.mimumon.service.plist`
- Config: `~/Library/Application Support/mimu-mon/config.json`

### Web dashboard

Open [`web/index.html`](web/index.html) locally, or host it on any static server / OSS.

1. **Settings** → add host alias, LAN IP, port (max 3)
2. Layout adapts to 1 / 2 / 3 hosts
3. Polls `http://{ip}:{port}/api/v1/stats` every second
4. Language toggle: **中文 / EN**

> If the page is served over **HTTPS**, browsers block requests to LAN `http://…` (mixed content). Prefer HTTP hosting for LAN monitoring, or open the file / serve it over HTTP.

Fullscreen: use the **Fullscreen** button (Android Chrome) or **Add to Home Screen** (best on iPhone).

### Configuration

```json
{
  "port": 18888,
  "bind": "0.0.0.0",
  "cacheTtlMs": 800,
  "rateLimitPerSec": 5,
  "rateLimitBurst": 10,
  "autoStart": true,
  "uiLang": "zh"
}
```

- Bind `127.0.0.1` → only local machine; use `0.0.0.0` for LAN
- Changing port/bind requires a service restart (Settings → Save & apply)

### Non-goals

- System tray / menu bar resident UI  
- Auth / managed HTTPS certificates  
- Cross-platform UI runtimes  
- Mandatory vendor GPU SDKs (NVML is loaded dynamically when present)

### License

Choose and add a license file when publishing (e.g. MIT).

---

## 中文

### 功能

- **无头服务**：无托盘、无常驻窗口；用独立设置程序改配置
- **原生实现**：Windows（.NET）与 macOS（Swift）分开做，不用跨平台套壳
- **匿名 HTTP API**：默认端口 `18888`，进程内缓存 + 按 IP 限流
- **指标**：机器名、CPU、内存、虚拟内存、GPU（尽力而为）、磁盘（容量 + 读写速率）、网络
- **网页端**：单 HTML，中英可切换，最多 3 台主机，约 1 秒刷新

### 目录

| 路径 | 说明 |
|------|------|
| [`docs/api.md`](docs/api.md) | 统一 API 契约 |
| [`web/`](web/) | 监控页（`index.html` + `manifest.json`） |
| [`windows/`](windows/) | .NET 服务 + WinForms 设置 |
| [`macos/`](macos/) | Swift LaunchAgent + SwiftUI 设置 |

### Windows 快速开始

```powershell
cd windows
dotnet build MimuMon.slnx -c Release
# 或: .\publish.ps1
```

1. **管理员**运行 `MimuMon.Settings.exe`
2. 指定 `MimuMon.Service.exe` → **安装服务**
3. 局域网访问时绑定填 `0.0.0.0`（不要用 `127.0.0.1`）→ **保存并应用**

配置：`%ProgramData%\mimu-mon\config.json`  
服务名：`MimuMon`

防火墙示例：

```powershell
netsh advfirewall firewall add rule name="mimu-mon" dir=in action=allow protocol=TCP localport=18888
```

### macOS 快速开始

```bash
cd macos
chmod +x build.sh && ./build.sh
```

打开设置，选择 `MimuMonService`，安装 / 启用自启。

### 网页端

打开或托管 [`web/index.html`](web/index.html)。

1. **设置** → 添加别名、内网 IP、端口（最多 3 台）
2. 按主机数量自动铺满一屏
3. 每秒请求 `http://{ip}:{port}/api/v1/stats`
4. 右上角可切换 **中文 / EN**

> 页面若是 **HTTPS**，浏览器会拦截访问局域网 `http://…`（混合内容）。监控局域网请用 HTTP 托管，或本机直接打开文件。

全屏：安卓可点 **全屏**；iPhone 建议 **添加到主屏幕** 后再打开。

### 明确不做

- 系统托盘 / 菜单栏常驻  
- 身份验证 / HTTPS 证书托管  
- Electron、Tauri、Flutter 等跨平台 UI  
- 强制捆绑厂商 GPU SDK（有 `nvml.dll` 则动态加载）

---

## API

See [`docs/api.md`](docs/api.md). Main endpoints:

- `GET /api/v1/health`
- `GET /api/v1/stats`
- `OPTIONS *` (CORS `*`)
