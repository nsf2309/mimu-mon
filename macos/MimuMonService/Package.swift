// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MimuMonService",
    platforms: [.macOS(.v13)],
    dependencies: [
        .package(path: "../MimuMonCore")
    ],
    targets: [
        .executableTarget(
            name: "MimuMonService",
            dependencies: ["MimuMonCore"],
            path: "Sources"
        )
    ]
)
