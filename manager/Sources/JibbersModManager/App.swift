import SwiftUI
import AppKit


struct JibbersModManagerApp: App {
    @StateObject private var model = ManagerModel()
    var body: some Scene {
        WindowGroup("Jibbers Mod Manager") {
            ContentView().environmentObject(model).frame(minWidth: 820, minHeight: 600)
        }
    }
}

@MainActor
final class ManagerModel: ObservableObject {
    @Published var game: GameInstall? = GameInstall.locate()
    @Published var status = GameInstall.Status()
    @Published var mods: [InstalledMod] = []
    @Published var index: [IndexEntry] = []
    @Published var indexURL: URL?
    @Published var indexError: String?
    @Published var log: [String] = []
    @Published var gameLog = ""
    @Published var busy = false
    @Published var running: Process?

    @AppStorage("backupPath") var backupPath = ManagerModel.defaultBackup
    @AppStorage("indexLocation") var indexLocation = ManagerModel.defaultIndex

    static var defaultBackup: String {
        let project = ("~/Documents/Claude/JibbersModLoader/backup/Jibbers.app" as NSString).expandingTildeInPath
        if FileManager.default.fileExists(atPath: project) { return project }
        return ("~/Library/Application Support/JibbersModManager/backup/Jibbers.app" as NSString).expandingTildeInPath
    }
    static var defaultIndex: String {
        if let bundled = Bundle.main.url(forResource: "mods", withExtension: "json", subdirectory: "index") { return bundled.path }
        return ("~/Documents/Claude/JibbersModLoader/index/mods.json" as NSString).expandingTildeInPath
    }

    var payload: URL { Bundle.main.resourceURL!.appendingPathComponent("payload") }
    var store: ModStore? { game.map { ModStore(game: $0) } }
    var backupExists: Bool { FileManager.default.fileExists(atPath: backupPath) }

    init() { refresh(); loadIndex() }

    func say(_ s: String) {
        let t = DateFormatter.localizedString(from: Date(), dateStyle: .none, timeStyle: .medium)
        log.append("[\(t)] \(s)")
    }

    func refresh() {
        game = game ?? GameInstall.locate()
        guard let game else { return }
        status = game.status()
        mods = ModStore(game: game).installed()
    }

    /// Reads the index off the main thread: a slow URL or a file behind a macOS privacy prompt must not freeze the window.
    func loadIndex() {
        let location = indexLocation
        Task.detached {
            do {
                let (idx, url) = try IndexClient.load(from: location)
                await MainActor.run { self.index = idx.mods; self.indexURL = url; self.indexError = nil }
            } catch {
                await MainActor.run { self.index = []; self.indexError = "Could not read mod index at \(location): \(error.localizedDescription)" }
            }
        }
    }

    /// Runs a step off the main thread, logging as it goes, then refreshes.
    func perform(_ title: String, _ work: @escaping (@escaping (String) -> Void) throws -> Void) {
        busy = true
        say(title)
        let logger: (String) -> Void = { msg in Task { @MainActor in self.say(msg) } }
        Task.detached {
            do { try work(logger) } catch { logger("ERROR: \(error.localizedDescription)") }
            await MainActor.run { self.busy = false; self.refresh() }
        }
    }

    func confirm(_ title: String, _ text: String) -> Bool {
        let a = NSAlert()
        a.messageText = title; a.informativeText = text
        a.addButton(withTitle: "Continue"); a.addButton(withTitle: "Cancel")
        return a.runModal() == .alertFirstButtonReturn
    }

    // MARK: actions

    func installLoader() {
        guard let game else { return }
        if !backupExists && !confirm("No backup found", "There is no backup of the original Jibbers.app at \(backupPath). Make one first from the Setup tab, or continue without (Steam > Verify files can restore the game).") { return }
        if !confirm("Install / repair the loader?", "This copies MelonLoader and JibbersCore next to Jibbers.app, thins GameAssembly.dylib to arm64 and ad-hoc re-signs the app.") { return }
        let payload = self.payload
        perform("Installing loader into \(game.root.path)") { log in try game.installLoader(payload: payload, log: log) }
    }

    func removeLoader() {
        guard let game else { return }
        if !confirm("Remove the loader?", "Deletes MelonLoader and JibbersCore and restores Jibbers.app from \(backupExists ? backupPath : "nothing (no backup found)"). Your mod folders are kept.") { return }
        let backup = backupExists ? URL(fileURLWithPath: backupPath) : nil
        perform("Removing loader") { log in try game.removeLoader(backup: backup, log: log) }
    }

    func makeBackup() {
        guard let game else { return }
        let dest = URL(fileURLWithPath: backupPath)
        perform("Backing up the original game") { log in try game.makeBackup(at: dest, log: log) }
    }

    func toggle(_ mod: InstalledMod) {
        guard let store else { return }
        perform("\(mod.enabled ? "Disabling" : "Enabling") \(mod.manifest.displayName)") { log in try store.setEnabled(mod, !mod.enabled, log: log) }
    }

    func delete(_ mod: InstalledMod) {
        guard let store, confirm("Delete \(mod.manifest.displayName)?", "Removes \(mod.folder.path).") else { return }
        perform("Deleting \(mod.manifest.displayName)") { log in try store.delete(mod, log: log) }
    }

    func install(_ entry: IndexEntry) {
        guard let store, let indexURL else { return }
        perform("Installing \(entry.name)") { log in try IndexClient.install(entry, indexURL: indexURL, store: store, log: log) }
    }

    func play(modded: Bool) {
        guard let game else { return }
        if modded && !status.ready { say("Loader is not ready: \(status.summary)"); return }
        let out = FileManager.default.temporaryDirectory.appendingPathComponent("jibbers-\(modded ? "modded" : "vanilla").log")
        do {
            if !modded { try? FileManager.default.removeItem(at: game.latestLog) }
            running = modded ? try game.launchModded(log: out) : try game.launchVanilla(log: out)
            say("Started Jibbers \(modded ? "with mods" : "vanilla (no MelonLoader)") - pid \(running!.processIdentifier)")
        } catch { say("ERROR launching: \(error.localizedDescription)") }
    }

    func tickGameLog() {
        guard let game, let text = try? String(contentsOf: game.latestLog, encoding: .utf8) else { gameLog = "(no MelonLoader log yet)"; return }
        gameLog = text.split(separator: "\n", omittingEmptySubsequences: false).suffix(80).joined(separator: "\n")
        if let p = running, !p.isRunning { running = nil }
    }
}

struct ContentView: View {
    @EnvironmentObject var model: ManagerModel
    var body: some View {
        VStack(spacing: 0) {
            if model.game == nil {
                Text("Jibbers isn't installed in any Steam library on this Mac.").padding()
            }
            if model.status.needsReapply {
                HStack {
                    Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
                    Text("Steam restored Jibbers' files (an update or 'verify files'). Mods won't load until the loader is re-applied.")
                    Spacer()
                    Button("Re-apply loader") { model.installLoader() }.disabled(model.busy)
                }.padding(10).background(.orange.opacity(0.15))
            }
            TabView {
                SetupView().tabItem { Text("Setup") }
                InstalledView().tabItem { Text("Installed (\(model.mods.count))") }
                BrowseView().tabItem { Text("Browse") }
                PlayView().tabItem { Text("Play") }
            }.padding(10)
            Divider()
            ScrollViewReader { proxy in
                ScrollView {
                    VStack(alignment: .leading, spacing: 2) {
                        ForEach(Array(model.log.enumerated()), id: \.offset) { i, line in
                            Text(line).font(.system(.caption, design: .monospaced)).frame(maxWidth: .infinity, alignment: .leading).id(i)
                        }
                    }.padding(6)
                }
                .frame(height: 120)
                .onChange(of: model.log.count) { _, n in proxy.scrollTo(n - 1) }
            }
        }
    }
}

struct SetupView: View {
    @EnvironmentObject var model: ManagerModel
    var body: some View {
        Form {
            Section("Game") {
                LabeledContent("Folder", value: model.game?.root.path ?? "not found")
                LabeledContent("Status", value: model.status.summary)
                LabeledContent("Loader files", value: model.status.loaderFiles ? "present" : "missing")
                LabeledContent("GameAssembly", value: model.status.gameAssemblyThin ? "arm64 (patched)" : "universal (original)")
                LabeledContent("JibbersCore", value: model.status.coreInstalled ? "installed" : "missing")
            }
            Section("Backup of the original game") {
                TextField("Backup path", text: $model.backupPath)
                LabeledContent("Backup", value: model.backupExists ? "found" : "none yet")
                Button("Make backup now") { model.makeBackup() }.disabled(model.busy || model.backupExists || model.game == nil)
            }
            Section("Loader") {
                HStack {
                    Button(model.status.ready ? "Repair loader" : "Install loader") { model.installLoader() }
                    Button("Remove loader (restore original)") { model.removeLoader() }
                    Button("Refresh") { model.refresh() }
                }.disabled(model.busy || model.game == nil)
            }
            Section("Steam launch option (so Steam's Play button loads mods)") {
                Text("Steam > Jibbers Demo > Properties > General > Launch Options:").font(.caption)
                HStack {
                    Text(model.game?.steamLaunchOption ?? "").font(.system(.body, design: .monospaced)).textSelection(.enabled)
                    Spacer()
                    Button("Copy") {
                        NSPasteboard.general.clearContents()
                        NSPasteboard.general.setString(model.game?.steamLaunchOption ?? "", forType: .string)
                        model.say("Launch option copied to the clipboard")
                    }
                }
            }
        }.formStyle(.grouped)
    }
}

struct InstalledView: View {
    @EnvironmentObject var model: ManagerModel
    var body: some View {
        if model.mods.isEmpty {
            Text("No mods installed yet. Get some from the Browse tab.").frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            List(model.mods) { mod in
                HStack(alignment: .top) {
                    VStack(alignment: .leading, spacing: 3) {
                        Text("\(mod.manifest.displayName)  \(mod.manifest.version ?? "")").font(.headline)
                        Text("by \(mod.manifest.author ?? "unknown") · \(mod.manifest.kind)\(mod.manifest.onlineSafe == true ? " · online-safe" : " · offline only")").font(.caption).foregroundStyle(.secondary)
                        if let d = mod.manifest.description { Text(d).font(.callout) }
                    }
                    Spacer()
                    Text(mod.enabled ? "On" : "Off").font(.callout).foregroundStyle(mod.enabled ? .primary : .secondary)
                    Toggle("Enabled", isOn: Binding(get: { mod.enabled }, set: { _ in model.toggle(mod) }))
                        .toggleStyle(.switch).labelsHidden().disabled(model.busy)
                    Button("Open folder") { NSWorkspace.shared.open(mod.folder) }
                    Button(role: .destructive) { model.delete(mod) } label: { Text("Delete") }.disabled(model.busy)
                }.padding(.vertical, 4)
            }
        }
    }
}

struct BrowseView: View {
    @EnvironmentObject var model: ManagerModel
    var body: some View {
        VStack(alignment: .leading) {
            HStack {
                Text("Mod index:")
                TextField("index URL or path", text: $model.indexLocation)
                Button("Reload") { model.loadIndex() }
            }
            if let e = model.indexError { Text(e).foregroundStyle(.red) }
            ScrollView {
                LazyVGrid(columns: [GridItem(.adaptive(minimum: 240), spacing: 12)], spacing: 12) {
                    ForEach(model.index) { entry in ModCard(entry: entry) }
                }
            }
        }
    }
}

struct ModCard: View {
    @EnvironmentObject var model: ManagerModel
    let entry: IndexEntry
    var installed: InstalledMod? { model.mods.first { $0.id == entry.id } }
    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(entry.name).font(.headline)
            Text("v\(entry.version) · \(entry.author ?? "") · \(entry.type ?? "code")").font(.caption).foregroundStyle(.secondary)
            Text(entry.description ?? "").font(.callout).lineLimit(4)
            Spacer(minLength: 4)
            HStack {
                if let installed {
                    if IndexClient.isNewer(entry.version, than: installed.manifest.version ?? "0") {
                        Button("Update to \(entry.version)") { model.install(entry) }
                    } else {
                        Text("Installed").foregroundStyle(.green)
                    }
                } else {
                    Button("Install") { model.install(entry) }
                }
            }.disabled(model.busy)
        }
        .padding(12).frame(maxWidth: .infinity, minHeight: 150, alignment: .topLeading)
        .background(RoundedRectangle(cornerRadius: 10).fill(Color(nsColor: .controlBackgroundColor)))
    }
}

struct PlayView: View {
    @EnvironmentObject var model: ManagerModel
    let timer = Timer.publish(every: 1, on: .main, in: .common).autoconnect()
    var body: some View {
        VStack(alignment: .leading) {
            HStack {
                Button("Play modded") { model.play(modded: true) }.keyboardShortcut(.defaultAction)
                Button("Play vanilla") { model.play(modded: false) }
                Spacer()
                Text(model.running != nil ? "Jibbers is running" : "Jibbers is not running").foregroundStyle(.secondary)
            }
            Text("MelonLoader log (Latest.log)").font(.caption)
            ScrollView {
                Text(model.gameLog).font(.system(.caption, design: .monospaced)).frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled)
            }.background(Color(nsColor: .textBackgroundColor))
        }
        .onReceive(timer) { _ in model.tickGameLog() }
    }
}
