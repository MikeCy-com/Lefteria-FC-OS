import Foundation

// Transient state lives in the foreground screen, never on disk or in a member profile.
enum ReadingPage: Equatable {
    case waiting
    case list(ReadingGuide)
    case track(ReadingGuide.Track)
    case tutor(ReadingGuide.Step)
    case video(ReadingGuide.Step)
    case scan(ReadingGuide.Step, Int)
    case decide(ReadingGuide.Step)
    case feedback(ReadingGuide.Step, ReadingLesson.Choice, ReadingLesson.Feedback)
}

struct ReadingLesson: Decodable, Equatable {
    struct Marker: Decodable, Equatable {
        enum Kind: String, Decodable {
            case player = "self", teammate, opponent, space
            var role: String {
                switch self {
                case .player: return "Εσύ"
                case .teammate: return "Συμπαίκτης"
                case .opponent: return "Αντίπαλος"
                case .space: return "Χώρος"
                }
            }
        }
        let number, x, y: Int
        let kind: Kind
        let label, cue: String

        func description(ball: Int) -> String {
            let lane = y < 34 ? "πάνω" : y > 66 ? "κάτω" : "στη μέση"
            let side = x < 34 ? "αριστερά" : x > 66 ? "δεξιά" : "στο κέντρο"
            let role = kind.role + (number == ball ? " με την μπάλα" : "")
            return "\(number) · \(role) · \(label) (\(lane), \(side))"
        }
    }

    struct Choice: Decodable, Equatable {
        let id, label: String
    }

    enum Category: String, Decodable {
        case scan, support, switchPlay = "switch", transition
        var heading: String {
            switch self {
            case .scan: return "Πριν την υποδοχή"
            case .support: return "Κίνηση χωρίς μπάλα"
            case .switchPlay: return "Αλλαγή παιχνιδιού"
            case .transition: return "Μετάβαση"
            }
        }
    }

    struct Feedback: Decodable, Equatable {
        let topic, explanation, reminder, reflection, reviewAt: String
        let attempts, target: Int
        let correct, reviewDue: Bool
    }

    let topic, title, position, objective, scene, term, definition, question: String
    let category: Category
    let revision, version, attempts, ball: Int
    let markers: [Marker]
    let choices: [Choice]
    let reminder, reviewAt: String?
    let lastCorrect: Bool?
    let reviewDue: Bool

    // Shirt numbers are unique but sparse. The guided scan starts with possession
    // and looks for pressure and space independently of the server's assessment.
    var scan: [Marker] {
        var route = markers.filter { $0.number == ball }
        for kind in [Marker.Kind.opponent, .space, .teammate, .player] {
            if let point = markers.first(where: { $0.kind == kind && !route.contains($0) }) {
                route.append(point)
            }
        }
        route += markers.filter { !route.contains($0) }
        return Array(route.prefix(3))
    }

    private struct ListResponse: Decodable { let lessons: [ReadingLesson] }
    private var priority: Int { reviewDue ? 0 : attempts == 0 ? 1 : 2 }

    private static func decode<T: Decodable>(_ type: T.Type, _ data: Payload) throws -> T {
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        return try decoder.decode(type, from: JSONSerialization.data(withJSONObject: data))
    }

    static func date(_ raw: String) -> String? {
        let parser = ISO8601DateFormatter()
        parser.formatOptions = [.withInternetDateTime,.withFractionalSeconds]
        guard let date = parser.date(from:raw) ?? ISO8601DateFormatter().date(from:raw) else { return nil }
        let formatter = DateFormatter()
        formatter.locale = Locale(identifier:"el_CY")
        formatter.timeZone = TimeZone(identifier:"Asia/Nicosia")
        formatter.dateFormat = "dd/MM/yyyy HH:mm"
        return formatter.string(from: date)
    }

    private var valid: Bool {
        guard topic.range(of: #"^[a-z0-9_-]{1,40}$"#, options: .regularExpression) != nil,
              [title,position,objective,scene,term,definition,question].allSatisfy({ !$0.isEmpty }),
              (1...9_007_199_254_740_991).contains(revision), version > 0,
              (0..<Int(Int32.max)).contains(attempts), (5...7).contains(markers.count),
              Set(markers.map(\.number)).count == markers.count,
              markers.filter({ $0.kind == .player }).count == 1,
              markers.contains(where: { $0.number == ball && $0.kind != .space }),
              markers.allSatisfy({ (1...22).contains($0.number) && (0...100).contains($0.x)
                  && (0...100).contains($0.y) && !$0.label.isEmpty && !$0.cue.isEmpty }),
              choices.count == 3, Set(choices.map(\.id)) == ["a","b","c"],
              choices.allSatisfy({ !$0.label.isEmpty }) else { return false }
        if attempts == 0 { return !reviewDue && reviewAt == nil && reminder == nil && lastCorrect == nil }
        return reviewAt.flatMap(Self.date) != nil && reminder?.isEmpty == false && lastCorrect != nil
    }

    static func catalogue(_ data: Payload) throws -> [ReadingLesson] {
        let lessons = try decode(ListResponse.self, data).lessons
        guard lessons.count <= 12, Set(lessons.map(\.topic)).count == lessons.count,
              lessons.allSatisfy(\.valid) else { throw ApiError.changed }
        return lessons.sorted { $0.priority < $1.priority }
    }

    func submission(_ choice: Choice) throws -> Payload {
        guard choices.contains(choice) else { throw ApiError.changed }
        return ["topic":topic,"version":version,"revision":revision,
                "expected_attempts":attempts,"choice_id":choice.id]
    }

    func feedback(_ data: Payload) throws -> Feedback {
        let result = try Self.decode(Feedback.self, data)
        guard result.topic == topic, result.attempts == attempts + 1,
              markers.contains(where: { $0.number == result.target }),
              Self.date(result.reviewAt) != nil,
              !result.explanation.isEmpty, !result.reminder.isEmpty, !result.reflection.isEmpty
        else { throw ApiError.changed }
        return result
    }
}
