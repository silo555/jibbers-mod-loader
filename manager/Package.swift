// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "JibbersModManager",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "JibbersModManager", path: "Sources/JibbersModManager",
                          swiftSettings: [.unsafeFlags(["-swift-version", "5"])])
    ]
)
