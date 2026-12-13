import AppKit
import Combine
import MimuMonCore
import SwiftUI

@main
struct MimuMonSettingsApp: App {
    var body: some Scene {
        WindowGroup {
            SettingsView()
                .frame(minWidth: 520, minHeight: 460)
        }
        .windowResizability(.contentSize)
    }
}

enum Lang: String {
    case zh, en
}

/// 界面状态放在 `ObservableObject` 里，而不是用 `@State`。
///
/// macOS 26 及更新的 SDK 里 `@State` 是宏（`SwiftUIMacros.StateMacro`），
/// 其实现只随 Xcode 一起安装。只装了 Command Line Tools 的机器上
/// 编译会报 “plugin for module 'SwiftUIMacros' not found”。
/// `ObservableObject` / `@StateObject` / `@Published` 都是属性包装器，
/// 不依赖宏插件，因此在只有 CLT 的环境里也能编译通过。
final class SettingsModel: ObservableObject {
    @Published var lang: Lang = {
        let v = UserDefaults.standard.string(forKey: "uiLang") ?? "zh"
        return v == "en" ? .en : .zh
    }() {
        didSet {
            UserDefaults.standard.set(lang.rawValue, forKey: "uiLang")
            updateWindowTitle()
            refreshStatus()
        }
    }

    @Published var port: Int = 18888
    @Published var bind: String = "0.0.0.0"
    @Published var cacheTtlMs: Int = 800
    @Published var rateLimitPerSec: Double = 5
    @Published var rateLimitBurst: Double = 10
    @Published var autoStart: Bool = true
    @Published var servicePath: String = ""
    @Published var statusText: String = ""
    @Published var message: String?

    init() {
        loadConfig()
        guessServicePath()
        refreshStatus()
    }

    func t(_ zh: String, _ en: String) -> String { lang == .en ? en : zh }

    func windowTitle() -> String { t("mimu-mon 设置", "mimu-mon Settings") }

    func updateWindowTitle() {
        let title = windowTitle()
        NSApp.mainWindow?.title = title
        for window in NSApp.windows where window.canBecomeMain {
            window.title = title
        }
    }

    func loadConfig() {
        var cfg = AppConfig.loadOrCreate()
        cfg.normalize()
        port = cfg.port
        bind = cfg.bind
        cacheTtlMs = cfg.cacheTtlMs
        rateLimitPerSec = cfg.rateLimitPerSec
        rateLimitBurst = cfg.rateLimitBurst
        autoStart = cfg.autoStart
    }

    func currentConfig() -> AppConfig {
        var cfg = AppConfig(
            port: port,
            bind: bind,
            cacheTtlMs: cacheTtlMs,
            rateLimitPerSec: rateLimitPerSec,
            rateLimitBurst: rateLimitBurst,
            autoStart: autoStart
        )
        cfg.normalize()
        return cfg
    }

    func guessServicePath() {
        guard servicePath.isEmpty else { return }
        let exeDir = Bundle.main.bundleURL.deletingLastPathComponent()
        let candidates = [
            exeDir.appendingPathComponent("../../../MimuMonService/.build/release/MimuMonService").path,
            FileManager.default.currentDirectoryPath + "/MimuMonService/.build/release/MimuMonService",
            NSHomeDirectory() + "/.local/bin/MimuMonService"
        ]
        for candidate in candidates {
            let path = URL(fileURLWithPath: candidate).standardizedFileURL.path
            if FileManager.default.isExecutableFile(atPath: path) {
                servicePath = path
                return
            }
        }
    }

    func pickService() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.message = t("选择 MimuMonService 可执行文件", "Choose the MimuMonService executable")
        if panel.runModal() == .OK, let url = panel.url {
            servicePath = url.path
        }
    }

    func saveAndApply() {
        let cfg = currentConfig()
        cfg.save()
        if LaunchAgent.isLoaded() {
            _ = LaunchAgent.kickstart()
            message = t("配置已保存，服务已重启。", "Settings saved. Service restarted.")
        } else {
            message = t("配置已保存。请先安装 / 启用自启。", "Settings saved. Please install / enable autostart first.")
        }
        refreshStatus()
    }

    func installAgent() {
        let cfg = currentConfig()
        cfg.save()
        let path = servicePath.trimmingCharacters(in: .whitespacesAndNewlines)
        guard FileManager.default.isExecutableFile(atPath: path) else {
            message = t("请指定有效的 MimuMonService 可执行文件。", "Select a valid MimuMonService executable.")
            return
        }
        do {
            try LaunchAgent.writePlist(serviceExecutable: URL(fileURLWithPath: path), autoStart: cfg.autoStart)
            _ = LaunchAgent.bootout()
            let code = LaunchAgent.bootstrap()
            _ = LaunchAgent.kickstart()
            message = code == 0
                ? t("LaunchAgent 已安装并启动。", "LaunchAgent installed and started.")
                : t("LaunchAgent 写入完成，bootstrap 返回 ", "LaunchAgent written; bootstrap returned ") + "\(code)."
        } catch {
            message = t("安装失败: ", "Install failed: ") + error.localizedDescription
        }
        refreshStatus()
    }

    func uninstallAgent() {
        _ = LaunchAgent.bootout()
        LaunchAgent.removePlist()
        message = t("已停止并移除 LaunchAgent。", "LaunchAgent stopped and removed.")
        refreshStatus()
    }

    func refreshStatus() {
        let loaded = LaunchAgent.isLoaded()
        let state = loaded ? t("已加载", "Loaded") : t("未加载", "Not loaded")
        statusText = t("服务状态: ", "Service: ") + state + "  |  " + AppInfo.launchAgentLabel
    }
}

struct SettingsView: View {
    @StateObject private var model = SettingsModel()

    var body: some View {
        Form {
            Section {
                Picker(model.t("语言", "Language"), selection: $model.lang) {
                    Text("中文").tag(Lang.zh)
                    Text("English").tag(Lang.en)
                }
                .pickerStyle(.segmented)
            }

            Section(model.t("监听", "Listen")) {
                TextField(model.t("端口", "Port"), value: $model.port, format: .number)
                TextField(model.t("绑定地址", "Bind address"), text: $model.bind)
            }
            Section(model.t("性能", "Performance")) {
                TextField(model.t("缓存 TTL (ms)", "Cache TTL (ms)"), value: $model.cacheTtlMs, format: .number)
                TextField(model.t("限流 / 秒", "Rate limit / sec"), value: $model.rateLimitPerSec, format: .number)
                TextField(model.t("限流突发", "Rate burst"), value: $model.rateLimitBurst, format: .number)
            }
            Section(model.t("自启", "Autostart")) {
                Toggle(model.t("开机自动启动服务", "Start service at login"), isOn: $model.autoStart)
            }
            Section(model.t("服务程序", "Service binary")) {
                HStack {
                    TextField("MimuMonService", text: $model.servicePath)
                    Button(model.t("选择…", "Browse…")) { model.pickService() }
                }
            }
            Section {
                Text(model.statusText)
                Text(model.t("配置: ", "Config: ") + AppConfig.configPath.path)
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            Section {
                HStack {
                    Button(model.t("保存并应用", "Save & apply")) { model.saveAndApply() }
                    Button(model.t("安装 / 启用自启", "Install / enable")) { model.installAgent() }
                    Button(model.t("停止并禁用", "Stop & disable")) { model.uninstallAgent() }
                    Button(model.t("刷新状态", "Refresh")) { model.refreshStatus() }
                }
            }
            if let message = model.message {
                Section {
                    Text(message).foregroundStyle(.secondary)
                }
            }
        }
        .padding()
        .onAppear {
            // 直接以可执行文件方式启动（非 .app bundle）时，
            // 让进程变成常规前台应用，窗口才会正常显示并获得焦点。
            NSApp.setActivationPolicy(.regular)
            NSApp.activate(ignoringOtherApps: true)
            model.updateWindowTitle()
            model.refreshStatus()
        }
    }
}
