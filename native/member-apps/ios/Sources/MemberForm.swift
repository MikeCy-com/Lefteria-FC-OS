import Foundation

/// Local guidance only. The server verifies the phone, age eligibility and code.
enum MemberForm {
    static func unanswered(_ keys: [String], answers: [String:Int]) -> [Int]? {
        guard (1...50).contains(keys.count), Set(keys).count == keys.count,
              keys.allSatisfy({ !$0.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty }) else { return nil }
        return keys.indices.compactMap { answers[keys[$0]] == nil ? $0 + 1 : nil }
    }

    /// One presentation per quiz. The last position is an editable review.
    struct Quiz {
        let id = UUID()
        let keys: [String]
        private let sizes: [Int]
        private(set) var position = 0
        private(set) var editing = false
        private(set) var answers = [String:Int]()
        private(set) var sent = false
        var reviewing: Bool { position == keys.count }
        var missing: [Int] { keys.indices.compactMap { answers[keys[$0]] == nil ? $0+1 : nil } }

        init?(_ keys: [String],sizes: [Int]) {
            guard MemberForm.unanswered(keys,answers:[:]) != nil, keys.count == sizes.count,
                  sizes.allSatisfy({ $0 > 0 }) else { return nil }
            self.keys = keys
            self.sizes = sizes
        }
        mutating func move(_ to: Int) -> Bool {
            guard !sent, (0...keys.count).contains(to) else { return false }
            editing = reviewing && to < keys.count
            position = to
            return true
        }
        mutating func choose(_ index: Int,_ choice: Int) -> Bool {
            guard !sent, !reviewing, index == position, (0..<sizes[index]).contains(choice) else { return false }
            answers[keys[index]] = choice
            return true
        }
        mutating func take() -> [Int]? {
            guard !sent, reviewing, missing.isEmpty else { return nil }
            sent = true
            return keys.compactMap { answers[$0] }
        }
    }

    static func missing(phone: String, registration: Bool, first: String, last: String, birthday: String) -> String? {
        let blank = CharacterSet.whitespacesAndNewlines
        if phone.trimmingCharacters(in: blank).isEmpty { return "Συμπλήρωσε το κινητό σου με τον κωδικό χώρας." }
        if !registration { return nil }
        if first.trimmingCharacters(in: blank).isEmpty { return "Συμπλήρωσε το όνομά σου." }
        if last.trimmingCharacters(in: blank).isEmpty { return "Συμπλήρωσε το επώνυμό σου." }
        let date = birthday.trimmingCharacters(in: blank)
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd"
        format.isLenient = false
        guard date.utf8.count == 10, let day = format.date(from: date),
              format.string(from: day) == date, day <= Date() else {
            return "Γράψε την ημερομηνία γέννησης στη μορφή ΕΕΕΕ-ΜΜ-ΗΗ."
        }
        return nil
    }

    static func codeReady(_ value: String) -> Bool {
        value.utf8.count == 6 && value.utf8.allSatisfy { (48...57).contains($0) }
    }

    static func codeHint(_ value: String) -> String {
        if codeReady(value) { return "Ο κωδικός συμπληρώθηκε. Πάτησε «Σύνδεση»." }
        if value.utf8.count > 6 || !value.utf8.allSatisfy({ (48...57).contains($0) }) {
            return "Χρειάζονται ακριβώς 6 ψηφία."
        }
        return "Κωδικός SMS · \(value.count) από 6 ψηφία"
    }
}
