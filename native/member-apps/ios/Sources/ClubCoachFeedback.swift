import Foundation

/// Coach-only endpoints. The server still checks the current coach assignment for every operation.
enum ClubCoachFeedback {
    static let directory = "/api/mobile/coach/feedback/targets"
    static let drafts = "/api/mobile/coach/feedback/drafts"
    private static let players = "/api/mobile/coach/players/"

    private static func playerID(_ id: String) -> Bool {
        (1...128).contains(id.utf8.count) && id.range(of:"[^A-Za-z0-9_-]",options:.regularExpression) == nil
    }

    private static func uuid(_ value: Any?) -> UUID? {
        guard let raw = value as? String, let id = UUID(uuidString:raw),
              id.uuidString == raw.uppercased(), id.uuidString != "00000000-0000-0000-0000-000000000000"
        else { return nil }
        return id
    }

    static func allowed(_ path: String,write: Bool) -> Bool {
        if path == directory { return !write }
        if path == drafts { return write }
        if path.hasPrefix(drafts+"/") {
            let parts = path.dropFirst(drafts.count+1).split(separator:"/",omittingEmptySubsequences:false)
            return write && parts.count == 2 && uuid(String(parts[0])) != nil &&
                (parts[1] == "approve" || parts[1] == "send")
        }
        guard path.hasPrefix(players) else { return false }
        let parts = path.dropFirst(players.count).split(separator:"/",omittingEmptySubsequences:false)
        guard parts.count == 2, playerID(String(parts[0])) else { return false }
        if write { return parts[1] == "family-reports" }
        return ClubAgenda.owners.keys.contains { parts[1] == "development-goals?organization_id="+$0 }
    }

    private static func singleLine(_ text: String,_ range: ClosedRange<Int>) -> Bool {
        range.contains(text.utf16.count) && text == text.trimmingCharacters(in:.whitespacesAndNewlines) &&
            text.rangeOfCharacter(from:.controlCharacters) == nil
    }

    static func validSignoff(_ text: String) -> Bool {
        singleLine(text.trimmingCharacters(in:.whitespacesAndNewlines),30...1600)
    }

    /// Family reports use the same UTF-16 limit on publication and on a guardian's read.
    /// The API permits CR, LF and tab in reports, unlike the private sign-off text.
    static func validReport(_ text: String) -> Bool {
        guard (1...1600).contains(text.utf16.count),
              text.unicodeScalars.contains(where:{ !$0.properties.isWhitespace }) else { return false }
        return text.unicodeScalars.allSatisfy {
            $0.properties.generalCategory != .control || $0 == "\r" || $0 == "\n" || $0 == "\t"
        }
    }

    private static func number(_ value: Any?) -> Int? {
        guard ClubAgenda.boolean(value) == nil else { return nil }
        return value as? Int
    }

    struct Target: Identifiable,Equatable {
        let owner,player,name: String
        var id: String { owner+"/"+player }
        var ownerName: String { ClubAgenda.owners[owner] ?? "" }
        fileprivate var labelKey: String {
            let plain = name.folding(options:[.diacriticInsensitive,.caseInsensitive],locale:Locale(identifier:"el_GR"))
                .replacingOccurrences(of:"ς",with:"σ")
            return owner+"/"+plain.split(whereSeparator:\.isWhitespace).joined(separator:" ")
        }
        var goalsPath: String { players+player+"/development-goals?organization_id="+owner }
        var familyPath: String { players+player+"/family-reports" }

        fileprivate init(_ row: Payload) throws {
            guard Set(row.keys) == ["id","organization_id","name"],
                  let owner = row["organization_id"] as? String, ClubAgenda.owners[owner] != nil,
                  let id = row["id"] as? String, playerID(id),
                  let name = row["name"] as? String, singleLine(name,1...200)
            else { throw ApiError.transport }
            self.owner = owner
            player = id
            self.name = name
        }
    }

    // Names and organizations are the only visible identifiers. Compare all
    // assignments before search, and recheck them before every write.
    static func ambiguous(_ roster: [Target]) -> Set<String> {
        var blocked = Set<String>()
        for group in Dictionary(grouping:roster,by:\.labelKey).values where group.count > 1 {
            blocked.formUnion(group.map(\.id))
        }
        return blocked
    }

    static func targets(_ data: Record) throws -> [Target] {
        guard let rows = data.values["items"] as? [Payload], rows.count <= 150 else { throw ApiError.transport }
        let players = try rows.map(Target.init)
        guard Set(players.map(\.id)).count == players.count else { throw ApiError.transport }
        return players
    }

    struct Goal: Identifiable {
        let id: UUID
        let title,category: String
        let progress: Int
        let completed: Bool
        let deadline: Date?
    }

    static func goals(_ data: Record,for target: Target) throws -> [Goal] {
        guard data.values["organization_id"] as? String == target.owner,
              data.values["player_id"] as? String == target.player,
              let rows = data.values["goals"] as? [Payload], rows.count <= 50,
              number(data.values["total"]) == rows.count else { throw ApiError.transport }
        let categories = ["general":"Γενικός","physical":"Φυσική κατάσταση","technical":"Τεχνική",
                          "tactical":"Τακτική","mental":"Νοητική ανάπτυξη","social":"Συνεργασία"]
        let format = DateFormatter()
        format.locale = Locale(identifier:"en_US_POSIX")
        format.timeZone = TimeZone(identifier:"Asia/Nicosia")
        format.dateFormat = "yyyy-MM-dd"
        var seen = Set<UUID>()
        return try rows.map { row in
            guard Set(row.keys).isSubset(of:["id","title","category","progress","status","target_date"]),
                  let id = uuid(row["id"]), seen.insert(id).inserted,
                  let title = row["title"] as? String, singleLine(title,1...200),
                  let key = row["category"] as? String, let category = categories[key],
                  let progress = number(row["progress"]), (0...100).contains(progress), progress % 10 == 0,
                  let status = row["status"] as? String, ["active","completed"].contains(status)
            else { throw ApiError.transport }
            var date: Date?
            if let value = row["target_date"], !(value is NSNull) {
                guard let text = value as? String, text.count == 10, let parsed = format.date(from:text),
                      format.string(from:parsed) == text else { throw ApiError.transport }
                date = parsed
            }
            return Goal(id:id,title:title,category:category,progress:progress,completed:status == "completed",deadline:date)
        }
    }

    enum Step { case compose, review, release, sent, family, preview, published }

    struct Write {
        let id: UUID
        let path: String
        let body: Payload
    }

    /// One target per presentation. A request can be claimed once after a fresh roster read.
    /// No server draft-status GET exists. A lost or mismatched receipt must leave the write locked.
    struct Flow {
        let actor: String
        let target: Target
        private(set) var step: Step
        var observation = ""
        var focus = ""
        var language = "el"
        var finalText = "" { didSet { if finalText != oldValue { approve = false } } }
        var approve = false
        var deliver = false
        var familyText = ""
        private(set) var signedText = ""
        private(set) var previewText = ""
        private var draftID: UUID?
        private var familyID: UUID?
        private var pending: Write?
        private var checked = false
        private var answered = false
        private(set) var submitted = false
        var locked: Bool { pending != nil }

        init(actor: String,target: Target,family: Bool) {
            self.actor = actor
            self.target = target
            step = family ? .family : .compose
        }

        private func clean(_ text: String) -> String { text.trimmingCharacters(in:.whitespacesAndNewlines) }
        var canContinue: Bool {
            guard !locked, !actor.isEmpty else { return false }
            switch step {
            case .compose:
                return ["el","en"].contains(language) && singleLine(clean(observation),5...500) &&
                    singleLine(clean(focus),5...500)
            case .review: return approve && draftID != nil && validSignoff(finalText)
            case .release: return deliver && draftID != nil && singleLine(signedText,30...1600)
            case .family: return validReport(familyText)
            case .preview: return familyID != nil && validReport(previewText) && previewText == familyText
            case .sent,.published: return false
            }
        }

        mutating func preview() {
            guard step == .family, canContinue else { return }
            previewText = familyText
            familyID = UUID()
            step = .preview
        }

        mutating func editReport() {
            guard step == .preview, !locked else { return }
            familyID = nil
            previewText = ""
            step = .family
        }

        mutating func begin(as current: String?) -> UUID? {
            guard current == actor, canContinue else { return nil }
            let key = UUID()
            switch step {
            case .compose:
                pending = Write(id:key,path:drafts,body:["organization_id":target.owner,"player_id":target.player,
                    "observation":clean(observation),"focus_point":clean(focus),"language":language])
            case .review,.release:
                guard let id = draftID else { return nil }
                let base = drafts+"/"+id.uuidString.lowercased()
                pending = step == .review ?
                    Write(id:key,path:base+"/approve",body:["version":1,"final_text":clean(finalText)]) :
                    Write(id:key,path:base+"/send",body:["version":2])
            case .preview:
                guard let id = familyID else { return nil }
                pending = Write(id:key,path:target.familyPath,body:["organization_id":target.owner,
                    "request_id":id.uuidString.lowercased(),"text":previewText])
            default: return nil
            }
            return key
        }

        mutating func claim(_ key: UUID,roster: Record,as current: String?) throws -> Write {
            guard let pending, pending.id == key, !checked else { throw ApiError.transport }
            checked = true
            let fresh = try targets(roster)
            guard current == actor, allowed(pending.path,write:true), fresh.contains(target),
                  !ambiguous(fresh).contains(target.id)
            else { throw ApiError.transport }
            submitted = true
            return pending
        }

        mutating func accept(_ response: Record,for key: UUID,as current: String?) throws {
            let data = response.values
            guard let pending, submitted, pending.id == key, !answered else { throw ApiError.transport }
            answered = true
            guard current == actor, let id = uuid(data["id"]), data["organization_id"] as? String == target.owner else {
                throw ApiError.transport
            }
            let status = data["status"] as? String
            let version = number(data["version"])
            let player = data["player_id"] as? String
            switch step {
            case .compose:
                guard Set(data.keys) == ["id","organization_id","player_id","status","version","language","requires_coach_approval"],
                      player == target.player, status == "draft", version == 1,
                      data["language"] as? String == pending.body["language"] as? String,
                      ClubAgenda.boolean(data["requires_coach_approval"]) == true,
                      let note = pending.body["observation"] as? String, let point = pending.body["focus_point"] as? String
                else { throw ApiError.transport }
                draftID = id
                finalText = note+" "+point
                observation = ""
                focus = ""
                approve = false
                step = .review
            case .review:
                guard Set(data.keys) == ["id","organization_id","player_id","status","version","authorized_by_coach","delivered"],
                      id == draftID, player == target.player, status == "approved", version == 2,
                      ClubAgenda.boolean(data["authorized_by_coach"]) == true,
                      ClubAgenda.boolean(data["delivered"]) == false,
                      let approved = pending.body["final_text"] as? String else { throw ApiError.transport }
                signedText = approved
                finalText = ""
                deliver = false
                step = .release
            case .release:
                // The delivery receipt omits player_id. Only the exact previously signed draft can advance.
                guard Set(data.keys) == ["id","organization_id","status","version","inbox_available","read"],
                      id == draftID, status == "sent", version == 3,
                      ClubAgenda.boolean(data["inbox_available"]) == true,
                      ClubAgenda.boolean(data["read"]) == false else { throw ApiError.transport }
                step = .sent
            case .preview:
                guard Set(data.keys) == ["id","organization_id","player_id"],
                      player == target.player, familyID != nil else { throw ApiError.transport }
                familyText = ""
                previewText = ""
                step = .published
            default: throw ApiError.transport
            }
            self.pending = nil
            checked = false
            answered = false
            submitted = false
        }
    }
}
