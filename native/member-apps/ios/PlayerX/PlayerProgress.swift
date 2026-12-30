import Foundation
import CoreFoundation

/// Read-only projections. Only the school can grant a medal or verify a run.
struct PlayerProgress {
    static let path = "/api/mobile/hub/training-achievements"
    static let queue = path+"/celebrations"
    static let historyPath = "/api/mobile/hub/football-iq/passing/history"
    typealias Fields = [String:Any]

    // A date is a display hint. The school alone opens a test or allows an advance request.
    enum Stage { case read, waitTest, test, waitNext, checkNext }
    struct Journey {
        let title, objective, body, heading: String
        let stage: Stage
        let result, schedule: String
        var step: Int { stage == .read ? 0 : result.isEmpty ? 1 : 2 }
        var waiting: Bool { stage == .waitTest || stage == .waitNext }
        var message: String {
            switch stage {
            case .read: return "Στόχος μαθήματος"
            case .test: return "Το τεστ είναι έτοιμο"
            case .checkNext: return "Έλεγξε αν υπάρχει νέα ενότητα"
            case .waitTest: return schedule.isEmpty ? "Το τεστ δεν έχει ανοίξει ακόμη" : "Το τεστ ανοίγει"
            case .waitNext: return schedule.isEmpty ? "Περιμένεις την επόμενη ενότητα" : "Έλεγχος για νέα ενότητα από"
            }
        }
    }
    static func journey(_ unit: Fields, now: Date = Date()) -> Journey? {
        func copy(_ row: Fields,_ key: String,_ limit: Int) -> String? {
            guard let s = row[key] as? String, s.utf16.count <= limit,
                  !s.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty else { return nil }
            return s
        }
        func time(_ value: Any?) -> Date? {
            guard let s = value as? String, s.utf16.count <= 64 else { return nil }
            let iso = ISO8601DateFormatter()
            if s.contains(".") { iso.formatOptions.insert(.withFractionalSeconds) }
            return iso.date(from:s)
        }
        guard unit["status"] as? String == "released", let lesson = unit["lesson"] as? Fields,
              let clock = unit["clock"] as? Fields, let completed = unit["lesson_completed_at"],
              let assessment = unit["assessment"], copy(unit,"assignment_id",128) != nil,
              copy(unit,"unit_version_id",128) != nil, let index = number(unit["unit_number"]), (1...520).contains(index),
              let minutes = number(unit["estimated_minutes"]), (1...30).contains(minutes),
              let title = copy(lesson,"title",180), let objective = copy(unit,"objective",500),
              let body = copy(lesson,"body",20000) else { return nil }
        var stage = Stage.read, result = "", schedule = ""
        if !(completed is NSNull) {
            guard time(completed) != nil else { return nil }
            let graded = !(assessment is NSNull)
            if graded {
                guard let grade = assessment as? Fields, let total = number(grade["total"]), (3...20).contains(total),
                      let score = number(grade["score"]), (0...total).contains(score) else { return nil }
                result = "\(score) / \(total) σωστές απαντήσεις"
            }
            guard let ready = boolean(clock[graded ? "next_ready" : "quiz_ready"]) else { return nil }
            stage = graded ? (ready ? .checkNext : .waitNext) : (ready ? .test : .waitTest)
            if !ready {
                guard let opens = time(clock[graded ? "next_at" : "quiz_at"]) else { return nil }
                if opens > now {
                    let display = DateFormatter()
                    display.locale = Locale(identifier:"en_US_POSIX")
                    display.timeZone = TimeZone(identifier:"Asia/Nicosia")
                    display.dateFormat = "dd/MM/yyyy  ·  HH:mm"
                    schedule = display.string(from:opens)
                }
            }
        } else if !(assessment is NSNull) { return nil }
        return Journey(title:title,objective:objective,body:body,heading:"ΕΝΟΤΗΤΑ  \(index)   /   \(minutes)′",
                       stage:stage,result:result,schedule:schedule)
    }

    enum Shelf: String, CaseIterable {
        case all = "Όλα"
        case earned = "Δικά μου"
        case goals = "Στόχοι"
    }
    struct Award: Identifiable {
        let id, title, goal: String
        let target, progress: Int
        let earned: Bool
        var iq: Bool { id.contains("football_iq") }
        var status: String {
            if earned { return "Το κέρδισες" }
            if id == "first_lesson" { return "1 μάθημα ακόμα" }
            if id == "first_assessment" { return "1 αξιολόγηση ακόμα" }
            if id == "first_football_iq" { return "1 άσκηση ακόμα" }
            let left = target - progress
            return left == 1 ? "1 ενότητα ακόμα" : "\(left) ενότητες ακόμα"
        }
    }
    func section(_ filter: Shelf, iq: Bool) -> [Award] {
        items.filter { $0.iq == iq && (filter == .all || $0.earned == (filter == .earned)) }
    }
    struct Decision: Identifiable {
        let id: Int
        let prompt, answer: String
        let correct: Bool
        let explanation: String
    }
    struct Assessment: Identifiable {
        let id = UUID()
        let score, total: Int
        let decisions: [Decision]
        func review(_ missedOnly: Bool) -> [Decision] {
            missedOnly ? decisions.filter { !$0.correct } : decisions
        }
    }

    /// The displayed choice comes from the current submission only. Never infer a correct option.
    static func assessment(_ page: Fields, source: Fields, submission: Fields) -> Assessment? {
        guard page["status"] as? String == "assessed", source["status"] as? String == "ready",
              submission["operation"] as? String == "submit",
              let total = number(page["total"]), (3...20).contains(total),
              let score = number(page["score"]), (0...total).contains(score),
              let questions = source["questions"] as? [Fields], questions.count == total,
              let answers = submission["answers"] as? [Fields], answers.count == total else { return nil }
        for field in ["assignment_id","unit_version_id"] {
            guard let id = source[field] as? String, !id.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                  page[field] as? String == id, submission[field] as? String == id else { return nil }
        }
        let summary = Assessment(score:score,total:total,decisions:[])
        guard let rows = page["feedback"] as? [Fields], rows.count == total else { return summary }
        var seen = Set<UUID>()
        var items = [Decision]()
        for i in rows.indices {
            let question = questions[i], reply = answers[i], row = rows[i]
            guard question.count == 4, reply.count == 2, row.count == 4,
                  number(question["sequence"]) == i+1, number(row["sequence"]) == i+1,
                  let key = question["id"] as? String, let id = UUID(uuidString:key),
                  id.uuidString != "00000000-0000-0000-0000-000000000000", seen.insert(id).inserted,
                  reply["question_id"] as? String == key, row["question_id"] as? String == key,
                  let options = question["choices"] as? [String], options.count == 4,
                  let choice = number(reply["selected_index"]), options.indices.contains(choice),
                  let prompt = question["prompt"] as? String, prompt.utf16.count <= 500,
                  !prompt.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                  options[choice].utf16.count <= 500, !options[choice].trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
                  let correct = boolean(row["correct"]), let explanation = row["explanation"] as? String,
                  explanation.utf16.count <= 4000 else { return summary }
            items.append(Decision(id:i+1,prompt:prompt,answer:options[choice],correct:correct,
                                  explanation:explanation.trimmingCharacters(in:.whitespacesAndNewlines)))
        }
        guard items.filter({ $0.correct }).count == score else { return summary }
        return Assessment(score:score,total:total,decisions:items)
    }
    struct Sample: Identifiable {
        let id: UUID
        let runs, received, opportunities: Int
        let decision, execution: Int?
    }
    struct Popup: Identifiable {
        let id = UUID()
        let title, detail: String
        let award: Award?
        let personal: Bool
        let retry: Bool
        let inspecting: Bool
        init(_ title: String, _ detail: String, award: Award? = nil, personal: Bool = false,
             retry: Bool = false, inspecting: Bool = false) {
            self.title = title
            self.detail = detail
            self.award = award
            self.personal = personal
            self.retry = retry
            self.inspecting = inspecting
        }
    }
    private static let catalog = [
        ("first_lesson",1,"Πρώτο μάθημα","Ολοκλήρωσε το πρώτο σου μάθημα."),
        ("first_assessment",1,"Πρώτη αξιολόγηση","Ολοκλήρωσε την πρώτη σου αξιολόγηση."),
        ("learning_consistency",4,"Συνέπεια στη μάθηση","Ολοκλήρωσε την αξιολόγηση σε 4 διαφορετικές ενότητες."),
        ("football_scholar",10,"Football Scholar","Ολοκλήρωσε την αξιολόγηση σε 10 διαφορετικές ενότητες."),
        ("first_football_iq",1,"Πρώτο Football IQ","Ολοκλήρωσε μία επαληθευμένη άσκηση Football IQ."),
        ("football_iq_explorer",5,"Football IQ Explorer","Ολοκλήρωσε επαληθευμένες ασκήσεις Football IQ σε 5 διαφορετικές ενότητες."),
        ("football_iq_scholar",10,"Football IQ Scholar","Ολοκλήρωσε επαληθευμένες ασκήσεις Football IQ σε 10 διαφορετικές ενότητες.")
    ]
    private static func number(_ value: Any?) -> Int? {
        guard let n = value as? NSNumber, CFGetTypeID(n) != CFBooleanGetTypeID(),
              !["d","f"].contains(String(cString:n.objCType)) else { return nil }
        return Int(n.stringValue)
    }
    static func boolean(_ value: Any?) -> Bool? {
        guard let b = value as? NSNumber, CFGetTypeID(b) == CFBooleanGetTypeID() else { return nil }
        return b.boolValue
    }
    private static func versioned(_ page: Fields) -> Bool {
        page.count == 3 && page["status"] as? String == "available" && number(page["catalog_version"]) == 1
    }
    let items: [Award]
    var earned: Int { items.filter(\.earned).count }
    var goal: Award? { items.first { !$0.earned } }
    init?(_ page: Fields) {
        guard Self.versioned(page), let rows = page["items"] as? [Fields],
              rows.count == Self.catalog.count else { return nil }
        var values = [Award]()
        for (index,row) in rows.enumerated() {
            let (code,target,title,goal) = Self.catalog[index]
            guard row.count == 4, row["code"] as? String == code, Self.number(row["target"]) == target,
                  let progress = Self.number(row["progress"]), (0...target).contains(progress),
                  let earned = Self.boolean(row["earned"]), earned == (progress == target) else { return nil }
            values.append(Award(id:code,title:title,goal:goal,target:target,progress:progress,earned:earned))
        }
        items = values
    }
    func pending(_ page: Fields, acknowledged: String? = nil) -> [Award]? {
        guard Self.versioned(page), let codes = page["pending"] as? [String],
              codes.count <= items.count else { return nil }
        var last = -1, result = [Award]()
        for code in codes {
            guard code != acknowledged, let i = items.firstIndex(where:{ $0.id == code }),
                  i > last, items[i].earned else { return nil }
            result.append(items[i])
            last = i
        }
        return result
    }

    static func history(_ page: Fields) -> [Sample]? {
        guard page.count == 4, page["status"] as? String == "available", number(page["window_days"]) == 30,
              number(page["sample_limit"]) == 100, let rows = page["samples"] as? [Fields], rows.count <= 100
        else { return nil }
        var seen = Set<UUID>(), total = 0, result = [Sample]()
        for row in rows {
            guard row.count == 12, let raw = row["scenario_version_id"] as? String,
                  let id = UUID(uuidString:raw), id.uuidString != "00000000-0000-0000-0000-000000000000",
                  seen.insert(id).inserted, number(row["rule_version"]) == 1,
                  let runs = number(row["completed_runs"]), (1...100).contains(runs), total+runs <= 100,
                  let substantial = number(row["substantial_runs"]), (0...runs).contains(substantial),
                  let n = number(row["opportunities"]), (5*substantial...1200*runs).contains(n),
                  let received = number(row["received"]), (0...n).contains(received),
                  let intercepted = number(row["intercepted"]), (0...runs).contains(intercepted), received+intercepted == n,
                  let points = number(row["decision_points"]), (0...2*n).contains(points),
                  number(row["execution_points"]) == 2*received else { return nil }
            total += runs
            let enough = runs >= 2 && n >= 5
            let decision = number(row["decision_percent"]), execution = number(row["execution_percent"])
            if enough {
                guard row["evidence_status"] as? String == "sufficient", decision == (100*points+n)/(2*n),
                      execution == (200*received+n)/(2*n) else { return nil }
            } else {
                guard row["evidence_status"] as? String == "insufficient", row["decision_percent"] is NSNull,
                      row["execution_percent"] is NSNull else { return nil }
            }
            result.append(Sample(id:id,runs:runs,received:received,opportunities:n,decision:decision,execution:execution))
        }
        return result
    }
}

