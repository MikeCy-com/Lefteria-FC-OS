import Foundation

/// A ballot is valid only for the current member role and the requested organization.
enum ClubPolls {
    static func listPath(_ owner: String) -> String? {
        ClubAgenda.owners[owner] == nil ? nil : "/api/mobile/polls?organization_id="+owner
    }

    private static func uuid(_ value: Any?) throws -> UUID {
        guard let raw = value as? String, let id = UUID(uuidString:raw),
              id.uuidString.lowercased() == raw.lowercased(),
              raw != "00000000-0000-0000-0000-000000000000" else { throw ApiError.transport }
        return id
    }

    private static func text(_ value: Any?,_ limit: Int,optional: Bool = false) throws -> String {
        if optional && (value == nil || value is NSNull) { return "" }
        guard let text = value as? String, (1...limit).contains(text.utf16.count),
              !text.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty,
              text.unicodeScalars.allSatisfy({ !($0.value < 32 || (127...159).contains($0.value)) })
        else { throw ApiError.transport }
        return text
    }

    struct Option: Identifiable {
        let id: UUID
        let label, image: String
        let votes: Int
        let percent: Double
    }

    struct Poll: Identifiable {
        let id: UUID
        let owner, question, details, image: String
        let expires: Date?
        let multi: Bool
        let options: [Option]
        let total: Int
        let previous: Set<UUID>

        var votePath: String { "/api/mobile/polls/"+id.uuidString.lowercased()+"/vote?organization_id="+owner }
        func open(_ now: Date) -> Bool { expires.map { $0 > now } ?? true }

        func command(_ picks: Set<UUID>, at now: Date) -> [String]? {
            guard open(now), !picks.isEmpty, picks != previous, multi || picks.count == 1 else { return nil }
            let ids = options.filter { picks.contains($0.id) }.map { $0.id.uuidString.lowercased() }
            return ids.count == picks.count ? ids : nil
        }

        func sameQuestion(_ current: Poll) -> Bool {
            guard id == current.id, owner == current.owner, question == current.question,
                  details == current.details, image == current.image, expires == current.expires,
                  multi == current.multi, options.count == current.options.count else { return false }
            return zip(options,current.options).allSatisfy { a,b in
                a.id == b.id && a.label == b.label && a.image == b.image
            }
        }

        func canSubmit(_ current: Poll,_ picks: Set<UUID>,at now: Date) -> Bool {
            sameQuestion(current) && previous == current.previous && command(picks,at:now) != nil
        }
    }

    static func read(_ row: Payload, owner: String, role: String) throws -> Poll {
        let allowed = ["parent","player","coach","management"]
        guard ClubAgenda.owners[owner] != nil, row["organization_id"] as? String == owner,
              allowed.contains(role), ClubAgenda.boolean(row["is_active"]) == true,
              let multi = ClubAgenda.boolean(row["multi_choice"]),
              let roles = row["allowed_roles"] as? [String], roles.count <= 5,
              Set(roles).count == roles.count, roles.allSatisfy({ allowed.contains($0) || $0 == "fan" }),
              roles.isEmpty || roles.contains(role), let audience = row["audience"] as? String,
              audience == "all" || audience == (owner == "lefteria_fc" ? "first_team" : "academy"),
              let total = ClubDay.count(row["total_votes"]), total <= 100000,
              let rows = row["options"] as? [Payload], (2...8).contains(rows.count),
              let expiry = row["expires_at"], let raw = row["user_vote"] else { throw ApiError.transport }
        var expires: Date?
        if !(expiry is NSNull) {
            let time = try text(expiry,64)
            let format = ISO8601DateFormatter()
            if time.contains(".") { format.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
            guard let date = format.date(from:time) else { throw ApiError.transport }
            expires = date
        }
        var ids = Set<UUID>()
        let options = try rows.map { option -> Option in
            let id = try uuid(option["id"])
            guard ids.insert(id).inserted, let votes = ClubDay.count(option["votes"]), votes <= total,
                  ClubAgenda.boolean(option["percent"]) == nil, let percent = option["percent"] as? NSNumber,
                  percent.doubleValue.isFinite, (0...100).contains(percent.doubleValue) else { throw ApiError.transport }
            return Option(id:id,label:try text(option["label"],120),image:try text(option["image_url"],2048,optional:true),
                          votes:votes,percent:percent.doubleValue)
        }
        var previous = Set<UUID>()
        if !(raw is NSNull) {
            guard let choices = raw as? [String], choices.count <= (multi ? options.count : 1)
            else { throw ApiError.transport }
            for choice in choices {
                let key = try uuid(choice)
                guard ids.contains(key), previous.insert(key).inserted else { throw ApiError.transport }
            }
        }
        return Poll(id:try uuid(row["id"]),owner:owner,question:try text(row["question"],280),
                    details:try text(row["description"],1000,optional:true),image:try text(row["image_url"],2048,optional:true),
                    expires:expires,multi:multi,options:options,total:total,previous:previous)
    }

    static func page(_ data: Record,owner: String,role: String,now: Date) throws -> [Poll] {
        guard let rows = data.values["polls"] as? [Payload], rows.count <= 50 else { throw ApiError.transport }
        let polls = try rows.map { try read($0,owner:owner,role:role) }
        guard Set(polls.map(\.id)).count == polls.count else { throw ApiError.transport }
        return polls.filter { $0.open(now) }
    }
}
