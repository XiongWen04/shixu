import Foundation

func check(_ value: @autoclosure () throws -> Bool, file: StaticString = #filePath, line: UInt = #line) throws {
    guard try value() else { fputs("Native assertion failed at \(file):\(line)\n", stderr); exit(1) }
}
@main struct NativeTests {
    static func main() throws {
        // The disabled vault exercises validation without touching any user/CI Keychain.
        let vault = LoginVault(enabled: false)
        try check(try vault.load() == nil)
        try vault.clear()
        let login: [String: Any] = ["url": "https://abcdefghijklmnopqrst.supabase.co", "remember": true,
            "password": "must-not-persist", "session": ["access_token": "fake-access", "refresh_token": "fake-refresh",
            "expires_at": 1900000000, "user": ["id": "00000000-0000-4000-8000-000000000001", "email": "synthetic@example.invalid"]]]
        let sanitized = try LoginVault.validated(login)
        try check(sanitized["password"] == nil)
        try vault.save(login)
        try check(try vault.load() == nil)
        var invalidLogin = login; invalidLogin["url"] = "https://attacker.invalid"
        do { try vault.save(invalidLogin); fatalError("invalid login host accepted") } catch LoginVaultError.invalidSession {}
        invalidLogin = login; invalidLogin["password"] = String(repeating: "x", count: 70000)
        do { try vault.save(invalidLogin); fatalError("oversized session accepted") } catch LoginVaultError.invalidSession {}
        let root = FileManager.default.temporaryDirectory.appendingPathComponent("shixu-native-tests-" + UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: root) }
        let store = try NativeStore(root: root)
        try check(try store.load("local") == nil)
        let one = try store.save("local",record: ["tasks":[]],expected: 0)
        try check(one["revision"] as? Int == 1)
        do { _ = try store.save("local",record: [:],expected: 0); fatalError("stale revision accepted") } catch StoreError.conflict {}
        _ = try store.save("local",record: ["tasks":["test"]],expected: 1)
        let backup = try NativeStore.read(store.path("local").appendingPathExtension("backup")) as! [String:Any]
        try check(backup["revision"] as? Int == 1)
        _ = try store.save("../escape",record: [:],expected: 0)
        try check(!FileManager.default.fileExists(atPath: root.appendingPathComponent("escape.json").path))
        let target = root.appendingPathComponent("moved")
        _ = try store.migrate(to: target)
        try check((try store.load("local") as? [String:Any])?["revision"] as? Int == 2)
        try check(FileManager.default.fileExists(atPath: root.appendingPathComponent("Data").path))
        let occupied = root.appendingPathComponent("occupied")
        try FileManager.default.createDirectory(at: occupied,withIntermediateDirectories: true)
        try Data("keep".utf8).write(to: occupied.appendingPathComponent("existing"))
        do { _ = try store.migrate(to: occupied); fatalError("occupied migration accepted") } catch StoreError.occupied {}
        _ = try store.save("local", record: ["tasks":["after migration"]], expected: 2)
        let reopened = try NativeStore(root: root)
        try check((try reopened.load("local") as? [String: Any])?["revision"] as? Int == 3)
        let sourcePath = root.appendingPathComponent("Data").appendingPathComponent(try store.path("local").lastPathComponent)
        try check((try NativeStore.read(sourcePath) as? [String: Any])?["revision"] as? Int == 2)
        // Missing primary with a surviving backup must never create empty records/settings.
        let orphan = try store.path("orphan")
        try NativeStore.atomic(["revision": 3], to: orphan.appendingPathExtension("backup"))
        do { _ = try store.load("orphan"); fatalError("orphan backup treated as empty") } catch StoreError.invalid {}
        do { _ = try store.save("orphan", record: [:], expected: 0); fatalError("orphan backup overwritten") } catch StoreError.invalid {}
        try check(!FileManager.default.fileExists(atPath: orphan.path))
        let missingSettingsRoot = root.appendingPathComponent("missing-settings")
        try FileManager.default.createDirectory(at: missingSettingsRoot, withIntermediateDirectories: true)
        try NativeStore.atomic(["DataPath": target.path], to: missingSettingsRoot.appendingPathComponent("settings.json.backup"))
        do { _ = try NativeStore(root: missingSettingsRoot); fatalError("orphan settings backup ignored") } catch StoreError.invalid {}
        let invalidRoot = root.appendingPathComponent("invalid-settings")
        try FileManager.default.createDirectory(at: invalidRoot, withIntermediateDirectories: true)
        try Data("[]".utf8).write(to: invalidRoot.appendingPathComponent("settings.json"))
        do { _ = try NativeStore(root: invalidRoot); fatalError("non-object settings ignored") } catch StoreError.invalid {}
        let pages = root.appendingPathComponent("Web")
        try FileManager.default.createDirectory(at: pages,withIntermediateDirectories: true)
        try Data("offline".utf8).write(to: pages.appendingPathComponent("index.html"))
        try check(HTTPResource.resolve("GET / HTTP/1.1\r\nHost: 127.0.0.1:47983\r\n\r\n",root: pages).0 == 200)
        try check(HTTPResource.resolve("GET /%2e%2e/secret HTTP/1.1\r\nHost: 127.0.0.1:47983\r\n\r\n",root: pages).0 == 403)
        try check(HTTPResource.resolve("GET / HTTP/1.1\r\nHost: attacker.invalid\r\n\r\n",root: pages).0 == 400)
        try check(HTTPResource.resolve("POST / HTTP/1.1\r\nHost: 127.0.0.1:47983\r\n\r\n",root: pages).0 == 400)
        print("Native storage, revisions, backups, migration and HTTP parser checks passed")
    }
}
