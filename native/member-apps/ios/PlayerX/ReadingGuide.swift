import Foundation

/// All four position plans must reference this exact learner projection.
struct ReadingGuide: Equatable {
    struct Step: Equatable {
        let lesson: ReadingLesson
        let position: String
        let tip: Tip
    }
    enum Filter: String, CaseIterable {
        case all = "Όλες"
        case core = "Βασικές"
        case review = "Ξανά"

        func forPosition(_ position: String, previous: String?) -> Filter {
            previous == position ? self : .all
        }
        var listTitle: String {
            switch self {
            case .all: return "Όλες οι φάσεις"
            case .core: return "Βασικές φάσεις"
            case .review: return "Φάσεις για επανάληψη"
            }
        }
        func includes(_ step: Step) -> Bool {
            switch self {
            case .all: return true
            case .core: return step.tip.core
            case .review: return step.tip.priority == .due || step.tip.priority == .retry
            }
        }
    }

    struct Follow: Equatable {
        let topic: String
        let revision, version: Int
        let again: Bool
    }
    struct Track: Equatable {
        let position, title, focus: String
        let steps: [Step]
        var recommendation: Step? { steps.first }
        var reviewCount: Int { steps.filter(Filter.review.includes).count }
        func resolve(_ request: Follow, filter: Filter) -> Step? {
            steps.first { step in
                let lesson = step.lesson
                if request.again {
                    return lesson.topic == request.topic && lesson.revision == request.revision &&
                        lesson.version == request.version
                }
                return lesson.topic != request.topic && filter.includes(step)
            }
        }
    }
    struct Tip: Decodable, Equatable {
        enum Priority: String, Decodable {
            case due, retry, new, practice
            var label: String {
                switch self {
                case .due: return "Ώρα για επανάληψη"
                case .retry: return "Νέα προσπάθεια"
                case .new: return "Νέα φάση"
                case .practice: return "Εξάσκηση"
                }
            }
        }
        let topic, reason, observe, question, challenge, videoPrompt: String
        let attempts, revision, version: Int
        let core: Bool
        let priority: Priority
    }
    private struct Wire: Decodable {
        struct Row: Decodable {
            let position, title, focus: String
            let steps: [Tip]
        }
        let tracks: [Row]
    }

    let lessons: [ReadingLesson]
    let tracks: [Track]

    init(_ data: Payload) throws {
        let approved = try ReadingLesson.catalogue(data)
        guard let plan = data["plan"] as? Payload else { throw ApiError.changed }
        let decoder = JSONDecoder()
        decoder.keyDecodingStrategy = .convertFromSnakeCase
        let wire = try decoder.decode(Wire.self,from:JSONSerialization.data(withJSONObject:plan))
        guard wire.tracks.map(\.position) == ["goalkeeper","defender","midfielder","forward"]
        else { throw ApiError.changed }
        lessons = approved
        tracks = try wire.tracks.map { row in
            var remaining = Dictionary(uniqueKeysWithValues:approved.map { ($0.topic,$0) })
            guard row.steps.count == approved.count, !row.title.isEmpty, !row.focus.isEmpty
            else { throw ApiError.changed }
            let order = try row.steps.map { tip -> Step in
                guard let lesson = remaining.removeValue(forKey:tip.topic),
                      tip.attempts == lesson.attempts, tip.revision == lesson.revision, tip.version == lesson.version,
                      [tip.reason,tip.observe,tip.question,tip.challenge,tip.videoPrompt].allSatisfy({ !$0.isEmpty })
                else { throw ApiError.changed }
                return Step(lesson:lesson,position:row.position,tip:tip)
            }
            return Track(position:row.position,title:row.title,focus:row.focus,steps:order)
        }
    }

    func contains(_ step: Step) -> Bool {
        tracks.contains { $0.position == step.position && $0.steps.contains(step) }
    }
}

struct FilmPoints {
    static let maxBytes = 100 * 1024 * 1024
    let duration: Double
    private(set) var stops: [Double]

    init?(_ duration: Double) {
        guard duration.isFinite, duration >= 0.004, duration <= 180 else { return nil }
        self.duration = duration
        stops = [duration/4,duration/2,3*duration/4]
    }

    mutating func mark(_ index: Int, at time: Double) -> Bool {
        guard stops.indices.contains(index), time.isFinite, time >= 0, time <= duration,
              index == 0 || time > stops[index-1], index == 2 || time < stops[index+1]
        else { return false }
        stops[index] = time
        return true
    }

    static func mp4(bytes: Int, lead: Data) -> Bool {
        bytes >= 12 && bytes <= maxBytes && lead.count >= 12 &&
            lead.dropFirst(4).prefix(4).elementsEqual("ftyp".utf8)
    }
}
