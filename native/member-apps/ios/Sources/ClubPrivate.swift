import Foundation

/// Server-scoped channels only. Private discovery starts with a room returned for this session.
enum ClubPrivate {
    static let root = "/api/mobile/private"
    static let conversations = root + "/conversations"
    static let invitations = root + "/invitations"

    static func uuid(_ value: Any?) -> UUID? {
        guard let raw = value as? String, let id = UUID(uuidString:raw),
              id.uuidString != "00000000-0000-0000-0000-000000000000" else { return nil }
        return id
    }

    struct Viewer: Equatable {
        let id: UUID
        let role: String
        init?(_ actor: String?,role: String) {
            guard let actor = uuid(actor), ClubAgenda.titles[role] != nil else { return nil }
            id = actor
            self.role = role
        }
        var canInvite: Bool { role != "player" }
        func canReach(_ peer: String,discover: Bool) -> Bool {
            guard ClubAgenda.titles[peer] != nil else { return false }
            if role == "player" { return !discover && ["coach","management"].contains(peer) }
            // Existing family-linked conversations can appear in the inbox. They cannot
            // be created through the general contact directory.
            if role == "parent" { return peer != "player" && (!discover || peer != "parent") }
            return true
        }
        func contactsPath(_ room: ClubChat.Room) -> String? {
            guard canInvite else { return nil }
            return root+"/contacts?organization="+room.owner+"&group="+room.group
        }
    }

    struct Person: Identifiable,Equatable {
        let id: UUID
        let name,role: String
        fileprivate init(_ row: Payload,viewer: Viewer,contact: Bool) throws {
            let prefix = contact ? "" : "partner_"
            guard let identity = uuid(row[prefix+"id"]), identity != viewer.id,
                  let label = row[prefix+"name"] as? String, label.count <= 200, ClubChat.validBody(label),
                  let kind = row[prefix+"role"] as? String, viewer.canReach(kind,discover:contact)
            else { throw ApiError.transport }
            id = identity
            name = label
            role = kind
        }
    }

    struct ContactList {
        let viewer: Viewer
        let room: ClubChat.Room
        let people: [Person]
        init(_ data: Record,viewer: Viewer,room: ClubChat.Room,allowed: (String) -> Bool) throws {
            guard viewer.canInvite, allowed(room.owner),
                  let rows = data.values["contacts"] as? [Payload], rows.count <= 100
            else { throw ApiError.transport }
            let valid = try rows.map { try Person($0,viewer:viewer,contact:true) }
            guard Set(valid.map(\.id)).count == valid.count else { throw ApiError.transport }
            self.viewer = viewer
            self.room = room
            people = valid
        }
        func invitation(_ person: Person,as actor: Viewer,in selected: ClubChat.Room,
                        allowed: (String) -> Bool) -> Payload? {
            guard viewer == actor, room.id == selected.id, allowed(room.owner), people.contains(person) else { return nil }
            return ["organization_id":room.owner,"group_id":room.group,"recipient_id":person.id.uuidString.lowercased()]
        }
        func verify(_ data: Record,recipient: Person) throws {
            let result = try Conversation(data.values,viewer:viewer)
            guard people.contains(recipient), result.status == .pending, result.initiator,
                  result.owner == room.owner, result.group == room.group,
                  result.partner.id == recipient.id, result.partner.role == recipient.role
            else { throw ApiError.transport }
        }
    }

    struct Conversation: Identifiable,Equatable {
        enum Status: String { case accepted, pending, declined }
        let viewer: Viewer
        let id: UUID
        let owner,group: String
        let partner: Person
        let initiator: Bool
        let status: Status
        fileprivate init(_ data: Payload,viewer: Viewer) throws {
            let person = try Person(data,viewer:viewer,contact:false)
            guard let key = uuid(data["id"]),
                  let org = data["organization_id"] as? String, ClubAgenda.owners[org] != nil,
                  let room = data["group_id"] as? String, (1...128).contains(room.utf8.count),
                  room.range(of:"[^A-Za-z0-9_-]",options:.regularExpression) == nil,
                  let raw = data["status"] as? String, let state = Status(rawValue:raw),
                  let mine = ClubAgenda.boolean(data["is_initiator"]),
                  !(mine && viewer.role == "player"), !(!mine && person.role == "player")
            else { throw ApiError.transport }
            self.viewer = viewer
            id = key
            owner = org
            group = room
            partner = person
            status = state
            initiator = mine
        }
        var path: String { conversations+"/"+id.uuidString.lowercased() }
        var canRespond: Bool { status == .pending && !initiator }
        func verifyResponse(_ data: Record,accepted: Bool) throws {
            let updated = try Conversation(data.values,viewer:viewer)
            guard canRespond, updated.id == id, updated.owner == owner, updated.group == group,
                  updated.partner.id == partner.id, updated.partner.role == partner.role,
                  !updated.initiator, updated.status == (accepted ? .accepted : .declined)
            else { throw ApiError.transport }
        }
    }

    static func inbox(_ data: Record,viewer: Viewer,allowed: (String) -> Bool) throws -> [Conversation] {
        guard let rows = data.values["conversations"] as? [Payload], rows.count <= 100 else { throw ApiError.transport }
        let threads = try rows.map { try Conversation($0,viewer:viewer) }
        guard Set(threads.map(\.id)).count == threads.count, !threads.contains(where:{ $0.status == .declined })
        else { throw ApiError.transport }
        return threads.filter { allowed($0.owner) }
    }

    enum Channel: Identifiable {
        case group(ClubChat.Room,players: Bool = false)
        case direct(Conversation)

        var id: String {
            switch self {
            case .group(let room,let players): return "room/"+room.id+(players ? "/players" : "/shared")
            case .direct(let thread): return "private/"+thread.id.uuidString
            }
        }
        var startsInPlayers: Bool {
            if case .group(_,let players) = self { return players }
            return false
        }
        var owner: String {
            switch self {
            case .group(let room,_): return room.owner
            case .direct(let thread): return thread.owner
            }
        }
        func path(_ viewer: Viewer,players: Bool,offset: Int? = nil) -> String? {
            if let offset, !(0...100000).contains(offset) { return nil }
            switch self {
            case .group(let room,_):
                guard let url = room.path(role:viewer.role,teamOnly:players) else { return nil }
                return url+(offset.map { "&offset="+String($0) } ?? "")
            case .direct(let thread):
                guard !players, thread.status == .accepted, thread.viewer == viewer else { return nil }
                return thread.path+"/messages"+(offset.map { "?offset="+String($0) } ?? "")
            }
        }
        func verifySend(_ data: Record,text: String,viewer: Viewer,players: Bool) throws {
            guard path(viewer,players:players) != nil, uuid(data.values["sender_id"]) == viewer.id,
                  ClubChat.validBody(text) else { throw ApiError.transport }
            switch self {
            case .group(let room,_):
                let sent = try ClubChat.Message(data.values,room:room,teamOnly:players)
                guard !sent.deleted, sent.body == text else { throw ApiError.transport }
            case .direct(let thread):
                let sent = try Message(data.values,thread:thread)
                guard sent.mine, !sent.deleted, sent.body == text else { throw ApiError.transport }
            }
        }
    }

    struct Message: Identifiable {
        let id: UUID
        let name,body: String
        let date: Date
        let mine,deleted: Bool
        let reactions: String

        // Aggregate counts are optional group metadata. Do not show them for a deleted
        // message, a private conversation or an unfamiliar response shape.
        private static func totals(_ raw: Any?) -> String {
            let supported: Set<String> = ["👍","❤️","😂","⚽","👏","🎉","🙏","🔥"]
            guard let rows = raw as? [Payload], rows.count <= supported.count else { return "" }
            var seen = Set<String>(), labels = [String]()
            for row in rows {
                guard let emoji = row["emoji"] as? String, supported.contains(emoji), seen.insert(emoji).inserted,
                      let count = ClubDay.count(row["count"]), count > 0,
                      ClubAgenda.boolean(row["mine"]) != nil else { return "" }
                labels.append(emoji+" "+String(count))
            }
            return labels.joined(separator:"   ")
        }

        fileprivate init(_ source: ClubChat.Message,row: Payload,viewer: Viewer) {
            id = source.id
            name = source.author
            body = source.body
            date = source.created
            mine = uuid(row["sender_id"]) == viewer.id
            deleted = source.deleted
            reactions = source.deleted ? "" : Self.totals(row["reactions"])
        }

        fileprivate init(_ row: Payload,thread: Conversation) throws {
            guard thread.status == .accepted, uuid(row["conversation_id"]) == thread.id,
                  let key = uuid(row["id"]), let actor = uuid(row["sender_id"]),
                  actor == thread.viewer.id || actor == thread.partner.id,
                  let label = row["sender_name"] as? String, label.count <= 200, ClubChat.validBody(label),
                  let removed = ClubAgenda.boolean(row["is_deleted"]),
                  let text = row["content"] as? String, removed ? text.isEmpty : ClubChat.validBody(text),
                  ClubAgenda.boolean(row["version"]) == nil, let version = row["version"] as? Int, version > 0,
                  let timestamp = row["created_at"] as? String, timestamp.count <= 64
            else { throw ApiError.transport }
            let parser = ISO8601DateFormatter()
            if timestamp.contains(".") { parser.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
            guard let created = parser.date(from:timestamp) else { throw ApiError.transport }
            id = key
            name = label
            body = text
            date = created
            mine = actor == thread.viewer.id
            deleted = removed
            reactions = ""
        }
    }

    struct Page {
        let messages: [Message]
        let next: Int?
        init(_ page: Record,channel: Channel,viewer: Viewer,players: Bool,offset: Int) throws {
            guard channel.path(viewer,players:players,offset:offset) != nil,
                  let rows = page.values["messages"] as? [Payload], rows.count <= 50 else { throw ApiError.transport }
            switch channel {
            case .group(let room,_):
                let group = try ClubChat.Page(page,room:room,teamOnly:players,offset:offset)
                messages = zip(group.messages,rows).map { message,data in
                    Message(message,row:data,viewer:viewer)
                }
                next = group.next
            case .direct(let thread):
                let batch = try rows.map { try Message($0,thread:thread) }
                guard Set(batch.map(\.id)).count == batch.count else { throw ApiError.transport }
                messages = batch
                if let raw = page.values["next_offset"], !(raw is NSNull) {
                    guard let n = ClubDay.count(raw), batch.count == 50, n == offset+50
                    else { throw ApiError.transport }
                    next = n <= 100000 ? n : nil
                } else { next = nil }
            }
        }
    }
}
