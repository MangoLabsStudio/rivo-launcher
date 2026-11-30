// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "ErisedAILauncher",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .executable(name: "ErisedAILauncher", targets: ["ErisedAILauncher"])
    ],
    targets: [
        .executableTarget(
            name: "ErisedAILauncher",
            path: "Sources/ErisedAILauncher",
            exclude: ["Resources/LOGO_SOURCES.md"],
            resources: [
                .process("Resources")
            ]
        )
    ]
)
