import Foundation
import CryptoKit
import Security
import ImageIO

enum ClientFailure: Error {
    case unavailable, invalidSession, unauthorised, misconfigured, invalidCallback, conflict, limited, invalidInput
}

enum EnvironmentConfig {
    private static let appHost = Bundle.main.object(forInfoDictionaryKey: "AppHost") as? String ?? ""
    private static let issuerHost = Bundle.main.object(forInfoDictionaryKey: "IssuerHost") as? String ?? ""
    static let clubID = "lefteria_fc"
    static let editorialSources: Set<String> = [clubID, "lefteria_fc_academy"]
    static let origin = "https://" + appHost
    static let issuer = "https://" + issuerHost
    static let callback = origin + "/app/footvers/callback/ios"
    static let configured = appHost != issuerHost && [appHost, issuerHost].allSatisfy { host in
        // The registry limits each complete HTTPS origin to 256 bytes.
        host.utf8.count <= 248 && !host.hasSuffix(".invalid") &&
            host.range(of: #"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{1,63}\z"#,
                       options: .regularExpression) != nil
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
    private struct Response: Decodable {
        let client_id, club_id, club_name, issuer_origin, redirect_uri: String
        let public_organizations: [String]
    }

    let clubID, clubName: String
    let publicOrganizations: Set<String>

    init(from decoder: Decoder) throws {
        let info = try Response(from: decoder)
        let name = info.club_name.trimmingCharacters(in: .whitespacesAndNewlines)
        let sources = Set(info.public_organizations)
        guard EnvironmentConfig.configured, info.client_id == "ios",
              info.club_id == EnvironmentConfig.clubID, !name.isEmpty,
              info.redirect_uri == EnvironmentConfig.callback, info.issuer_origin == EnvironmentConfig.issuer,
              sources.count == info.public_organizations.count, sources.contains(info.club_id),
              sources.isSubset(of: EnvironmentConfig.editorialSources) else { throw ClientFailure.misconfigured }
        clubID = info.club_id
        clubName = name
        publicOrganizations = sources
    }
}

struct PublicFeed: Decodable {
    struct Item: Decodable, Identifiable {
        let owner, kind, id, title: String
        let image, summary: String?
        var key: String { "\(owner):\(kind):\(id)" }
    }
    struct Mix: Decodable {
        struct Rules: Decodable {
            let club_share, stories, photos, events: Int
            var valid: Bool { [club_share, stories, photos, events].allSatisfy { (0...10).contains($0) } }

            func permits(_ kind: String) -> Bool {
                guard club_share > 0 else { return false }
                switch kind {
                case "story", "announcement": return stories > 0
                case "event": return events > 0
                case "photo": return photos > 0
                default: return false
                }
            }
        }
        let scopes: [String: Rules]
    }
    let club_id, issuer_origin, app_origin: String
    let public_organizations: [String]
    let items: [Item]
    let partial: Bool
    let mix: Mix

    func editorial(for client: Registration) throws -> [Item] {
        let sources = client.publicOrganizations
        guard club_id == client.clubID, issuer_origin == EnvironmentConfig.issuer,
              app_origin == EnvironmentConfig.origin, sources.count == public_organizations.count,
              Set(public_organizations) == sources, Set(mix.scopes.keys) == sources,
              mix.scopes.values.allSatisfy({ $0.valid }),
              items.allSatisfy({ mix.scopes[$0.owner]?.permits($0.kind) == true })
        else { throw ClientFailure.misconfigured }
        return items
    }
}

extension Post {
    var cover: String? {
        let base = API.social + "/posts/" + id.uuidString
        if let slot = images.first, (1...4).contains(slot) { return base + "/images/\(slot)" }
        if let video, video.state == "ready" { return base + "/video/\(video.id)/thumbnail" }
        return nil
    }
}
struct RelationshipChange: Decodable { let updated: Bool }
struct Like: Decodable { let liked: Bool; let likes_count: Int }
struct Login: Decodable { let token: String }
struct PhoneChallenge: Decodable { let phone: String }
struct Logout: Decodable { let revoked: Bool }
struct AlertChoices: Decodable {
    let subscribed, messages, meetups: Bool
    let revision: UUID
    private let enabled: Bool
    private let publicKey: String?
    // A server advertising a browser key cannot accept an APNs subscription.
    var available: Bool { enabled && publicKey == nil }
    private enum CodingKeys: String, CodingKey {
        case subscribed, messages, meetups, revision
        case enabled = "available", publicKey = "public_key"
    }
}

enum PostReportReason: String, CaseIterable {
    case childSafety = "child_safety"
    case violence, harassment, hate, sexual, spam

    var title: String {
        switch self {
        case .childSafety: return "Κίνδυνος για παιδί"
        case .violence: return "Βία ή απειλές"
        case .harassment: return "Παρενόχληση ή εκφοβισμός"
        case .hate: return "Ρητορική μίσους"
        case .sexual: return "Σεξουαλικό περιεχόμενο"
        case .spam: return "Ανεπιθύμητο ή παραπλανητικό περιεχόμενο"
        }
    }
}

private struct ReportReceipt: Decodable { let accepted: Bool }

struct FeatureSettings: Decodable {
    let registration, posts, stories, messages: Bool
    let ads: Bool?
}

enum API {
    static let profile = "/api/mobile/fan-community/profile"
    static let network = "/api/mobile/fan-community/network"
    static func settings() async throws -> FeatureSettings {
        try await request(auth + "/settings")
    }
    static let auth = "/api/mobile/footvers"
    static let social = "/api/mobile/fan-community/social"
    private static let session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.timeoutIntervalForRequest = 15
        config.timeoutIntervalForResource = 120
        return URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
    }()

    static func registration() async throws -> Registration {
        try await request(auth + "/clients/ios")
    }

    static func alertChoices(token: String) async throws -> AlertChoices {
        let choices: AlertChoices = try await request(auth + "/alerts", token: token)
        guard choices.subscribed == (choices.messages || choices.meetups) else { throw ClientFailure.unavailable }
        return choices
    }

    static func saveAlerts(token: String, device: Data, revision: UUID,
                           messages: Bool, meetups: Bool) async throws -> AlertChoices {
        guard (16...128).contains(device.count), messages || meetups else { throw ClientFailure.invalidInput }
        #if FOOTVERS_APNS_SANDBOX
        let prefix = "ios-sandbox:"
        #else
        let prefix = "ios:"
        #endif
        let endpoint = prefix + device.map { String(format: "%02x", $0) }.joined()
        let result: AlertChoices = try await request(auth + "/alerts", "PUT", token: token,
            body: ["endpoint": endpoint, "revision": revision.uuidString, "messages": messages, "meetups": meetups])
        guard result.subscribed, result.messages == messages, result.meetups == meetups,
              result.revision != revision else { throw ClientFailure.unavailable }
        return result
    }

    static func removeAlerts(token: String) async throws -> AlertChoices {
        let result: AlertChoices = try await request(auth + "/alerts", "DELETE", token: token)
        guard !result.subscribed, !result.meetups, !result.messages else { throw ClientFailure.unavailable }
        return result
    }

    static func request<T: Decodable>(_ path: String, _ method: String = "GET",
                                      token: String? = nil, body: [String: Any]? = nil) async throws -> T {
        let data = try await fetch(path: path, method: method, token: token, body: body, image: false)
        return try JSONDecoder().decode(T.self, from: data)
    }

    static func report(_ post: Post, reason: PostReportReason, token: String) async throws {
        guard post.reportable, !token.isEmpty else { throw ClientFailure.invalidInput }
        let receipt: ReportReceipt = try await request(social + "/posts/\(post.id)/reports", "POST",
            token: token, body: ["expected_version": post.revision, "reason": reason.rawValue])
        guard receipt.accepted else { throw ClientFailure.unavailable }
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

    static func playback(_ path: String, token: String) async throws -> Data {
        guard path.hasPrefix(social + "/posts/"), path.hasSuffix("/content") else { throw ClientFailure.invalidInput }
        let data = try await fetch(path: path, method: "GET", token: token, body: nil, image: false, movie: true)
        guard data.count >= 12, data[4..<8] == Data("ftyp".utf8) else { throw ClientFailure.unavailable }
        return data
    }

    static func attach(_ selected: Upload, to post: Post, token: String) async throws -> Post {
        guard post.own && post.state == "draft" && post.audience == "private" &&
                post.images.isEmpty && post.video == nil else { throw ClientFailure.conflict }
        let data: Data
        let path = social + "/posts/\(post.id)"
        if selected.isMovie {
            let video: VideoPermission = try await request(social + "/capabilities", token: token)
            guard video.enabled else { throw ClientFailure.unauthorised }
            data = try await fetch(path: path + "/video/\(selected.id)?version=\(post.revision)",
                                   method: "PUT", token: token, body: nil, image: false,
                                   upload: (selected.bytes, selected.mime))
        } else {
            data = try await photo(selected, path: path + "/images/1?version=\(post.revision)", token: token)
        }
        let saved = try JSONDecoder().decode(Post.self, from: data)
        guard saved.id == post.id, saved.own, saved.is_story == post.is_story, saved.audience == "private",
              (selected.isMovie ? saved.video?.id == selected.id : saved.images.contains(1))
        else { throw ClientFailure.unavailable }
        return saved
    }

    static func changeCover(_ selection: Upload?, profile: Owner, token: String) async throws -> Owner {
        let path = API.profile + "/cover?version=\(profile.revision)"
        if let selection {
            guard profile.can_use_cover else { throw ClientFailure.unauthorised }
            let data = try await photo(selection, path: path, token: token)
            return try JSONDecoder().decode(Owner.self, from: data)
        }
        guard profile.has_cover else { throw ClientFailure.conflict }
        return try await request(path, "DELETE", token: token)
    }

    private static func photo(_ selected: Upload, path: String, token: String) async throws -> Data {
        guard selected.mime == "image/jpeg" else { throw ClientFailure.invalidInput }
        let boundary = "FootVers-\(UUID().uuidString)"
        var encoded = Data("--\(boundary)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"photo.jpg\"\r\nContent-Type: image/jpeg\r\n\r\n".utf8)
        encoded.append(selected.bytes)
        encoded.append(Data("\r\n--\(boundary)--\r\n".utf8))
        return try await fetch(path: path, method: "POST", token: token, body: nil, image: false,
                               upload: (encoded, "multipart/form-data; boundary=" + boundary))
    }

    private static func fetch(path: String, method: String, token: String?,
                              body: [String: Any]?, image: Bool, movie: Bool = false,
                              upload: (Data, String)? = nil) async throws -> Data {
        let response = try await transfer(path: path, method: method, token: token, body: body,
                                          image: image, movie: movie, upload: upload)
        return response.data
    }

    // Private World reads and lease grants need the response clock as well as the body.
    // Reuse the same origin allowlist, bearer, byte limits and redirect rejection.
    static func worldResponse(_ route: WorldRoute, token: String, body: [String: Any]? = nil)
        async throws -> (data: Data, date: String?) {
        guard !token.isEmpty, route == .scans || (route == .read) == (body == nil) else { throw ClientFailure.invalidInput }
        return try await transfer(path: auth + "/world" + route.rawValue, method: body == nil ? "GET" : "POST",
                                  token: token, body: body, image: false, movie: false, upload: nil)
    }

    // Use this response's own Date header to bound a paid profile on the device.
    // Member IDs are the public directory references. Only self can write.
    static func profilePageResponse(member: UUID?, token: String, edit: [String: Any]?)
        async throws -> (data: Data, date: String?) {
        guard !token.isEmpty, member == nil || edit == nil else { throw ClientFailure.invalidInput }
        let query = member.map { "?member_id=\($0.uuidString.lowercased())" } ?? ""
        return try await transfer(path: auth + "/profile-page" + query, method: edit == nil ? "GET" : "PUT",
                                  token: token, body: edit, image: false, movie: false, upload: nil)
    }

    static func subscriptionOrders(token: String, change: SubscriptionOrderChange? = nil)
        async throws -> (data: Data, date: String?) {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        return try await transfer(path: auth + "/subscription-orders", method: change == nil ? "GET" : "PUT",
                                  token: token, body: change?.body, image: false, movie: false, upload: nil)
    }

    static func subscriptionPlans(token: String, change: [String: Any]? = nil) async throws -> SubscriptionCatalog {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        let result: SubscriptionCatalog = try await request(auth + "/subscription-plans",
            change == nil ? "GET" : "PUT", token: token, body: change)
        guard result.valid else { throw ClientFailure.unavailable }
        return result
    }

    static func removeComment(post: UUID, comment: UUID, token: String) async throws {
        guard !token.isEmpty else { throw ClientFailure.invalidSession }
        _ = try await transfer(path: social + "/posts/\(post)/comments/\(comment)", method: "DELETE",
                               token: token, body: nil, image: false, movie: false, upload: nil,
                               expectNoContent: true)
    }

    private static func transfer(path: String, method: String, token: String?, body: [String: Any]?,
                                 image: Bool, movie: Bool, upload: (Data, String)?, expectNoContent: Bool = false)
        async throws -> (data: Data, date: String?) {
        guard EnvironmentConfig.configured else { throw ClientFailure.misconfigured }
        // Public projections can include external image URLs. Never contact an arbitrary host.
        let absolute = path.hasPrefix("/") ? EnvironmentConfig.origin + path : path
        guard absolute.hasPrefix(EnvironmentConfig.origin + "/"), let url = URL(string: absolute),
              url.user == nil, url.password == nil, url.fragment == nil, url.port == nil,
              "https://" + (url.host ?? "") == EnvironmentConfig.origin,
              token == nil || url.path.hasPrefix("/api/mobile/") else { throw ClientFailure.unavailable }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData)
        request.httpMethod = method
        if path.hasPrefix(auth + "/world") || path == auth + "/alerts" ||
            path.hasPrefix(auth + "/profile-page") || path == auth + "/pages" ||
            path == auth + "/subscription-plans" || path == auth + "/subscription-orders" {
            request.setValue("no-store, no-cache", forHTTPHeaderField: "Cache-Control")
            request.timeoutInterval = path == auth + "/world/scans" && method == "POST" ? 45 : 10
        }
        let media = image ? "image/jpeg, image/png, image/webp" : "application/json"
        request.setValue(movie ? "video/mp4" : media, forHTTPHeaderField: "Accept")
        if let upload {
            request.httpBody = upload.0
            request.setValue(upload.1, forHTTPHeaderField: "Content-Type")
        }
        if let token { request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization") }
        if let body {
            let options: JSONSerialization.WritingOptions = path == auth + "/world/scans" ? .withoutEscapingSlashes : []
            request.httpBody = try JSONSerialization.data(withJSONObject: body, options: options)
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        }
        let (bytes, result) = try await session.bytes(for: request)
        guard let response = result as? HTTPURLResponse else { throw ClientFailure.unavailable }
        if response.statusCode == 401, token != nil { throw ClientFailure.invalidSession }
        if response.statusCode == 403 { throw ClientFailure.unauthorised }
        if response.statusCode == 404 && path.hasPrefix(auth + "/profile-page?member_id=") {
            throw ClientFailure.unauthorised
        }
        if response.statusCode == 404 && path.hasPrefix(network + "/members/") && path.contains("/messages") {
            throw ClientFailure.unauthorised
        }
        if response.statusCode == 404 && path.hasPrefix(social + "/activity/thread") { throw ClientFailure.conflict }
        if response.statusCode == 404 && path.hasPrefix(social + "/posts/") && path.contains("/comments") {
            throw ClientFailure.unauthorised
        }
        if response.statusCode == 404 && path.hasPrefix(social + "/posts/") &&
            (path.hasSuffix("/reports") || path.hasSuffix("/save") || path.hasSuffix("/repost")) {
            throw ClientFailure.conflict
        }
        if response.statusCode == 409 { throw ClientFailure.conflict }
        if response.statusCode == 429 { throw ClientFailure.limited }
        if [400, 413, 422].contains(response.statusCode) { throw ClientFailure.invalidInput }
        if expectNoContent {
            guard method == "DELETE", response.statusCode == 204 else { throw ClientFailure.unavailable }
            return (Data(), nil)
        }
        let types = movie ? ["video/mp4"] : image ? (token == nil ? ["image/jpeg", "image/png", "image/webp"] : ["image/jpeg"]) : ["application/json"]
        let limit: Int64 = path == auth + "/subscription-plans" || path == auth + "/subscription-orders" ? 32_768 :
            movie ? 26_214_400 : image && token != nil ? 1_048_576 : 5_242_880
        let accepted = response.statusCode == 200 || (upload != nil && method == "PUT" && response.statusCode == 202)
        guard accepted, types.contains(response.mimeType ?? ""),
              response.expectedContentLength <= limit else { throw ClientFailure.unavailable }
        var data = Data()
        for try await byte in bytes {
            guard data.count < limit else { throw ClientFailure.unavailable }
            data.append(byte)
        }
        return (data, response.value(forHTTPHeaderField: "Date"))
    }
}

// Both the bearer and the short-lived login verifier are device-only Keychain items.
// The browser receives a challenge and state. It never sees the verifier or a fan bearer.
enum Vault {
    // Both accounts start fresh. Never query or remove the former unbound service.
    private static let service = ["cy.lefteria.footvers.v2", EnvironmentConfig.clubID,
                                  EnvironmentConfig.origin, EnvironmentConfig.issuer].joined(separator: "|")
    private static func query(_ name: String) throws -> [String: Any] {
        guard EnvironmentConfig.configured else { throw ClientFailure.misconfigured }
        return [kSecClass as String: kSecClassGenericPassword,
                kSecAttrService as String: service,
                kSecAttrAccount as String: name]
    }
    static func remove(_ name: String) throws {
        let status = SecItemDelete(try query(name) as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw ClientFailure.unavailable }
    }
    static func put<T: Encodable>(_ value: T, _ name: String) throws {
        var item = try query(name)
        item[kSecValueData as String] = try JSONEncoder().encode(value)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        try remove(name)
        guard SecItemAdd(item as CFDictionary, nil) == errSecSuccess else { throw ClientFailure.unavailable }
    }
    static func get<T: Decodable>(_ name: String) throws -> T? {
        var item = try query(name)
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
        let pending = try PendingLogin(state: random(), verifier: random(), club: info.clubID, created: Date())
        let challenge = encoded(Data(SHA256.hash(data: Data(pending.verifier.utf8))))
        var url = URLComponents(string: EnvironmentConfig.issuer + "/app/footvers/authorize")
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
              let pending: PendingLogin = try Vault.get("pending"), pending.club == EnvironmentConfig.clubID,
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
