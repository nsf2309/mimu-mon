// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MimuMonSettings",
    platforms: [.macOS(.v13)],
    dependencies: [
        .package(path: "../MimuMonCore")
    ],
    targets: [
        .executableTarget(
            name: "MimuMonSettings",
            dependencies: ["MimuMonCore"],
            path: "Sources"
        )
    ]
)
