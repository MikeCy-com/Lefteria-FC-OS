import Foundation
import Security
import CryptoKit

enum Vault {
    private static let key: [String:Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrAccount as String: "member",
        kSecAttrService as String: (Bundle.main.bundleIdentifier ?? "") + "|" + Client.club + "|" + Client.playerx
    ]
    static func clear() { SecItemDelete(key as CFDictionary) }
    static func store(_ token: String) throws {
        clear()
        var item = key
        item[kSecValueData as String] = Data(token.utf8)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        guard SecItemAdd(item as CFDictionary, nil) == errSecSuccess else { throw ApiError.transport }
    }
    static func read() -> String? {
        var query = key
        query[kSecReturnData as String] = true
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess,
              let data = item as? Data else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

struct Handoff {
    private static func encoded(_ bytes: Data) -> String {
        bytes.base64EncodedString().replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "")
    }
    private static func random() throws -> String {
        var bytes = [UInt8](repeating: 0, count: 32)
        guard SecRandomCopyBytes(kSecRandomDefault, 32, &bytes) == errSecSuccess else { throw ApiError.transport }
        return encoded(Data(bytes))
    }
    static func valid(_ field: String) -> Bool {
        field.utf8.count == 43 && field.range(of: "^[A-Za-z0-9_-]{43}$", options: .regularExpression) != nil
    }
    let state: String
    private let verifier: String
    private let created = ContinuousClock.now
    init() throws {
        state = try Self.random()
        verifier = try Self.random()
    }
    var request: String {
        let hash = Self.encoded(Data(SHA256.hash(data: Data(verifier.utf8))))
        return Client.authorize + "?client=ios&state=" + state + "&challenge=" + hash
    }
    func exchange(_ url: URL) throws -> Payload {
        let prefix = Client.callback + "?code="
        let raw = url.absoluteString
        let code = String(raw.dropFirst(prefix.count).prefix(43))
        guard Self.valid(code), raw == prefix + code + "&state=" + state,
              created.duration(to: .now) <= .seconds(300) else { throw ApiError.expired }
        return ["client":"ios","code":code,"state":state,"verifier":verifier]
    }
}

struct Consent {
    let state: String
    let challenge: String
    private let created = ContinuousClock.now
    init(_ url: URL) throws {
        let raw = url.absoluteString
        let prefix = Client.authorize + "?client=ios&state="
        let value = String(raw.dropFirst(prefix.count).prefix(43))
        let proof = String(raw.suffix(43))
        guard Handoff.valid(value), Handoff.valid(proof), raw == prefix + value + "&challenge=" + proof
        else { throw ApiError.denied }
        state = value
        challenge = proof
    }
    func approve() throws -> Payload {
        guard created.duration(to: .now) <= .seconds(300) else { throw ApiError.expired }
        return ["client":"ios","state":state,"challenge":challenge,"consent":true]
    }
    func destination(_ grant: Record) throws -> String {
        guard grant["redirect_uri"] == Client.callback, grant["state"] == state, Handoff.valid(grant["code"])
        else { throw ApiError.denied }
        return Client.callback + "?code=" + grant["code"] + "&state=" + state
    }
}
