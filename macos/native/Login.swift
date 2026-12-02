import Foundation
import Security

enum LoginVaultError: Error { case invalidSession, unavailable }
struct LoginVault {
    let enabled: Bool
    private var query: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: "org.shixu.mac.login",
         kSecAttrAccount as String: "session"]
    }
    static func validated(_ value: [String: Any]) throws -> [String: Any] {
        guard JSONSerialization.isValidJSONObject(value),
              try JSONSerialization.data(withJSONObject: value).count <= 65536,
              let url = value["url"] as? String,
              url.range(of: "^https://[a-z0-9]{20}\\.supabase\\.co$", options: .regularExpression) != nil,
              value["remember"] as? Bool == true,
              let session = value["session"] as? [String: Any],
              let access = session["access_token"] as? String, !access.isEmpty,
              let refresh = session["refresh_token"] as? String, !refresh.isEmpty,
              let expiryNumber = session["expires_at"] as? NSNumber, expiryNumber.doubleValue.isFinite, expiryNumber.doubleValue > 0,
              let user = session["user"] as? [String: Any],
              let id = user["id"] as? String, UUID(uuidString: id) != nil,
              let email = user["email"] as? String, email.utf8.count <= 1024 else { throw LoginVaultError.invalidSession }
        // Retain only fields required to restore/refresh authentication; never passwords or metadata.
        return ["url": url, "remember": true, "session": ["access_token": access, "refresh_token": refresh,
                "expires_at": expiryNumber.doubleValue, "user": ["id": id, "email": email]]]
    }
    func load() throws -> [String: Any]? {
        guard enabled else { return nil }
        var request = query
        request[kSecReturnData as String] = true
        request[kSecMatchLimit as String] = kSecMatchLimitOne
        var result: CFTypeRef?
        let status = SecItemCopyMatching(request as CFDictionary, &result)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let data = result as? Data, data.count <= 65536,
              let object = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { throw LoginVaultError.unavailable }
        return try Self.validated(object)
    }
    func save(_ value: [String: Any]) throws {
        let clean = try Self.validated(value)
        guard enabled else { return }
        let attributes: [String: Any] = [kSecValueData as String: try JSONSerialization.data(withJSONObject: clean),
            kSecAttrAccessible as String: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly]
        let status = SecItemUpdate(query as CFDictionary, attributes as CFDictionary)
        if status == errSecItemNotFound {
            let added = query.merging(attributes) { _, new in new }
            guard SecItemAdd(added as CFDictionary, nil) == errSecSuccess else { throw LoginVaultError.unavailable }
        } else if status != errSecSuccess { throw LoginVaultError.unavailable }
    }
    func clear() throws {
        guard enabled else { return }
        let status = SecItemDelete(query as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw LoginVaultError.unavailable }
    }
}
