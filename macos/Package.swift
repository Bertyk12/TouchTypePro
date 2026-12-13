// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "TouchTypePro",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(
            name: "TouchTypePro",
            path: "Sources/TouchTypePro"
        )
    ]
)
