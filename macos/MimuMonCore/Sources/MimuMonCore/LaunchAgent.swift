import Foundation

public enum LaunchAgent {
    public static var plistURL: URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home.appendingPathComponent("Library/LaunchAgents/\(AppInfo.launchAgentLabel).plist")
    }

    public static func writePlist(serviceExecutable: URL, autoStart: Bool) throws {
        let dict: [String: Any] = [
            "Label": AppInfo.launchAgentLabel,
            "ProgramArguments": [serviceExecutable.path],
            "RunAtLoad": autoStart,
            "KeepAlive": autoStart,
            "StandardOutPath": AppConfig.configDirectory.appendingPathComponent("service.out.log").path,
            "StandardErrorPath": AppConfig.configDirectory.appendingPathComponent("service.err.log").path
        ]
        let data = try PropertyListSerialization.data(fromPropertyList: dict, format: .xml, options: 0)
        let dir = plistURL.deletingLastPathComponent()
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        try data.write(to: plistURL, options: .atomic)
    }

    public static func removePlist() {
        try? FileManager.default.removeItem(at: plistURL)
    }

    @discardableResult
    public static func bootout() -> Int32 {
        runLaunchctl(["bootout", "gui/\(getuid())/\(AppInfo.launchAgentLabel)"])
    }

    @discardableResult
    public static func bootstrap() -> Int32 {
        runLaunchctl(["bootstrap", "gui/\(getuid())", plistURL.path])
    }

    @discardableResult
    public static func kickstart() -> Int32 {
        runLaunchctl(["kickstart", "-k", "gui/\(getuid())/\(AppInfo.launchAgentLabel)"])
    }

    public static func isLoaded() -> Bool {
        runLaunchctl(["print", "gui/\(getuid())/\(AppInfo.launchAgentLabel)"]) == 0
    }

    private static func runLaunchctl(_ args: [String]) -> Int32 {
        let proc = Process()
        proc.executableURL = URL(fileURLWithPath: "/bin/launchctl")
        proc.arguments = args
        proc.standardOutput = Pipe()
        proc.standardError = Pipe()
        do {
            try proc.run()
            proc.waitUntilExit()
            return proc.terminationStatus
        } catch {
            return -1
        }
    }
}
