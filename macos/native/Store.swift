import Foundation
import Darwin
import CryptoKit

enum StoreError: Error, CustomStringConvertible {
    case invalid, conflict, occupied
    var description: String {
        switch self {
        case .invalid: return "本机文件无效、备份缺失或文件超过20MB，请保留原文件以便恢复。"
        case .conflict: return "其他窗口已修改数据，请重新操作。"
        case .occupied: return "目标目录已有内容，请选择新的空目录。"
        }
    }
}
final class NativeStore {
    let root: URL
    var data: URL
    init(root: URL) throws {
        self.root = root
        try FileManager.default.createDirectory(at: root, withIntermediateDirectories: true)
        let settings = try Self.read(root.appendingPathComponent("settings.json")) as? [String: Any] ?? [:]
        data = (settings["DataPath"] as? String).flatMap { $0.isEmpty ? nil : URL(fileURLWithPath: $0) } ?? root.appendingPathComponent("Data")
        try FileManager.default.createDirectory(at: data, withIntermediateDirectories: true)
    }
    static func read(_ url: URL) throws -> Any? {
        guard FileManager.default.fileExists(atPath: url.path) else {
            guard !FileManager.default.fileExists(atPath: url.appendingPathExtension("backup").path) else { throw StoreError.invalid }
            return nil
        }
        let bytes = try Data(contentsOf: url)
        guard bytes.count <= 20 * 1024 * 1024 else { throw StoreError.invalid }
        let value = try JSONSerialization.jsonObject(with: bytes)
        guard value is [String: Any] else { throw StoreError.invalid }
        return value
    }
    static func atomic(_ object: Any, to url: URL) throws {
        let bytes = try JSONSerialization.data(withJSONObject: object, options: [.sortedKeys, .fragmentsAllowed])
        guard bytes.count <= 20 * 1024 * 1024 else { throw StoreError.invalid }
        let temporary = url.deletingLastPathComponent().appendingPathComponent(".pending-" + UUID().uuidString)
        defer { try? FileManager.default.removeItem(at: temporary) }
        try bytes.write(to: temporary)
        let fd = open(temporary.path, O_RDONLY); guard fd >= 0 else { throw StoreError.invalid }
        defer { close(fd) }; guard fsync(fd) == 0 else { throw StoreError.invalid }
        if FileManager.default.fileExists(atPath: url.path) {
            let old = try Data(contentsOf: url)
            _ = try JSONSerialization.jsonObject(with: old, options: [.fragmentsAllowed])
            try old.write(to: url.appendingPathExtension("backup"), options: .atomic)
        }
        guard rename(temporary.path, url.path) == 0 else { throw StoreError.invalid }
        let directory = open(url.deletingLastPathComponent().path, O_RDONLY)
        if directory >= 0 { _ = fsync(directory); close(directory) }
    }
    func locked<T>(_ body: () throws -> T) throws -> T {
        let fd = open(data.appendingPathComponent(".lock").path, O_CREAT | O_RDWR, 0o600)
        guard fd >= 0 else { throw StoreError.invalid }; defer { close(fd) }
        guard flock(fd, LOCK_EX) == 0 else { throw StoreError.invalid }; defer { flock(fd, LOCK_UN) }
        return try body()
    }
    func path(_ key: String) throws -> URL {
        guard !key.isEmpty, key.utf8.count <= 4096 else { throw StoreError.invalid }
        // Hash account keys to prevent traversal and bound filename length.
        let name = SHA256.hash(data: Data(key.utf8)).map { String(format: "%02x", $0) }.joined()
        guard name.count <= 220 else { throw StoreError.invalid }
        return data.appendingPathComponent(name + ".json")
    }
    func load(_ key: String) throws -> Any? { try locked { try Self.read(path(key)) } }
    func save(_ key: String, record: [String: Any], expected: Int) throws -> [String: Any] {
        try locked {
            let url = try path(key)
            let current = try Self.read(url) as? [String: Any]
            if let existing = current { guard let revision = existing["revision"] as? Int, revision > 0 else { throw StoreError.invalid } }
            guard (current?["revision"] as? Int ?? 0) == expected else { throw StoreError.conflict }
            guard expected >= 0, expected < Int.max else { throw StoreError.invalid }
            var next = record; next["revision"] = expected + 1
            try Self.atomic(next, to: url); return next
        }
    }
    func settings() throws -> [String: Any] { try Self.read(root.appendingPathComponent("settings.json")) as? [String: Any] ?? [:] }
    func saveSettings(_ value: [String: Any]) throws -> [String: Any] {
        var next = value
        let old = try settings()
        next["DataPath"] = old["DataPath"] ?? ""
        try Self.atomic(next, to: root.appendingPathComponent("settings.json")); return next
    }
    func migrate(to destination: URL) throws -> [String: Any] {
        if destination.standardizedFileURL == data.standardizedFileURL { return try settings() }
        return try locked {
            let fm = FileManager.default
            try fm.createDirectory(at: destination, withIntermediateDirectories: true)
            guard try fm.contentsOfDirectory(atPath: destination.path).isEmpty else { throw StoreError.occupied }
            // Keep source intact. Settings only switch after every copied byte is verified.
            for item in try fm.contentsOfDirectory(at: data, includingPropertiesForKeys: nil) where item.lastPathComponent != ".lock" {
                let target = destination.appendingPathComponent(item.lastPathComponent)
                try fm.copyItem(at: item, to: target)
                guard try Data(contentsOf: item) == Data(contentsOf: target) else { throw StoreError.invalid }
            }
            var next = try settings(); next["DataPath"] = destination.path
            try Self.atomic(next, to: root.appendingPathComponent("settings.json"))
            data = destination; return next
        }
    }
}
