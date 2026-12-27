import Foundation
import CryptoKit
import Security
import ImageIO

enum ClientFailure: Error {
    case unavailable, invalidSession, unauthorised, misconfigured, invalidCallback
}

enum EnvironmentConfig {
    private static let appHost = Bundle.main.object(forInfoDictionaryKey: "AppHost") as? String ?? ""
    private static let issuerHost = Bundle.main.object(forInfoDictionaryKey: "IssuerHost") as? String ?? ""
    static let origin = "https://" + appHost
    static let issuer = "https://" + issuerHost
    static let callback = origin + "/app/footvers/callback/ios"
    static var configured: Bool {
        appHost != issuerHost && [appHost, issuerHost].allSatisfy {
            !$0.hasSuffix(".invalid") && $0.range(of: #"^[a-z0-9][a-z0-9.-]*\.[a-z]+$"#, options: .regularExpression) != nil
        }
    }
}

private final class NoRedirect: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

struct Registration: Decodable {
    let client_id, club_id, club_name, issuer_origin, redirect_uri: String
    let public_organizations: [String]
}

struct PublicFeed: Decodable {
    struct Item: Decodable, Identifiable {
        let owner, kind, id, title: String
        let image, summary: String?
        var key: String { "\(owner):\(kind):\(id)" }
    }
    struct Mix: Decodable {
        struct Rules: Decodable { let club_share, stories, photos, events: Int }
        let scopes: [String: Rules]
    }
    let items: [Item]
    let partial: Bool
    let mix: Mix?

    func editorial(ownedBy organizations: Set<String>) -> [Item] {
        items.filter { item in
            guard organizations.contains(item.owner), let rules = mix?.scopes[item.owner],
                  rules.club_share > 0 else { return false }
            switch item.kind {
            case "story", "announcement": return rules.stories > 0
            case "event": return rules.events > 0
            case "photo": return rules.photos > 0
            default: return false
            }
        }
    }
}

struct Post: Decodable, Identifiable {
    struct Author: Decodable { let display_name: String; let member_id: UUID? }
    struct Video: Decodable { let id: UUID; let state: String }
    let id: UUID
    let body, state: String
    let is_story: Bool?
    let own: Bool
    let author: Author
    let images: [Int]
    let video: Video?
    var liked: Bool
    var likes_count: Int
    var cover: String? {
        let base = API.social + "/posts/" + id.uuidString
        if let slot = images.first, (1...4).contains(slot) { return base + "/images/\(slot)" }
        if let video, video.state == "ready" { return base + "/video/\(video.id)/thumbnail" }
        return nil
    }
}
struct SocialFeed: Decodable { let items: [Post]; let next_offset: Int? }
struct RelationshipChange: Decodable { let updated: Bool }
struct Like: Decodable { let liked: Bool; let likes_count: Int }
struct Login: Decodable { let token: String }
struct PhoneChallenge: Decodable { let phone: String }
struct Logout: Decodable { let revoked: Bool }

enum API {
    static let auth = "/api/mobile/footvers"
    static let social = "/api/mobile/fan-community/social"
    private static let session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.timeoutIntervalForRequest = 15
        config.timeoutIntervalForResource = 30
        return URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
    }()

    static func registration() async throws -> Registration {
        let info: Registration = try await request(auth + "/clients/ios")
        guard info.client_id == "ios", !info.club_name.isEmpty, !info.public_organizations.isEmpty,
              info.public_organizations.allSatisfy({ !$0.isEmpty }),
              info.club_id.range(of: #"^[a-z][a-z0-9_]{1,63}$"#, options: .regularExpression) != nil,
              info.redirect_uri == EnvironmentConfig.callback,
              info.issuer_origin == EnvironmentConfig.issuer else { throw ClientFailure.misconfigured }
        return info
    }

    static func request<T: Decodable>(_ path: String, _ method: String = "GET",
                                      token: String? = nil, body: [String: Any]? = nil) async throws -> T {
        let data = try await fetch(path: path, method: method, token: token, body: body, image: false)
        return try JSONDecoder().decode(T.self, from: data)
    }

    static func cover(_ path: String, token: String?) async throws -> CGImage {
        let data = try await fetch(path: path, method: "GET", token: token, body: nil, image: true)
        guard let source = CGImageSourceCreateWithData(data as CFData, nil),
              let image = CGImageSourceCreateThumbnailAtIndex(source, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceCreateThumbnailWithTransform: true,
                kCGImageSourceThumbnailMaxPixelSize: 1360
              ] as CFDictionary) else { throw ClientFailure.unavailable }
        return image
    }

    private static func fetch(path: String, method: String, token: String?,
                              body: [String: Any]?, image: Bool) async throws -> Data {
        guard EnvironmentConfig.configured else { throw ClientFailure.misconfigured }
        // Public projections can include external image URLs. Never contact an arbitrary host.
        let absolute = path.hasPrefix("/") ? EnvironmentConfig.origin + path : path
        guard absolute.hasPrefix(EnvironmentConfig.origin + "/"), let url = URL(string: absolute),
              url.user == nil, url.password == nil, url.fragment == nil, url.port == nil,
              "https://" + (url.host ?? "") == EnvironmentConfig.origin,
              token == nil || url.path.hasPrefix("/api/mobile/") else { throw ClientFailure.unavailable }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData)
        request.httpMethod = method
        request.setValue(image ? "image/jpeg, image/png, image/webp" : "application/json", forHTTPHeaderField: "Accept")
        if let token { request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization") }
        if let body {
            request.httpBody = try JSONSerialization.data(withJSONObject: body)
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        }
        let (bytes, result) = try await session.bytes(for: request)
        guard let response = result as? HTTPURLResponse else { throw ClientFailure.unavailable }
        if response.statusCode == 401, token != nil { throw ClientFailure.invalidSession }
        if response.statusCode == 403 { throw ClientFailure.unauthorised }
        let types = image ? (token == nil ? ["image/jpeg", "image/png", "image/webp"] : ["image/jpeg"]) : ["application/json"]
        let limit: Int64 = image && token != nil ? 1_048_576 : 5_242_880
        guard response.statusCode == 200, types.contains(response.mimeType ?? ""),
              response.expectedContentLength <= limit else { throw ClientFailure.unavailable }
        var data = Data()
        for try await byte in bytes {
            guard data.count < limit else { throw ClientFailure.unavailable }
            data.append(byte)
        }
        return data
    }
}

// Both the bearer and the short-lived login verifier are device-only Keychain items.
// The browser receives a challenge and state. It never sees the verifier or a fan bearer.
enum Vault {
    private static func query(_ name: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword,
         kSecAttrService as String: "cy.lefteria.footvers." + EnvironmentConfig.origin + "|" + EnvironmentConfig.issuer,
         kSecAttrAccount as String: name]
    }
    static func remove(_ name: String) throws {
        let status = SecItemDelete(query(name) as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw ClientFailure.unavailable }
    }
    static func put<T: Encodable>(_ value: T, _ name: String) throws {
        var item = query(name)
        item[kSecValueData as String] = try JSONEncoder().encode(value)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        try remove(name)
        guard SecItemAdd(item as CFDictionary, nil) == errSecSuccess else { throw ClientFailure.unavailable }
    }
    static func get<T: Decodable>(_ name: String) throws -> T? {
        var item = query(name)
        item[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(item as CFDictionary, &result)
        if status == errSecItemNotFound { return nil }
        guard status == errSecSuccess, let data = result as? Data else { throw ClientFailure.unavailable }
        return try JSONDecoder().decode(T.self, from: data)
    }
}

struct PendingLogin: Codable {
    let state, verifier, club: String
    let created: Date
    private static func encoded(_ bytes: Data) -> String {
        bytes.base64EncodedString().replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "")
    }
    private static func random() throws -> String {
        var bytes = [UInt8](repeating: 0, count: 32)
        guard SecRandomCopyBytes(kSecRandomDefault, 32, &bytes) == errSecSuccess else { throw ClientFailure.unavailable }
        return encoded(Data(bytes))
    }
    static func begin(_ info: Registration) throws -> URL {
        let pending = try PendingLogin(state: random(), verifier: random(), club: info.club_id, created: Date())
        let challenge = encoded(Data(SHA256.hash(data: Data(pending.verifier.utf8))))
        var url = URLComponents(string: info.issuer_origin + "/app/footvers/authorize")
        url?.queryItems = [
            URLQueryItem(name: "client_id", value: "ios"), URLQueryItem(name: "club_id", value: pending.club),
            URLQueryItem(name: "state", value: pending.state), URLQueryItem(name: "code_challenge", value: challenge)
        ]
        guard let target = url?.url else { throw ClientFailure.misconfigured }
        try Vault.put(pending, "pending")
        return target
    }

    static func consume(_ url: URL) throws -> [String: String] {
        let parts = url.absoluteString.components(separatedBy: "#")
        guard EnvironmentConfig.configured, parts.count == 2, parts[0] == EnvironmentConfig.callback,
              let pending: PendingLogin = try Vault.get("pending"),
              (0...300).contains(Date().timeIntervalSince(pending.created)) else { throw ClientFailure.invalidCallback }
        let fields = parts[1].components(separatedBy: "&")
        guard fields.count == 2, fields.contains("state=" + pending.state),
              let code = fields.first(where: { $0.range(of: #"^code=[A-Za-z0-9_-]{43}$"#, options: .regularExpression) != nil })
        else { throw ClientFailure.invalidCallback }
        try Vault.remove("pending")
        return ["client_id": "ios", "club_id": pending.club, "state": pending.state,
                "code": String(code.dropFirst(5)), "code_verifier": pending.verifier]
    }
}
