import Foundation

/// Only verified Academy children and current payer invoices enter this view.
struct ClubFinance {
    static let familyPath = "/api/mobile/family"
    static let feesPath = "/api/mobile/finance/training-fees"

    struct Child: Identifiable {
        let id,label: String
    }
    static func family(_ page: Record,role: String) -> [Child]? {
        guard role == "parent", let rows = page.values["children"] as? [Payload], rows.count <= 100 else { return nil }
        var names = [(String,String)](), seen = Set<String>()
        for row in rows {
            guard let id = row["id"] as? String, (1...128).contains(id.utf16.count), seen.insert(id).inserted,
                  let name = (row["name"] as? String)?.trimmingCharacters(in:.whitespacesAndNewlines),
                  (1...200).contains(name.unicodeScalars.count),
                  let owner = row["organization_id"] as? String, ClubAgenda.owners[owner] != nil,
                  [id,name].allSatisfy({ $0.rangeOfCharacter(from:.controlCharacters) == nil }) else { return nil }
            if owner == "lefteria_fc_academy" { names.append((id,name)) }
        }
        var order = [String:Int]()
        return names.map { id,name in
            order[name,default:0] += 1
            let duplicate = names.filter { $0.1 == name }.count > 1
            return Child(id:id,label:duplicate ? "\(name) (\(order[name]!))" : name)
        }
    }

    enum Bucket: String,CaseIterable {
        case due = "Για πληρωμή έως σήμερα"
        case upcoming = "Επόμενες χρεώσεις"
        case pending = "Σε επεξεργασία"
        case review = "Προς έλεγχο"
        case paid = "Εξοφλημένες"
    }
    enum Filter: String,CaseIterable {
        case all = "Όλες οι χρεώσεις"
        case due = "Έως σήμερα"
        case upcoming = "Επόμενες χρεώσεις"
        case processing = "Επεξεργασία και έλεγχος"
        case receipts = "Αποδείξεις"
        func includes(_ bucket: Bucket) -> Bool {
            switch self {
            case .all: return true
            case .due: return bucket == .due
            case .upcoming: return bucket == .upcoming
            case .processing: return bucket == .pending || bucket == .review
            case .receipts: return bucket == .paid
            }
        }
    }
    func count(_ selected: String?, _ filter: Filter, _ today: String) -> Int {
        fees.filter { (selected == nil || selected == $0.child) && filter.includes($0.bucket(today)) }.count
    }

    struct Fee: Identifiable,Equatable {
        let id,child,month,due: String
        let cents: Int
        private let status,payment: String
        init?(_ row: Payload) {
            guard let id = row["id"] as? String, id.count == 36, UUID(uuidString:id) != nil,
                  let child = row["player_id"] as? String,
                  let month = row["fee_month"] as? String, month.hasPrefix("20"), month.hasSuffix("-01"),
                  ClubDay.date(month), let due = row["due_date"] as? String, due.hasPrefix("20"), ClubDay.date(due),
                  row["currency"] as? String == "EUR", let cents = ClubDay.count(row["amount_cents"]),
                  (1...100000000).contains(cents), let status = row["status"] as? String,
                  ["issued","paid","review_required"].contains(status),
                  let payment = row["payment_status"] as? String,
                  ["not_created","initiating","ready","awaiting_settlement","paid","failed","review_required"].contains(payment)
            else { return nil }
            self.id = id.lowercased()
            self.child = child
            self.month = String(month.prefix(7))
            self.due = due
            self.cents = cents
            self.status = status
            self.payment = payment
        }
        func bucket(_ today: String) -> Bucket {
            if status == "paid" { return .paid }
            if status == "review_required" || ["review_required","paid"].contains(payment) { return .review }
            if ["awaiting_settlement","initiating"].contains(payment) { return .pending }
            return due <= today ? .due : .upcoming
        }
        var receipt: String? { status == "paid" ? "/api/mobile/finance/invoices/"+id+".pdf" : nil }
        var date: String { due.split(separator:"-").reversed().joined(separator:"/") }
    }

    let children: [Child]
    let fees: [Fee]
    init?(_ page: Record,role: String,family: [Child]) {
        guard role == "parent", let records = page.values["fees"] as? [Payload], records.count <= 100 else { return nil }
        let items = records.compactMap(Fee.init)
        let allowed = Set(family.map(\.id))
        guard items.count == records.count, items.allSatisfy({ allowed.contains($0.child) }),
              Set(items.map(\.id)).count == items.count else { return nil }
        children = family
        fees = items
    }
    static func money(_ cents: Int) -> String {
        "\(cents/100),"+String(format:"%02d",cents%100)+" €"
    }
    func items(_ selected: String?,_ group: Bucket,_ day: String) -> [Fee] {
        fees.filter { (selected == nil || selected == $0.child) && $0.bucket(day) == group }
            .sorted { group == .paid ? $0.month > $1.month : $0.due < $1.due }
    }
    func allows(_ fee: Fee,_ selected: String?) -> Bool {
        fee.receipt != nil && (selected == nil || selected == fee.child) && fees.contains(fee)
    }
    static func pdf(_ bytes: Data) -> Bool {
        (500...2000000).contains(bytes.count) && bytes.starts(with:Data("%PDF-".utf8))
    }
}
