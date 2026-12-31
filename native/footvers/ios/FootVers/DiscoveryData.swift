import Foundation

struct TopicList: Decodable {
    let tags: [String]
    var valid: Bool {
        tags.count <= 8 && Set(tags).count == tags.count && tags.allSatisfy { Channel.topic($0) == $0 }
    }
}

enum TopicChoice: String { case follow, mute, clear }

struct TopicPreferences: Decodable, Equatable {
    let revision: Int
    let followed, muted: [String]
    var valid: Bool {
        (0...Int(Int32.max)).contains(revision) && followed.count <= 50 && muted.count <= 50 &&
            Set(followed + muted).count == followed.count + muted.count &&
            (followed + muted).allSatisfy { Channel.topic($0) == $0 }
    }

    // Search aliases never replace the validated tag sent to the server.
    static func matches(_ topic: String, query: String) -> Bool {
        let input = query.trimmingCharacters(in: .whitespacesAndNewlines)
        if input.isEmpty || input == "#" { return true }
        guard let key = Channel.topic(input) else { return false }
        return topic.range(of: key, options: .diacriticInsensitive) != nil
    }

    func applying(_ choice: TopicChoice, to tag: String) -> Self? {
        guard valid, revision < Int32.max, Channel.topic(tag) == tag else { return nil }
        let follow = (choice == .follow ? [tag] : []) + followed.filter { $0 != tag }
        let mute = (choice == .mute ? [tag] : []) + muted.filter { $0 != tag }
        let expected = Self(revision: revision + 1, followed: follow, muted: mute)
        return expected.valid ? expected : nil
    }
}

// Every inline surface and the full-screen player share one grant. Replace
// the owner before running cleanup, so a late disappearance from a previous
// row cannot stop its successor. All handoffs happen on the main actor.
@MainActor
final class PlaybackLease {
    static let shared = PlaybackLease()
    private var owner: (id: UUID, stop: @MainActor () -> Void)?

    func claim(stop: @escaping @MainActor () -> Void) -> UUID {
        let previous = owner
        let id = UUID()
        owner = (id, stop)
        previous?.stop()
        return id
    }

    func owns(_ id: UUID?) -> Bool {
        guard let id else { return false }
        return owner?.id == id
    }

    func release(_ id: UUID?) {
        guard let current = owner, current.id == id else { return }
        owner = nil
        current.stop()
    }
}

enum ClipTime {
    // AVFoundation reports seconds. Never seek into the next loop or turn
    // indefinite or unrepresentable media times into a slider range.
    static func seek(_ requested: Double, duration: Double) -> Double? {
        guard requested.isFinite, duration.isFinite, duration > 0, duration <= Double(Int32.max) else { return nil }
        return max(0, min(requested, duration - 0.1))
    }

    static func label(_ value: Double) -> String {
        guard value.isFinite, value >= 0, let seconds = Int(exactly: value.rounded(.down)) else { return "--:--" }
        return "\(seconds / 60):" + (seconds % 60 < 10 ? "0" : "") + "\(seconds % 60)"
    }
}

struct ClipReference: Equatable {
    let id, video: UUID
    let version: Int
    let member: UUID?
    let audience: String
    let own: Bool

    init?(_ post: Post) {
        let empty = "00000000-0000-0000-0000-000000000000"
        guard post.regularPost, post.images.isEmpty, let item = post.video, item.state == "ready",
              post.id.uuidString != empty, item.id.uuidString != empty,
              post.author.member_id?.uuidString != empty, post.likes_count >= 0 else { return nil }
        id = post.id
        version = post.revision
        video = item.id
        member = post.author.member_id
        audience = post.audience
        own = post.own
    }

    var detail: String { "/posts/\(id)" }
    var content: String { "\(detail)/video/\(video)/content" }
    func matches(_ post: Post) -> Bool { self == Self(post) }
}

// Keep only the IDs needed for navigation. A feed row is never a playback
// grant or the source of the visible caption.
struct ClipPages {
    static let scanLimit = 3
    static let channels: [Channel] = [.community, .following, .topics]
    private(set) var references = [ClipReference]()
    private(set) var next: Int? = 0

    init() {}

    // FeedPaging has already checked each server page. Retain the same
    // order and cursor for a tapped clip, without caching captions or bytes.
    init?(loaded posts: [Post], next: Int?) {
        guard posts.count <= 10_020, Set(posts.map(\.id)).count == posts.count else { return nil }
        if let next {
            guard next >= posts.count, next >= 20, next <= 10_000, next.isMultiple(of: 20) else { return nil }
        }
        references = posts.compactMap(ClipReference.init)
        self.next = next
    }

    mutating func append(_ page: SocialFeed, offset: Int) -> Bool {
        guard offset == next, page.items.count <= 20 else { return false }
        if let more = page.next_offset {
            guard page.items.count == 20, more == offset + 20, more <= 10_000 else { return false }
        }
        var seen = Dictionary(uniqueKeysWithValues: references.map { ($0.id, $0) })
        var additions = [ClipReference]()
        for post in page.items {
            if let previous = seen[post.id] {
                guard previous.matches(post) else { return false }
            } else if let clip = ClipReference(post) {
                additions.append(clip)
                seen[post.id] = clip
            }
        }
        references += additions
        next = page.next_offset
        return true
    }
}

struct ClipLaunch: Identifiable {
    let id = UUID()
    let feedID: UUID
    let channel: Channel
    let pages: ClipPages
    let position: Int

    init(feedID: UUID, channel: Channel) {
        self.feedID = feedID
        self.channel = ClipPages.channels.contains(channel) ? channel : .community
        pages = ClipPages()
        position = 0
    }

    init?(feedID: UUID, channel: Channel, selected: ClipReference, loaded: [Post], next: Int?) {
        guard ClipPages.channels.contains(channel), let pages = ClipPages(loaded: loaded, next: next),
              let index = pages.references.firstIndex(of: selected) else { return nil }
        self.feedID = feedID
        self.channel = channel
        self.pages = pages
        position = index
    }
}

enum ProfileFilter: String, CaseIterable {
    case all = "Όλες", images = "Φωτογραφίες", clips = "Βίντεο"

    func shows(_ post: Post, member: UUID) -> Bool {
        guard post.regularPost, !post.own, post.author.member_id == member else { return false }
        switch self {
        case .all: return true
        case .images: return FeedAlbum(post) != nil
        case .clips: return ClipReference(post) != nil
        }
    }
}

struct Friend: Decodable, Identifiable, Hashable {
    let member_id: UUID
    let name, handle: String
    var last_message_at, last_kind: String?
    var outgoing: Bool?
    var id: UUID { member_id }
}
struct FriendPage: Decodable {
    let enabled: Bool
    let items: [Friend]
    let next_offset: Int?

    func contains(_ contact: Friend, at offset: Int = 0) -> Bool {
        valid(at: offset) && items.contains { $0.id == contact.id && $0.handle == contact.handle }
    }

    enum RecipientCheck: Equatable { case verified, checkSelection, denied }

    // Substring results are ordered by recent activity. Re-read only the selected
    // page on a partial miss, never on a conflict, invalid reply or profile link.
    func recipientCheck(_ contact: Friend, selection: ContactQuery?) -> RecipientCheck {
        guard valid(at: 0) else { return .denied }
        if items.contains(where: { $0.id == contact.id && $0.handle == contact.handle }) { return .verified }
        guard next_offset != nil, let selection,
              selection.offset != 0 || selection.text.caseInsensitiveCompare(contact.handle) != .orderedSame,
              !items.contains(where: { $0.id == contact.id || $0.handle == contact.handle }) else { return .denied }
        return .checkSelection
    }

    func valid(at offset: Int) -> Bool {
        guard enabled, (0...10_000).contains(offset), offset.isMultiple(of: 20), items.count <= 20,
              Set(items.map(\.id)).count == items.count,
              items.allSatisfy({ $0.id.uuidString != "00000000-0000-0000-0000-000000000000"
                  && !$0.name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                  && !$0.handle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
                  && $0.handle.utf16.count <= 60 }) else { return false }
        guard let next_offset else { return true }
        return items.count == 20 && next_offset == offset + 20 && next_offset <= 10_000
    }
}
// Keep the applied query separate from edits and ephemeral results.
struct ContactQuery: Equatable {
    let text: String
    let offset: Int
    static let all = ContactQuery(text: "", offset: 0)

    private init(text: String, offset: Int) {
        self.text = text
        self.offset = offset
    }

    init?(_ edit: String) {
        guard edit.utf16.count <= 60 else { return nil }
        self.init(text: edit.trimmingCharacters(in: .whitespacesAndNewlines), offset: 0)
    }

    var number: Int { 1 + offset / 20 }
    var previous: Self? { offset > 0 ? Self(text: text, offset: offset - 20) : nil }
    var next: Self? { offset < 10_000 ? Self(text: text, offset: offset + 20) : nil }
    func matches(_ edit: String) -> Bool { ContactQuery(edit)?.text == text }
}

enum MessageExit {
    case leave, discard, uncertain

    init(draft: String, attempted: Bool) {
        self = attempted ? .uncertain : draft.isEmpty ? .leave : .discard
    }
}

// A text send returns an authorized thread page. A post share instead
// returns the exact idempotency key and recipient in an explicit receipt.
struct Note: Decodable, Identifiable {
    struct Attachment: Decodable { let kind: String; let available: Bool }
    let number: Int64
    let created_at: String
    let outgoing: Bool
    let body: String
    let attachment: Attachment?
    var id: Int64 { number }
}

struct History: Decodable {
    let items: [Note]
    let next_before: Int64?

    func valid(before: Int64?) -> Bool {
        guard items.count <= 30, items.allSatisfy({ $0.number > 0 && $0.number < (before ?? Int64.max) }),
              zip(items, items.dropFirst()).allSatisfy({ $0.number < $1.number }) else { return false }
        return next_before == nil || (items.count == 30 && next_before == items.first?.number)
    }

    func confirms(text: String, after latest: Int64) -> Bool {
        valid(before: nil) && items.contains {
            $0.outgoing && $0.number > latest && $0.attachment == nil && $0.body == text
        }
    }
}

struct MessageReceipt: Decodable {
    let client_id, member_id: UUID
    let number: Int64
    func confirms(attempt: UUID, recipient: UUID) -> Bool {
        number > 0 && client_id == attempt && member_id == recipient
    }
}

enum MessageForm {
    static let limit = 1000
    static func ready(_ draft: String, optional: Bool = false) -> Bool {
        draft.utf16.count <= limit && (optional || !draft.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty)
    }

    static func matches(_ text: String, query: String) -> Bool {
        let locale = Locale(identifier:"el_CY")
        func fold(_ value: String) -> String {
            value.folding(options:[.diacriticInsensitive],locale:locale).uppercased(with:locale)
        }
        let body = fold(text)
        return fold(query).split(whereSeparator:\.isWhitespace).allSatisfy { body.contains(String($0)) }
    }
}

struct MessageAttempt {
    let id = UUID()
    let text: String
    let latest: Int64
}
