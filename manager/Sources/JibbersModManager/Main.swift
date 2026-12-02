import Foundation
import SwiftUI

/// Starts the window app, or with --cli runs one command using the same code paths as the buttons:
///   status | backup | install-loader | remove-loader | list | enable <id> | disable <id> | delete <id>
///   index | install <id> | play-modded | play-vanilla | launch-option
@main
enum Main {
    static func main() {
        let args = Array(CommandLine.arguments.dropFirst())
        guard args.first == "--cli" else { JibbersModManagerApp.main(); return }
        exit(CLI.run(Array(args.dropFirst())))
    }
}

enum CLI {
    static func run(_ args: [String]) -> Int32 {
        let log: (String) -> Void = { print($0) }
        guard let game = GameInstall.locate() else { print("Jibbers not found in any Steam library"); return 1 }
        let store = ModStore(game: game)
        let bundle = Bundle.main.resourceURL ?? URL(fileURLWithPath: ".")
        let backup = URL(fileURLWithPath: ProcessInfo.processInfo.environment["JIBBERS_BACKUP"] ?? ManagerModelDefaults.backup)
        let indexLocation = ProcessInfo.processInfo.environment["JIBBERS_INDEX"] ?? ManagerModelDefaults.index
        func mod(_ id: String) throws -> InstalledMod {
            guard let m = store.installed().first(where: { $0.id == id }) else { throw ManagerError("No installed mod '\(id)'") }
            return m
        }
        do {
            switch args.first ?? "status" {
            case "status":
                let s = game.status()
                print("game: \(game.root.path)\nstatus: \(s.summary)\nloaderFiles=\(s.loaderFiles) gameAssemblyArm64=\(s.gameAssemblyThin) coreInstalled=\(s.coreInstalled) signatureOK=\(s.signatureOK) needsReapply=\(s.needsReapply)\nbackup: \(backup.path) exists=\(FileManager.default.fileExists(atPath: backup.path))")
            case "backup": try game.makeBackup(at: backup, log: log)
            case "install-loader": try game.installLoader(payload: bundle.appendingPathComponent("payload"), log: log)
            case "remove-loader": try game.removeLoader(backup: FileManager.default.fileExists(atPath: backup.path) ? backup : nil, log: log)
            case "list":
                for m in store.installed() { print("\(m.id)\t\(m.manifest.version ?? "")\t\(m.manifest.kind)\t\(m.enabled ? "enabled" : "disabled")\t\(m.folder.path)") }
            case "enable": try store.setEnabled(try mod(args[1]), true, log: log)
            case "disable": try store.setEnabled(try mod(args[1]), false, log: log)
            case "delete": try store.delete(try mod(args[1]), log: log)
            case "index":
                let (idx, _) = try IndexClient.load(from: indexLocation)
                for e in idx.mods { print("\(e.id)\t\(e.version)\t\(e.type ?? "")\t\(e.download)") }
            case "install":
                let (idx, url) = try IndexClient.load(from: indexLocation)
                guard let e = idx.mods.first(where: { $0.id == args[1] }) else { throw ManagerError("'\(args[1])' is not in the index") }
                try IndexClient.install(e, indexURL: url, store: store, log: log)
            case "play-modded":
                let p = try game.launchModded(log: FileManager.default.temporaryDirectory.appendingPathComponent("jibbers-modded.log"))
                print("started modded, pid \(p.processIdentifier)")
            case "play-vanilla":
                try? FileManager.default.removeItem(at: game.latestLog)
                let p = try game.launchVanilla(log: FileManager.default.temporaryDirectory.appendingPathComponent("jibbers-vanilla.log"))
                print("started vanilla, pid \(p.processIdentifier)")
            case "launch-option": print(game.steamLaunchOption)
            default: print("unknown command"); return 2
            }
            return 0
        } catch {
            print("ERROR: \(error.localizedDescription)")
            return 1
        }
    }
}

enum ManagerModelDefaults {
    static var backup: String {
        let project = ("~/Documents/Claude/JibbersModLoader/backup/Jibbers.app" as NSString).expandingTildeInPath
        if FileManager.default.fileExists(atPath: project) { return project }
        return ("~/Library/Application Support/JibbersModManager/backup/Jibbers.app" as NSString).expandingTildeInPath
    }
    static var index: String {
        if let bundled = Bundle.main.url(forResource: "mods", withExtension: "json", subdirectory: "index") { return bundled.path }
        return ("~/Documents/Claude/JibbersModLoader/index/mods.json" as NSString).expandingTildeInPath
    }
}
