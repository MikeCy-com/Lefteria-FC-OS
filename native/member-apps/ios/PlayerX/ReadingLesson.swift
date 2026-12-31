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

    /// Back retraces the current phase. A restart is a separate, explicit action.
    var previousObservation: ReadingPage? {
        switch self {
        case .scan(let step,let index) where step.lesson.scan.indices.contains(index):
            return index == 0 ? .tutor(step) : .scan(step,index-1)
        case .decide(let step):
            guard let last = step.lesson.scan.indices.last else { return nil }
            return .scan(step,last)
        default: return nil
        }
    }

    var nextObservation: ReadingPage? {
        guard case .scan(let step,let index) = self, step.lesson.scan.indices.contains(index) else { return nil }
        return index+1 == step.lesson.scan.count ? .decide(step) : .scan(step,index+1)
    }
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

    /// The hit regions and the rendered markers share the same pitch coordinates.
    struct PitchLayout {
        let size: CGSize
        var radius: CGFloat { min(size.width/27,17) }
        var inset: CGFloat { 1.6*radius }
        func center(_ marker: Marker) -> CGPoint {
            CGPoint(x:inset+(size.width-2*inset)*CGFloat(marker.x)/100,
                    y:inset+(size.height-2*inset)*CGFloat(marker.y)/100)
        }
        func ballCenter(_ holder: Marker) -> CGPoint {
            let origin = center(holder)
            return CGPoint(x:origin.x+0.8*radius,y:origin.y+0.8*radius)
        }
        func hit(_ location: CGPoint,in lesson: ReadingLesson) -> Marker? {
            guard size.width > 0, size.height > 0, location.x >= 0, location.x <= size.width,
                  location.y >= 0, location.y <= size.height,
                  let holder = lesson.markers.first(where:{ $0.number == lesson.ball }) else { return nil }
            let ball = ballCenter(holder)
            if hypot(location.x-ball.x,location.y-ball.y) <= 0.45*radius { return holder }
            var nearest: Marker?
            var limit: CGFloat = 24
            for point in lesson.markers {
                let p = center(point)
                let d = hypot(location.x-p.x,location.y-p.y)
                if d <= limit { nearest = point; limit = d }
            }
            return nearest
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
