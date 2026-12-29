#if !PLAYER_X
import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

// Only numbers from the signed app configuration can become store URLs.
// Store metadata and its view URLs never control navigation.
struct AppStoreRelease {
    enum Availability: Equatable {
        case current
        case newer(String)
        case incompatible(String)
        case unlisted
    }

    private struct Result: Decodable {
        let resultCount: Int
        let results: [Product]
        struct Product: Decodable {
            let trackId: Int64
            let bundleId, kind, version, minimumOsVersion: String
        }
    }

    private let bundleID: String
    private let id: Int64
    private let installed: [Int]
    let storeURL: URL

    static func storeID(_ value: String?) -> Int64? {
        guard let value, (1...18).contains(value.utf8.count),
              let number = Int64(value), number > 0, String(number) == value else { return nil }
        return number
    }

    static func destination(_ id: Int64) -> URL? {
        guard id > 0 else { return nil }
        return URL(string: "https://apps.apple.com/app/id\(id)")
    }

    // CFBundleShortVersionString is a marketing version, not CFBundleVersion.
    // Normalize omitted components so 2.10 > 2.9.9 and 2.10 == 2.10.0.
    static func components(_ raw: String) -> [Int]? {
        guard raw.utf8.count <= 32 else { return nil }
        let parts = raw.split(separator: ".", omittingEmptySubsequences: false)
        guard (1...3).contains(parts.count) else { return nil }
        var values = [0, 0, 0]
        for (index, part) in parts.enumerated() {
            guard part.utf8.allSatisfy({ (48...57).contains($0) }), let number = Int(part) else { return nil }
            values[index] = number
        }
        return values.contains(where: { $0 > 0 }) ? values : nil
    }

    // StoreKit supplies ISO 3166 alpha-3. Apple's lookup API takes alpha-2.
    // Use the explicit region, never the device language, GPS or a default store.
    static func country(_ storefront: String) -> String? {
        guard storefront.utf8.count == 3, storefront.utf8.allSatisfy({ (65...90).contains($0) }),
              let country = Locale(identifier: "en_" + storefront).region?.identifier,
              country.utf8.count == 2, country.utf8.allSatisfy({ (65...90).contains($0) }) else { return nil }
        return country
    }

    init?(expected: String, identifier: String?, storeID: String?, installedVersion: String?) {
        guard identifier == expected, let id = Self.storeID(storeID),
              let destination = Self.destination(id), let installedVersion,
              let version = Self.components(installedVersion) else { return nil }
        bundleID = expected
        self.id = id
        installed = version
        storeURL = destination
    }

    func availability(data: Data, system: OperatingSystemVersion) throws -> Availability {
        guard (1...524_288).contains(data.count) else { throw URLError(.badServerResponse) }
        let response = try JSONDecoder().decode(Result.self, from: data)
        if response.resultCount == 0 && response.results.isEmpty { return .unlisted }
        guard response.resultCount == 1, response.results.count == 1, let product = response.results.first,
              product.trackId == id, product.bundleId == bundleID, product.kind == "software",
              let version = Self.components(product.version),
              let minimum = Self.components(product.minimumOsVersion) else { throw URLError(.badServerResponse) }
        guard installed.lexicographicallyPrecedes(version) else { return .current }
        let device = [system.majorVersion, system.minorVersion, system.patchVersion]
        if device.lexicographicallyPrecedes(minimum) { return .incompatible(product.minimumOsVersion) }
        return .newer(product.version)
    }

    func lookup(storefront: String) async throws -> Availability {
        guard let country = Self.country(storefront),
              let url = URL(string: "https://itunes.apple.com/lookup?id=\(id)&country=\(country)") else {
            throw URLError(.unsupportedURL)
        }
        let config = URLSessionConfiguration.ephemeral
        config.requestCachePolicy = .reloadIgnoringLocalCacheData
        config.urlCache = nil
        config.urlCredentialStorage = nil
        config.httpCookieStorage = nil
        config.httpShouldSetCookies = false
        config.timeoutIntervalForRequest = 8
        config.timeoutIntervalForResource = 12
        let session = URLSession(configuration: config, delegate: StoreLookupDelegate(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        var request = URLRequest(url: url)
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        let (body, response) = try await session.data(for: request)
        try Task.checkCancellation()
        guard let http = response as? HTTPURLResponse, http.statusCode == 200,
              http.url == url else { throw URLError(.badServerResponse) }
        return try availability(data: body, system: ProcessInfo.processInfo.operatingSystemVersion)
    }
}

private final class StoreLookupDelegate: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

// Save only the release choice on this device. No account or storefront data.
struct StoreReminder: Codable {
    let version: String
    let until: Date?

    // Bound repeated cold starts as well as foreground transitions. Only the
    // next automatic check time goes in Caches. Manual requests bypass it.
    private static var cooldown: URL? {
        FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)
            .first?.appendingPathComponent("store-lookup-after.json")
    }

    static var waiting: Bool {
        guard let cooldown, let data = try? Data(contentsOf: cooldown),
              let date = try? JSONDecoder().decode(Date.self, from: data) else { return false }
        return (0...21_600).contains(date.timeIntervalSinceNow)
    }

    static func delayAutomaticCheck(_ seconds: TimeInterval) {
        guard let cooldown, let data = try? JSONEncoder().encode(Date().addingTimeInterval(seconds)) else { return }
        try? data.write(to: cooldown, options: .atomic)
    }

    private static var location: URL? {
        FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)
            .first?.appendingPathComponent("store-reminder.json")
    }

    static func muted(_ version: String) -> Bool {
        guard let location, let data = try? Data(contentsOf: location),
              let choice = try? JSONDecoder().decode(Self.self, from: data),
              choice.version == version else { return false }
        guard let until = choice.until else { return true }
        return (0...86_400).contains(until.timeIntervalSinceNow)
    }

    func save() {
        guard let location = Self.location, let data = try? JSONEncoder().encode(self) else { return }
        try? FileManager.default.createDirectory(at: location.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? data.write(to: location, options: .atomic)
    }
}
#endif
