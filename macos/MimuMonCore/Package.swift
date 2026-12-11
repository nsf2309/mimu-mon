// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "MimuMonCore",
    platforms: [.macOS(.v13)],
    products: [
        .library(name: "MimuMonCore", targets: ["MimuMonCore"])
    ],
    targets: [
        .target(
            name: "MimuMonCore",
            path: "Sources/MimuMonCore"
        )
    ]
)
