import Foundation
import CryptoKit

/// mod.json, the same fields JibbersCore reads.
struct ModManifest: Codable, Hashable {
    var id: String
    var name: String?
    var version: String?
    var author: String?
    var description: String?
    var gameVersion: String?
    var dependencies: [String]?
    var type: String?
    var onlineSafe: Bool?
    var entry: String?

    var displayName: String { name ?? id }
    var kind: String { (type ?? "code").lowercased() }
}

struct InstalledMod: Identifiable, Hashable {
    var id: String { manifest.id }
    var manifest: ModManifest
    var folder: URL
    var enabled: Bool
    var hasOverlay: Bool
}

/// Reads JibbersMods/, writes mods.lock.json (the file JibbersCore reads at startup) and manages audio/file overlays.
struct ModStore {
    let game: GameInstall
    var lockURL: URL { game.modsDir.appendingPathComponent("mods.lock.json") }
    var overlayBackup: URL { game.modsDir.appendingPathComponent(".overlay-backup") }

    struct LockFile: Codable { var enabled: [String: Bool] = [:] }

    func readLock() -> LockFile {
        guard let d = try? Data(contentsOf: lockURL), let l = try? JSONDecoder().decode(LockFile.self, from: d) else { return LockFile() }
        return l
    }

    func writeLock(_ l: LockFile) throws {
        let enc = JSONEncoder(); enc.outputFormatting = [.prettyPrinted, .sortedKeys]
        try FileManager.default.createDirectory(at: game.modsDir, withIntermediateDirectories: true)
        try enc.encode(l).write(to: lockURL)
    }

    func installed() -> [InstalledMod] {
        let fm = FileManager.default
        let lock = readLock()
        guard let dirs = try? fm.contentsOfDirectory(at: game.modsDir, includingPropertiesForKeys: nil) else { return [] }
        return dirs.filter { fm.isDir($0) && !$0.lastPathComponent.hasPrefix(".") }.compactMap { dir in
            guard let d = try? Data(contentsOf: dir.appendingPathComponent("mod.json")),
                  let m = try? JSONDecoder().decode(ModManifest.self, from: d) else { return nil }
            return InstalledMod(manifest: m, folder: dir, enabled: lock.enabled[m.id] ?? true,
                                hasOverlay: fm.isDir(dir.appendingPathComponent("overlay")))
        }.sorted { $0.manifest.displayName.lowercased() < $1.manifest.displayName.lowercased() }
    }

    func setEnabled(_ mod: InstalledMod, _ on: Bool, log: (String) -> Void) throws {
        var lock = readLock()
        for m in installed() where lock.enabled[m.id] == nil { lock.enabled[m.id] = m.enabled }
        lock.enabled[mod.id] = on
        try writeLock(lock)
        if mod.hasOverlay { try on ? applyOverlay(mod, log: log) : removeOverlay(mod, log: log) }
        log("\(mod.manifest.displayName): \(on ? "enabled" : "disabled") (mods.lock.json updated)")
    }

    func delete(_ mod: InstalledMod, log: (String) -> Void) throws {
        if mod.hasOverlay { try removeOverlay(mod, log: log) }
        try FileManager.default.removeItem(at: mod.folder)
        var lock = readLock(); lock.enabled[mod.id] = nil; try writeLock(lock)
        log("Deleted \(mod.manifest.displayName)")
    }

    // MARK: overlays: files that replace game files, e.g. FMOD banks (FMOD reads banks straight from disk)

    /// overlay/ mirrors paths relative to the game folder, e.g.
    /// overlay/Jibbers.app/Contents/Resources/Data/StreamingAssets/Audio/Desktop/Master.bank
    func applyOverlay(_ mod: InstalledMod, log: (String) -> Void) throws {
        let fm = FileManager.default
        let src = mod.folder.appendingPathComponent("overlay")
        var touchedApp = false
        for file in files(under: src) {
            let rel = String(file.path.dropFirst(src.path.count + 1))
            let dest = game.root.appendingPathComponent(rel)
            let backup = overlayBackup.appendingPathComponent(rel)
            if fm.fileExists(atPath: dest.path) && !fm.fileExists(atPath: backup.path) {
                try fm.createDirectory(at: backup.deletingLastPathComponent(), withIntermediateDirectories: true)
                try fm.copyItem(at: dest, to: backup)
            }
            try fm.createDirectory(at: dest.deletingLastPathComponent(), withIntermediateDirectories: true)
            if fm.fileExists(atPath: dest.path) { try fm.removeItem(at: dest) }
            try fm.copyItem(at: file, to: dest)
            touchedApp = touchedApp || rel.hasPrefix("Jibbers.app/")
            log("Overlay: \(rel)")
        }
        if touchedApp { try game.resign(log: log) }
    }

    func removeOverlay(_ mod: InstalledMod, log: (String) -> Void) throws {
        let fm = FileManager.default
        let src = mod.folder.appendingPathComponent("overlay")
        var touchedApp = false
        for file in files(under: src) {
            let rel = String(file.path.dropFirst(src.path.count + 1))
            let dest = game.root.appendingPathComponent(rel)
            let backup = overlayBackup.appendingPathComponent(rel)
            if fm.fileExists(atPath: dest.path) { try fm.removeItem(at: dest) }
            if fm.fileExists(atPath: backup.path) { try fm.moveItem(at: backup, to: dest); log("Restored \(rel)") }
            touchedApp = touchedApp || rel.hasPrefix("Jibbers.app/")
        }
        if touchedApp { try game.resign(log: log) }
    }

    private func files(under dir: URL) -> [URL] {
        guard let e = FileManager.default.enumerator(at: dir, includingPropertiesForKeys: [.isRegularFileKey]) else { return [] }
        return e.compactMap { $0 as? URL }.filter { (try? $0.resourceValues(forKeys: [.isRegularFileKey]).isRegularFile) == true }
    }
}

// MARK: - mod index (Browse tab)

struct IndexEntry: Codable, Identifiable, Hashable {
    var id: String
    var name: String
    var version: String
    var author: String?
    var description: String?
    var type: String?
    var download: String      // zip: relative to the index file, or an https URL
    var sha256: String
}

struct ModIndex: Codable { var mods: [IndexEntry] }

enum IndexClient {
    static func load(from location: String) throws -> (ModIndex, URL) {
        let url = location.hasPrefix("http") ? URL(string: location)! : URL(fileURLWithPath: (location as NSString).expandingTildeInPath)
        let data = try Data(contentsOf: url)
        return (try JSONDecoder().decode(ModIndex.self, from: data), url)
    }

    /// Fetches the zip, checks its sha256, then unpacks it into JibbersMods/<id>/ (replacing an older version).
    static func install(_ entry: IndexEntry, indexURL: URL, store: ModStore, log: (String) -> Void) throws {
        let zipURL = entry.download.hasPrefix("http") ? URL(string: entry.download)!
            : indexURL.deletingLastPathComponent().appendingPathComponent(entry.download)
        log("Downloading \(entry.name) \(entry.version) from \(zipURL.isFileURL ? zipURL.path : zipURL.absoluteString)…")
        let data = try Data(contentsOf: zipURL)
        let hash = SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
        guard hash.lowercased() == entry.sha256.lowercased() else {
            throw ManagerError("sha256 mismatch for \(entry.id): expected \(entry.sha256), got \(hash). Not installed.")
        }
        log("sha256 verified (\(hash.prefix(12))…)")

        let fm = FileManager.default
        let tmp = fm.temporaryDirectory.appendingPathComponent("jibbers-\(UUID().uuidString)")
        try fm.createDirectory(at: tmp, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: tmp) }
        let zip = tmp.appendingPathComponent("mod.zip")
        try data.write(to: zip)
        let out = tmp.appendingPathComponent("out")
        let r = Shell.run("/usr/bin/ditto", ["-x", "-k", zip.path, out.path])
        if r.status != 0 { throw ManagerError("Unzip failed: \(r.output)") }

        // Accept either mod.json at the zip root or inside a single folder
        var root = out
        if !fm.fileExists(atPath: out.appendingPathComponent("mod.json").path),
           let only = try fm.contentsOfDirectory(at: out, includingPropertiesForKeys: nil).filter({ fm.isDir($0) && !$0.lastPathComponent.hasPrefix("__") }).first {
            root = only
        }
        let manifest = try JSONDecoder().decode(ModManifest.self, from: Data(contentsOf: root.appendingPathComponent("mod.json")))
        guard manifest.id == entry.id else { throw ManagerError("Zip contains mod '\(manifest.id)', index says '\(entry.id)'") }

        let dest = store.game.modsDir.appendingPathComponent(entry.id)
        if let old = store.installed().first(where: { $0.id == entry.id }), old.hasOverlay { try store.removeOverlay(old, log: log) }
        if fm.fileExists(atPath: dest.path) { try fm.removeItem(at: dest) }
        try fm.createDirectory(at: store.game.modsDir, withIntermediateDirectories: true)
        try fm.copyItem(at: root, to: dest)
        _ = Shell.run("/usr/bin/xattr", ["-cr", dest.path])

        var lock = store.readLock()
        if lock.enabled[entry.id] == nil { lock.enabled[entry.id] = true }
        try store.writeLock(lock)
        if let mod = store.installed().first(where: { $0.id == entry.id }), mod.hasOverlay, mod.enabled { try store.applyOverlay(mod, log: log) }
        log("Installed \(entry.name) \(manifest.version ?? "") into JibbersMods/\(entry.id)")
    }

    /// Simple dotted-number comparison.
    static func isNewer(_ a: String, than b: String) -> Bool {
        let pa = a.split(separator: ".").map { Int($0) ?? 0 }, pb = b.split(separator: ".").map { Int($0) ?? 0 }
        for i in 0..<max(pa.count, pb.count) {
            let x = i < pa.count ? pa[i] : 0, y = i < pb.count ? pb[i] : 0
            if x != y { return x > y }
        }
        return false
    }
}
