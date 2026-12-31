import Foundation

/// A verified server directory, scoped again to the management filter before rendering.
enum ClubChat {
    static let groups = "/api/mobile/chat/groups"
    static func players(_ role: String) -> Bool { ["player","coach","management"].contains(role) }
    static func validBody(_ text: String) -> Bool {
        !text.isEmpty && text.utf16.count <= 10000 &&
        text == text.trimmingCharacters(in:.whitespacesAndNewlines) &&
        text.unicodeScalars.allSatisfy { !CharacterSet.controlCharacters.contains($0) }
    }

    struct Room: Identifiable {
        let owner, group, name: String
        var id: String { owner+"/"+group }
        fileprivate init(_ row: Payload) throws {
            guard let org = row["organization_id"] as? String, ClubAgenda.owners[org] != nil,
                  row["kind"] as? String == (org == "lefteria_fc" ? "team" : "academy_group"),
                  let key = row["id"] as? String, (1...128).contains(key.utf8.count),
                  key.range(of:"[^A-Za-z0-9_-]",options:.regularExpression) == nil,
                  let label = row["name"] as? String, label.count <= 200, validBody(label)
            else { throw ApiError.transport }
            owner = org
            group = key
            name = label
        }
        func path(role: String, teamOnly: Bool) -> String? {
            guard players(role) || (!teamOnly && role == "parent") else { return nil }
            return groups+"/"+id+"/messages?channel="+(teamOnly ? "players" : "shared")
        }
    }

    static func rooms(_ page: Record, allowed: (String) -> Bool) throws -> [Room] {
        guard ClubAgenda.boolean(page.values["ready"]) == true,
              let rows = page.values["groups"] as? [Payload], rows.count <= 150 else { throw ApiError.transport }
        let rooms = try rows.map(Room.init)
        guard Set(rooms.map(\.id)).count == rooms.count else { throw ApiError.transport }
        return rooms.filter { allowed($0.owner) }
    }

    struct Message: Identifiable {
        let id: UUID
        let author, body: String
        let created: Date
        let deleted: Bool
        init(_ data: Payload, room: Room, teamOnly: Bool) throws {
            guard data["organization_id"] as? String == room.owner, data["group_id"] as? String == room.group,
                  data["channel"] as? String == (teamOnly ? "players" : "shared"),
                  let raw = data["id"] as? String, let key = UUID(uuidString:raw),
                  let removed = ClubAgenda.boolean(data["is_deleted"]),
                  let content = data["content"] as? String, removed ? content.isEmpty : validBody(content),
                  let name = data["sender_name"] as? String, name.count <= 200, validBody(name),
                  let timestamp = data["created_at"] as? String, timestamp.count <= 64
            else { throw ApiError.transport }
            let format = ISO8601DateFormatter()
            if timestamp.contains(".") { format.formatOptions = [.withInternetDateTime,.withFractionalSeconds] }
            guard let date = format.date(from:timestamp) else { throw ApiError.transport }
            id = key
            author = name
            body = content
            created = date
            deleted = removed
        }
    }

    struct Page {
        let messages: [Message]
        let next: Int?
        init(_ page: Record, room: Room, teamOnly: Bool, offset: Int) throws {
            guard page.values["channel"] as? String == (teamOnly ? "players" : "shared"),
                  (0...100000).contains(offset),
                  let items = page.values["messages"] as? [Payload], items.count <= 50 else { throw ApiError.transport }
            let batch = try items.map { try Message($0,room:room,teamOnly:teamOnly) }
            guard Set(batch.map(\.id)).count == batch.count else { throw ApiError.transport }
            messages = batch
            if let raw = page.values["next_offset"], !(raw is NSNull) {
                guard let n = ClubDay.count(raw), n == offset+batch.count, n > offset else { throw ApiError.transport }
                next = n <= 100000 ? n : nil
            } else { next = nil }
        }
    }
}
