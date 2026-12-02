import Foundation

/// Runs command-line tools (lipo, codesign, ditto, xattr, unzip) and returns their output.
enum Shell {
    struct Result { let status: Int32; let output: String }

    @discardableResult
    static func run(_ tool: String, _ args: [String], env: [String: String] = [:]) -> Result {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        var environment = ProcessInfo.processInfo.environment
        env.forEach { environment[$0] = $1 }
        p.environment = environment
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = pipe
        do { try p.run() } catch { return Result(status: -1, output: "\(tool): \(error.localizedDescription)") }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        return Result(status: p.terminationStatus, output: String(decoding: data, as: UTF8.self))
    }

    /// Starts a process without waiting (used to launch the game).
    static func launch(_ tool: String, _ args: [String], cwd: URL, env: [String: String], logTo: URL) throws -> Process {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: tool)
        p.arguments = args
        p.currentDirectoryURL = cwd
        var environment = ProcessInfo.processInfo.environment
        env.forEach { environment[$0] = $1 }
        p.environment = environment
        FileManager.default.createFile(atPath: logTo.path, contents: nil)
        let handle = try FileHandle(forWritingTo: logTo)
        p.standardOutput = handle
        p.standardError = handle
        try p.run()
        return p
    }
}

extension FileManager {
    func isDir(_ url: URL) -> Bool {
        var d: ObjCBool = false
        return fileExists(atPath: url.path, isDirectory: &d) && d.boolValue
    }
}
