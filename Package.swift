// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "VoiceDive",
    platforms: [.macOS(.v26)],
    targets: [
        .target(name: "DiveCore"),
        .executableTarget(name: "VoiceDive", dependencies: ["DiveCore"]),
        .executableTarget(name: "DiveFixture"),
        .testTarget(name: "DiveCoreTests", dependencies: ["DiveCore"]),
    ],
    swiftLanguageModes: [.v5]
)
