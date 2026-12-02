import Foundation

/// Finds Jibbers, reports the loader's state, and installs, repairs or removes it.
struct GameInstall {
    static let appID = "5430710"
    static let folderNames = ["Jibbers Demo", "Jibbers"]

    let root: URL                         // .../steamapps/common/Jibbers Demo
    var app: URL { root.appendingPathComponent("Jibbers.app") }
    var gameAssembly: URL { app.appendingPathComponent("Contents/Frameworks/GameAssembly.dylib") }
    var binary: URL { app.appendingPathComponent("Contents/MacOS/Jibbers") }
    var launcher: URL { root.appendingPathComponent("melonloader-launch.sh") }
    var bootstrap: URL { root.appendingPathComponent("MelonLoader.Bootstrap.dylib") }
    var melonDir: URL { root.appendingPathComponent("MelonLoader") }
    var coreDll: URL { root.appendingPathComponent("Mods/JibbersCore.dll") }
    var modsDir: URL { root.appendingPathComponent("JibbersMods") }
    var latestLog: URL { melonDir.appendingPathComponent("Latest.log") }

    /// Every Steam library folder from libraryfolders.vdf, then the folder that holds Jibbers.
    static func locate() -> GameInstall? {
        let steam = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/Steam/steamapps")
        var libraries = [steam]
        if let vdf = try? String(contentsOf: steam.appendingPathComponent("libraryfolders.vdf"), encoding: .utf8) {
            for line in vdf.split(separator: "\n") where line.contains("\"path\"") {
                let parts = line.split(separator: "\"")
                if parts.count >= 4 { libraries.append(URL(fileURLWithPath: String(parts[3])).appendingPathComponent("steamapps")) }
            }
        }
        for lib in libraries {
            for name in folderNames {
                let root = lib.appendingPathComponent("common/\(name)")
                if FileManager.default.fileExists(atPath: root.appendingPathComponent("Jibbers.app").path) {
                    return GameInstall(root: root)
                }
            }
        }
        return nil
    }

    struct Status {
        var loaderFiles = false
        var gameAssemblyThin = false
        var signatureOK = false
        var coreInstalled = false
        var needsReapply: Bool { loaderFiles && !gameAssemblyThin }   // Steam update/verify restored the universal binary
        var ready: Bool { loaderFiles && gameAssemblyThin && coreInstalled }
        var summary: String {
            if ready { return "Loader installed and ready" }
            if needsReapply { return "Steam restored the game files (update or verify) - re-apply the loader" }
            if loaderFiles { return "Loader partly installed - repair it" }
            return "Loader not installed"
        }
    }

    func status() -> Status {
        var s = Status()
        let fm = FileManager.default
        s.loaderFiles = fm.fileExists(atPath: launcher.path) && fm.fileExists(atPath: bootstrap.path) && fm.isDir(melonDir)
        let info = Shell.run("/usr/bin/lipo", ["-archs", gameAssembly.path]).output.trimmingCharacters(in: .whitespacesAndNewlines)
        s.gameAssemblyThin = info == "arm64"
        s.signatureOK = Shell.run("/usr/bin/codesign", ["--verify", app.path]).status == 0
        s.coreInstalled = fm.fileExists(atPath: coreDll.path)
        return s
    }

    // MARK: install / repair / remove

    /// Copies the loader payload next to the app, thins GameAssembly to arm64 and ad-hoc re-signs the app.
    func installLoader(payload: URL, log: (String) -> Void) throws {
        let fm = FileManager.default
        guard fm.isDir(payload.appendingPathComponent("MelonLoader")) else { throw ManagerError("Loader payload missing in the app bundle: \(payload.path)") }

        log("Copying MelonLoader, bootstrap, launcher and JibbersCore…")
        for item in ["MelonLoader", "MelonLoader.Bootstrap.dylib", "melonloader-launch.sh", "Mods"] {
            let src = payload.appendingPathComponent(item)
            let r = Shell.run("/usr/bin/ditto", [src.path, root.appendingPathComponent(item).path])
            if r.status != 0 { throw ManagerError("Copying \(item) failed: \(r.output)") }
        }
        try fm.createDirectory(at: modsDir, withIntermediateDirectories: true)
        _ = Shell.run("/bin/chmod", ["+x", launcher.path])
        _ = Shell.run("/usr/bin/xattr", ["-cr", root.appendingPathComponent("MelonLoader").path, bootstrap.path, launcher.path])

        if Shell.run("/usr/bin/lipo", ["-archs", gameAssembly.path]).output.trimmingCharacters(in: .whitespacesAndNewlines) != "arm64" {
            log("Thinning GameAssembly.dylib to arm64 (Cpp2IL can't read universal binaries)…")
            let tmp = gameAssembly.deletingLastPathComponent().appendingPathComponent("GameAssembly.dylib.arm64")
            let r = Shell.run("/usr/bin/lipo", ["-thin", "arm64", gameAssembly.path, "-output", tmp.path])
            if r.status != 0 { throw ManagerError("lipo failed: \(r.output)") }
            try fm.removeItem(at: gameAssembly)
            try fm.moveItem(at: tmp, to: gameAssembly)
        } else {
            log("GameAssembly.dylib is already arm64")
        }
        try resign(log: log)
        log("Loader installed.")
    }

    func resign(log: (String) -> Void) throws {
        log("Ad-hoc re-signing Jibbers.app…")
        let r = Shell.run("/usr/bin/codesign", ["--force", "--deep", "--sign", "-", app.path])
        if r.status != 0 { throw ManagerError("codesign failed: \(r.output)") }
    }

    /// Deletes the loader files and puts the original app back from the backup.
    func removeLoader(backup: URL?, log: (String) -> Void) throws {
        let fm = FileManager.default
        for item in ["MelonLoader", "MelonLoader.Bootstrap.dylib", "melonloader-launch.sh", "Mods/JibbersCore.dll"] {
            let u = root.appendingPathComponent(item)
            if fm.fileExists(atPath: u.path) { try fm.removeItem(at: u); log("Removed \(item)") }
        }
        if let backup, fm.fileExists(atPath: backup.path) {
            log("Restoring Jibbers.app from \(backup.path)…")
            let tmp = root.appendingPathComponent("Jibbers.app.restoring")
            let r = Shell.run("/usr/bin/ditto", [backup.path, tmp.path])
            if r.status != 0 { throw ManagerError("Restore failed: \(r.output)") }
            try fm.removeItem(at: app)
            try fm.moveItem(at: tmp, to: app)
            log("Original game restored. Your mods in JibbersMods/ were kept.")
        } else {
            log("No backup found: use Steam > Properties > Installed Files > Verify integrity to restore the original app.")
        }
    }

    /// Makes a backup copy of the untouched app (only when GameAssembly is still the original universal binary).
    func makeBackup(at backup: URL, log: (String) -> Void) throws {
        if Shell.run("/usr/bin/lipo", ["-archs", gameAssembly.path]).output.contains("x86_64") == false {
            throw ManagerError("The game is already modified; verify files in Steam first, then back up.")
        }
        try FileManager.default.createDirectory(at: backup.deletingLastPathComponent(), withIntermediateDirectories: true)
        log("Backing up Jibbers.app to \(backup.path) (about 2.5 GB)…")
        let r = Shell.run("/usr/bin/ditto", [app.path, backup.path])
        if r.status != 0 { throw ManagerError("Backup failed: \(r.output)") }
        log("Backup done.")
    }

    // MARK: launch

    func launchModded(log: URL) throws -> Process {
        try Shell.launch(launcher.path, [binary.path], cwd: root,
                         env: ["SteamAppId": Self.appID, "SteamGameId": Self.appID, "MELONLOADER_NO_TERMINAL": "1"], logTo: log)
    }

    /// Runs the game binary directly with no DYLD injection: MelonLoader never loads.
    func launchVanilla(log: URL) throws -> Process {
        try Shell.launch(binary.path, [], cwd: root, env: ["SteamAppId": Self.appID, "SteamGameId": Self.appID], logTo: log)
    }

    var steamLaunchOption: String { "\"\(launcher.path)\" %command%" }
}

struct ManagerError: LocalizedError {
    let message: String
    init(_ m: String) { message = m }
    var errorDescription: String? { message }
}
