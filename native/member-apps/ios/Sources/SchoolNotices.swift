import Foundation

/// The subscription centre is also a billing endpoint. Only keep validated notice fields.
struct SchoolNotices {
    struct Item: Identifiable {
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
                  let text = Self.messages[row.kind],
                  let time = fractions.date(from: row.occurred_at) ?? seconds.date(from: row.occurred_at)
            else { return nil }
            valid.append(Item(id: row.id, text: text, date: local.string(from: time), seen: row.seen))
            previous = row.id
        }
        items = valid
    }
}
