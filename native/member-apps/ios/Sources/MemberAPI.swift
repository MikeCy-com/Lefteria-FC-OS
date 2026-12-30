import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif

enum Client {
    #if PLAYER_X
    static let school = true
    #else
    static let school = false
    #endif
    static let clubHost = Bundle.main.object(forInfoDictionaryKey: "ClubHost") as? String ?? ""
    static let playerxHost = Bundle.main.object(forInfoDictionaryKey: "PlayerXHost") as? String ?? ""
    static let club = "https://" + clubHost
    static let playerx = "https://" + playerxHost
    static let start = playerx + "/auth/start"
    static let callback = playerx + "/auth/callback"
    static let authorize = club + "/app/playerx/authorize"
    static var configured: Bool {
        clubHost != playerxHost && [clubHost, playerxHost].allSatisfy {
            !$0.hasSuffix(".invalid") && $0.range(of: #"^[a-z0-9][a-z0-9.-]+\.[a-z]+$"#, options: .regularExpression) != nil
        }
    }
}

enum ClassroomOwner: String, CaseIterable {
    case academy = "lefteria_fc_academy"
    case firstTeam = "lefteria_fc"
    var label: String { self == .academy ? "Ακαδημία" : "Πρώτη ομάδα" }
    var query: String { "?organization_id=" + rawValue }
    func allowsClassroom(_ role: String) -> Bool { Client.school && role == "player" }
    func allowsLesson(_ role: String) -> Bool {
        allowsClassroom(role) || self == .academy && (Client.school ? role == "fan" : role == "parent")
    }
}

typealias Payload = [String:Any]
struct Record {
    let values: Payload
    init(_ data: Payload) { values = data }
    subscript(key: String) -> String {
        if let number = values[key] as? NSNumber { return number.stringValue }
        return values[key] as? String ?? ""
    }
    func flag(_ key: String) -> Bool { values[key] as? Bool == true }
    func nested(_ key: String) -> Record? { (values[key] as? Payload).map(Record.init) }
    func rows(_ key: String) -> [Record] { (values[key] as? [Payload] ?? []).map(Record.init) }
    func options(_ key: String) -> [String] { values[key] as? [String] ?? [] }
}
enum ApiError: Error {
    case transport, invalid, denied, expired, throttled, changed, channelSignIn
    var explanation: String {
        switch self {
        case .invalid: return "Έλεγξε τα στοιχεία σου ή ζήτησε νέο κωδικό."
        case .channelSignIn: return "Συνδέσου ξανά για αυτή τη συνομιλία. Μπορείς να επιστρέψεις στις ομάδες σου."
        case .denied: return "Δεν έχεις πρόσβαση σε αυτή την επιλογή."
        case .expired: return "Η σύνδεσή σου έληξε."
        case .throttled: return "Περίμενε λίγο πριν δοκιμάσεις ξανά."
        case .changed: return "Τα δεδομένα άλλαξαν. Ανανέωσε τη σελίδα."
        case .transport: return "Η υπηρεσία δεν απάντησε. Έλεγξε τη σύνδεσή σου."
        }
    }
}

final class MemberAPI: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    static let mobile = "/api/mobile/auth/"
    static let hub = "/api/mobile/hub/"
    static let playerx = "/api/playerx/"
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) { completionHandler(nil) }
    func send(_ path: String, _ method: String, _ data: Payload?, _ token: String?) async throws -> Record {
        let bytes = try await request(path,method,data,token,"application/json")
        let root = try JSONSerialization.jsonObject(with:bytes)
        if method == "GET", path.hasPrefix("/api/mobile/polls?organization_id=") {
            guard let list = root as? [Payload] else { throw ApiError.transport }
            return Record(["polls":list])
        }
        guard let object = root as? Payload else { throw ApiError.transport }
        return Record(object)
    }
    #if PLAYER_X
    /// The home preview does not consume any notices or reminders.
    func schoolPreview(_ token: String) async throws -> Record {
        let bytes = try await request(Self.hub+"training-delivery","POST",["operation":"read"],token,"application/json",preview:true)
        guard let value = try JSONSerialization.jsonObject(with:bytes) as? Payload else { throw ApiError.transport }
        return Record(value)
    }
    #endif

    func receipt(_ path: String,_ token: String) async throws -> Data {
        guard !Client.school, path.hasPrefix("/api/mobile/finance/invoices/"), path.hasSuffix(".pdf"),
              UUID(uuidString:String(path.dropFirst("/api/mobile/finance/invoices/".count).dropLast(4))) != nil
        else { throw ApiError.denied }
        let bytes = try await request(path,"GET",nil,token,"application/pdf")
        guard bytes.count >= 500, bytes.starts(with:Data("%PDF-".utf8)) else { throw ApiError.transport }
        return bytes
    }
    private func request(_ path: String,_ method: String,_ data: Payload?,_ token: String?,_ media: String, preview: Bool = false) async throws -> Data {
        guard Client.configured, path.hasPrefix("/api/"), !path.contains(".."),
              let url = URL(string: Client.club + path), url.host == Client.clubHost, url.fragment == nil
        else { throw ApiError.transport }
        let configuration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.httpCookieStorage = nil
        configuration.urlCredentialStorage = nil
        configuration.timeoutIntervalForResource = 25
        let session = URLSession(configuration: configuration, delegate: self, delegateQueue: nil)
        defer { session.finishTasksAndInvalidate() }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
        request.httpMethod = method
        request.setValue(media,forHTTPHeaderField: "Accept")
        request.setValue("no-store",forHTTPHeaderField: "Cache-Control")
        if let token { request.setValue("Bearer " + token,forHTTPHeaderField: "Authorization") }
        if let data {
            request.httpBody = try JSONSerialization.data(withJSONObject: data)
            request.setValue("application/json",forHTTPHeaderField: "Content-Type")
            if !preview && path == Self.hub + "training-delivery" {
                request.setValue("3",forHTTPHeaderField: "X-Lefteria-Lesson-Notice")
                if data["operation"] as? String == "submit" {
                    request.setValue("1",forHTTPHeaderField: "X-Lefteria-Assessment-Feedback")
                }
            }
        }
        let (bytes, response) = try await session.data(for: request)
        guard let http = response as? HTTPURLResponse else { throw ApiError.transport }
        switch http.statusCode {
        case 200: break
        case 401: throw token == nil ? ApiError.invalid : ApiError.expired
        case 403:
            if path.hasPrefix("/api/mobile/private/") ||
                (path.hasPrefix("/api/mobile/chat/groups/") && path.contains("/messages?channel=players")),
               bytes.count <= 8192,
               let error = try? JSONSerialization.jsonObject(with:bytes) as? Payload,
               error["code"] as? String == "communication_session_required" {
                throw ApiError.channelSignIn
            }
            throw ApiError.denied
        case 409: throw ApiError.changed
        case 429: throw ApiError.throttled
        case 400,422: throw ApiError.invalid
        default: throw ApiError.transport
        }
        guard bytes.count <= 2_000_000, http.mimeType == media, http.expectedContentLength <= 2_000_000
        else { throw ApiError.transport }
        return bytes
    }
}
