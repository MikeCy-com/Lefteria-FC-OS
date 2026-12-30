import Foundation

/// The subscription centre is also a billing endpoint. Only keep validated notice fields.
struct SchoolNotices {
    enum Topic: String, CaseIterable {
        case all = "Όλες οι κατηγορίες"
        case account = "Πρόσβαση"
        case request = "Αιτήματα"
        case membership = "Πληρωμές και συνδρομή"

        static func topic(_ kind: String) -> Topic? {
            switch kind {
            case "welcome", "age_review", "available": return .account
            case "submitted", "reviewing", "declined", "closed", "withdrawn": return .request
            case "pending", "active", "expires_soon", "inactive": return .membership
            default: return nil
            }
        }
    }
    struct Item: Identifiable {
        let topic: Topic
        let id: Int64
        let text: String
        let date: String
        let seen: Bool
        func matches(_ query: String) -> Bool {
            func fold(_ value: String) -> String {
                value.folding(options:[.diacriticInsensitive,.caseInsensitive],locale:Locale(identifier:"el_GR"))
                    .replacingOccurrences(of:"ς",with:"σ")
            }
            let label = fold(text+" "+date)
            return fold(query).split(whereSeparator:{ $0.isWhitespace }).allSatisfy { label.contains($0) }
        }
    }
    private struct Wire: Decodable {
        let id: Int64
        let kind: String
        let occurred_at: String
        let seen: Bool
    }
    private static let messages = [
        "welcome": "Καλώς ήρθες στο PlayerX. Εδώ θα βλέπεις τις ενημερώσεις για τη συνδρομή σου.",
        "age_review": "Η γραμματεία πρέπει να επιβεβαιώσει την ηλικία σου πριν επιλέξεις πρόγραμμα.",
        "available": "Μπορείς πλέον να επιλέξεις το πρόγραμμα μαθητή.",
        "submitted": "Η γραμματεία έλαβε το αίτημά σου. Δεν έγινε χρέωση.",
        "reviewing": "Η γραμματεία εξετάζει το αίτημά σου.",
        "declined": "Το αίτημά σου απορρίφθηκε. Μίλησε με τη γραμματεία για λεπτομέρειες.",
        "closed": "Η εξέταση του αιτήματος ολοκληρώθηκε. Έλεγξε την κατάσταση της συνδρομής σου.",
        "withdrawn": "Απέσυρες το αίτημά σου.",
        "pending": "Αναμένουμε επιβεβαίωση της πληρωμής. Απόφυγε δεύτερη συναλλαγή.",
        "active": "Η συνδρομή σου ενεργοποιήθηκε. Μπορείς να συνεχίσεις τα μαθήματα.",
        "expires_soon": "Η συνδρομή λήγει μέσα στις επόμενες τρεις ημέρες.",
        "inactive": "Η συνδρομή μαθητή δεν είναι πλέον ενεργή."
    ]
    let items: [Item]
    var unread: Int { items.filter { !$0.seen }.count }

    func filtered(_ topic: Topic, unreadOnly: Bool, query: String = "") -> [Item] {
        items.filter { (topic == .all || topic == $0.topic) && (!unreadOnly || !$0.seen) && (query.isEmpty || $0.matches(query)) }
    }
    func readThrough(_ topic: Topic, query: String) -> Int64? {
        topic == .all && query.isEmpty && unread > 0 ? items.first?.id : nil
    }

    struct Review {
        let through: Int64
        let count: Int
        let date: String
        fileprivate let actor: String
        fileprivate let code: String

        func matches(_ page: SchoolNotices, actor: String, code: String, topic: Topic, query: String) -> Bool {
            self.actor == actor && self.code == code &&
                page.readThrough(topic,query:query) == through && page.unread == count
        }
    }

    func review(actor: String, code: String, topic: Topic, query: String) -> Review? {
        guard !actor.isEmpty, !code.isEmpty, let through = readThrough(topic,query:query),
              let first = items.first else { return nil }
        return Review(through:through,count:unread,date:first.date,actor:actor,code:code)
    }

    init?(_ data: [String:Any], code: String, through: Int64 = 0) {
        guard code.utf8.count == 15, code.range(of: #"^PX-[0-9A-F]{12}$"#, options: .regularExpression) != nil,
              data["school_code"] as? String == code, let rows = data["notices"] as? [[String:Any]], rows.count <= 30,
              JSONSerialization.isValidJSONObject(rows), let bytes = try? JSONSerialization.data(withJSONObject: rows),
              let entries = try? JSONDecoder().decode([Wire].self, from: bytes) else { return nil }
        let seconds = ISO8601DateFormatter()
        let fractions = ISO8601DateFormatter()
        fractions.formatOptions.insert(.withFractionalSeconds)
        let local = DateFormatter()
        local.locale = Locale(identifier: "el_CY")
        local.timeZone = TimeZone(identifier: "Asia/Nicosia")
        local.dateFormat = "dd/MM/yyyy HH:mm"
        var previous: Int64 = 1 << 53
        var valid: [Item] = []
        for row in entries {
            guard row.id > 0, row.id < previous, row.seen || row.id > through,
                  let topic = Topic.topic(row.kind), let text = Self.messages[row.kind],
                  let time = fractions.date(from: row.occurred_at) ?? seconds.date(from: row.occurred_at)
            else { return nil }
            valid.append(Item(topic: topic, id: row.id, text: text, date: local.string(from: time), seen: row.seen))
            previous = row.id
        }
        items = valid
    }
}
