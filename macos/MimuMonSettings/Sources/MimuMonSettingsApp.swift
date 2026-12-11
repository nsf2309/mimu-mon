import AppKit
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

private enum Lang: String {
    case zh, en
}

struct SettingsView: View {
    @State private var lang: Lang = {
        let v = UserDefaults.standard.string(forKey: "uiLang") ?? "zh"
        return v == "en" ? .en : .zh
    }()
    @State private var port: Int = 18888
    @State private var bind: String = "0.0.0.0"
    @State private var cacheTtlMs: Int = 800
    @State private var rateLimitPerSec: Double = 5
    @State private var rateLimitBurst: Double = 10
    @State private var autoStart: Bool = true
    @State private var servicePath: String = ""
    @State private var statusText: String = ""
    @State private var message: String?

    private func t(_ zh: String, _ en: String) -> String { lang == .en ? en : zh }

    var body: some View {
        Form {
            Section {
                Picker(t("语言", "Language"), selection: $lang) {
                    Text("中文").tag(Lang.zh)
                    Text("English").tag(Lang.en)
                }
                .pickerStyle(.segmented)
            }

            Section(t("监听", "Listen")) {
                TextField(t("端口", "Port"), value: $port, format: .number)
                TextField(t("绑定地址", "Bind address"), text: $bind)
            }
            Section(t("性能", "Performance")) {
                TextField(t("缓存 TTL (ms)", "Cache TTL (ms)"), value: $cacheTtlMs, format: .number)
                TextField(t("限流 / 秒", "Rate limit / sec"), value: $rateLimitPerSec, format: .number)
                TextField(t("限流突发", "Rate burst"), value: $rateLimitBurst, format: .number)
            }
            Section(t("自启", "Autostart")) {
                Toggle(t("开机自动启动服务", "Start service at login"), isOn: $autoStart)
            }
            Section(t("服务程序", "Service binary")) {
                HStack {
                    TextField("MimuMonService", text: $servicePath)
                    Button(t("选择…", "Browse…")) { pickService() }
                }
            }
            Section {
                Text(statusText)
                Text(t("配置: ", "Config: ") + AppConfig.configPath.path)
                    .font(.caption)
                    .foregroundStyle(.secondary)
            }
            Section {
                HStack {
                    Button(t("保存并应用", "Save & apply")) { saveAndApply() }
                    Button(t("安装 / 启用自启", "Install / enable")) { installAgent() }
                    Button(t("停止并禁用", "Stop & disable")) { uninstallAgent() }
                    Button(t("刷新状态", "Refresh")) { refreshStatus() }
                }
            }
            if let message {
                Section {
                    Text(message).foregroundStyle(.secondary)
                }
            }
        }
        .padding()
        .onAppear {
            loadConfig()
            guessServicePath()
            refreshStatus()
            NSApp.mainWindow?.title = t("mimu-mon 设置", "mimu-mon Settings")
        }
        .onChange(of: lang) { newValue in
            UserDefaults.standard.set(newValue.rawValue, forKey: "uiLang")
            NSApp.mainWindow?.title = t("mimu-mon 设置", "mimu-mon Settings")
            refreshStatus()
        }
    }

    private func loadConfig() {
        var cfg = AppConfig.loadOrCreate()
        cfg.normalize()
        port = cfg.port
        bind = cfg.bind
        cacheTtlMs = cfg.cacheTtlMs
        rateLimitPerSec = cfg.rateLimitPerSec
        rateLimitBurst = cfg.rateLimitBurst
        autoStart = cfg.autoStart
    }

    private func currentConfig() -> AppConfig {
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

    private func guessServicePath() {
        let candidates = [
            FileManager.default.currentDirectoryPath + "/MimuMonService/.build/release/MimuMonService",
            NSHomeDirectory() + "/.local/bin/MimuMonService"
        ]
        if let hit = candidates.first(where: { FileManager.default.isExecutableFile(atPath: $0) }) {
            servicePath = hit
        }
    }

    private func pickService() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        if panel.runModal() == .OK, let url = panel.url {
            servicePath = url.path
        }
    }

    private func saveAndApply() {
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

    private func installAgent() {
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

    private func uninstallAgent() {
        _ = LaunchAgent.bootout()
        LaunchAgent.removePlist()
        message = t("已停止并移除 LaunchAgent。", "LaunchAgent stopped and removed.")
        refreshStatus()
    }

    private func refreshStatus() {
        let loaded = LaunchAgent.isLoaded()
        let state = loaded ? t("已加载", "Loaded") : t("未加载", "Not loaded")
        statusText = t("服务状态: ", "Service: ") + state + "  |  " + AppInfo.launchAgentLabel
    }
}
