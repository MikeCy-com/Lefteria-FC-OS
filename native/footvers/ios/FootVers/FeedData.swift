import Foundation

struct Post: Decodable, Identifiable {
    struct Author: Decodable { let display_name: String; let member_id: UUID? }
    struct Video: Decodable { let id: UUID; let state: String }
    let id: UUID
    let body, state: String
    let revision: Int
    let audience: String
    let is_story, story_active: Bool?
    let story_expires_at: String?
    struct Signals: Decodable {
        let can_share: Bool
        let saved, can_repost, reposted: Bool?
    }
    let signals: Signals?
    let own: Bool
    let author: Author
    let images: [Int]
    let video: Video?
    var liked: Bool
    var likes_count: Int
    var regularPost: Bool {
        state == "published" && is_story == false && revision > 0 &&
            ["public", "followers", "friends"].contains(audience)
    }
    var reportable: Bool { !own && regularPost }
}
struct SocialFeed: Decodable { let items: [Post]; let next_offset: Int? }

enum Channel: String {
    case club = "Νέα", community = "Για εσένα", following = "Ακολουθείς"
    case saved = "Αποθηκευμένα", reposts = "Αναδημοσιεύσεις"
    case topics = "Θέματα", tag = "Εξερεύνηση"

    static let tabs: [Channel] = [.club, .community, .following]

    var collection: FeedMark? {
        switch self {
        case .saved: return .save
        case .reposts: return .repost
        default: return nil
        }
    }

    var empty: String {
        switch self {
        case .saved: return "Πάτησε τον σελιδοδείκτη σε μια ανάρτηση για να τη βρεις εδώ."
        case .reposts: return "Εδώ θα βρεις τις αναρτήσεις που αναδημοσιεύεις."
        case .topics: return "Ακολούθησε θέματα στην Εξερεύνηση για να βλέπεις εδώ τις αναρτήσεις τους."
        case .tag: return "Δεν υπάρχουν διαθέσιμες αναρτήσεις για αυτό το θέμα."
        default: return "Δεν υπάρχουν ακόμη αναρτήσεις εδώ."
        }
    }

    func path(offset: Int, tag: String? = nil) -> String? {
        guard (0...10_000).contains(offset), (self == .tag) == (tag != nil) else { return nil }
        let view: String
        switch self {
        case .club: return nil
        case .community: view = "for-you"
        case .following: view = "following"
        case .saved: view = "saved"
        case .reposts: view = "reposts"
        case .topics: view = "topics"
        case .tag:
            guard let tag, Self.topic(tag) == tag else { return nil }
            var query = URLComponents()
            query.path = "/feed"
            query.queryItems = [URLQueryItem(name: "view", value: "tag"), URLQueryItem(name: "offset", value: String(offset)),
                                URLQueryItem(name: "tag", value: tag)]
            return query.string
        }
        return "/feed?view=\(view)&offset=\(offset)"
    }

    // Match the database's NFC normalization and final-sigma folding.
    static func topic(_ input: String) -> String? {
        var tag = input.trimmingCharacters(in: .whitespacesAndNewlines)
        if tag.hasPrefix("#") { tag.removeFirst() }
        tag = tag.precomposedStringWithCanonicalMapping.lowercased().replacingOccurrences(of: "ς", with: "σ")
        guard tag.range(of: #"\A[a-z0-9_α-ωάέήίόύώϊϋΐΰ]{1,64}\z"#, options: .regularExpression) != nil else { return nil }
        return tag
    }

    func accepts(_ post: Post) -> Bool {
        guard self != .club, post.state == "published", post.is_story != true, post.revision > 0,
              ["public", "friends", "followers"].contains(post.audience) else { return false }
        // Older feeds may omit story metadata. Never use those rows as marked items.
        if self == .topics || self == .tag { return post.regularPost }
        guard let collection else { return true }
        return post.regularPost && collection.state(of: post) == true &&
            (collection != .repost || (!post.own && post.audience == "public"))
    }
}

enum FeedMark: String {
    case save, repost

    func state(of post: Post) -> Bool? {
        self == .save ? post.signals?.saved : post.signals?.reposted
    }

    // Undo must remain possible when new posting has been disabled.
    func change(for post: Post, canPost: Bool) -> Bool? {
        guard post.regularPost, let active = state(of: post) else { return nil }
        if self == .repost {
            guard !post.own, post.audience == "public",
                  active || (canPost && post.signals?.can_repost == true) else { return nil }
        }
        return !active
    }

    func confirms(_ receipt: Post, for original: Post, enabled: Bool) -> Bool {
        original.regularPost && receipt.regularPost && receipt.id == original.id &&
            receipt.revision == original.revision && receipt.audience == original.audience &&
            receipt.own == original.own && receipt.author.member_id == original.author.member_id &&
            state(of: original) == !enabled && state(of: receipt) == enabled
    }
}

struct FeedPaging {
    private(set) var next: Int?
    private var automatic = false

    // A scroll can trigger one automatic request per offset. Failed and
    // duplicate-only pages leave an explicit action instead of a retry loop.
    mutating func takeOffset(near id: UUID?, posts: [Post]) -> Int? {
        guard let next else { return nil }
        if let id {
            guard automatic, posts.suffix(3).contains(where: { $0.id == id }) else { return nil }
        }
        automatic = false
        return next
    }

    mutating func additions(_ feed: SocialFeed, to posts: [Post], channel: Channel, offset: Int) -> [Post]? {
        guard (offset == 0 ? posts.isEmpty : next == offset), feed.items.count <= 20 else { return nil }
        if let following = feed.next_offset {
            guard following == offset + 20, following <= 10_000, feed.items.count == 20 else { return nil }
        }
        var seen: [UUID: Int] = [:]
        for post in posts { seen[post.id] = post.revision }
        var added: [Post] = []
        for post in feed.items {
            guard channel.accepts(post) else { return nil }
            if let previous = seen[post.id] {
                guard previous == post.revision else { return nil }
                continue
            }
            seen[post.id] = post.revision
            added.append(post)
        }
        next = feed.next_offset
        // Never start another automatic request just because a tiny page
        // fitted entirely in the viewport without any scrolling.
        automatic = added.count > 3
        return added
    }
}

struct FeedAlbum: Hashable {
    let postID: UUID
    let revision: Int
    let slots: [Int]

    init?(_ post: Post) {
        guard Channel.community.accepts(post), post.video == nil, (1...4).contains(post.images.count),
              post.images.allSatisfy({ (1...4).contains($0) }),
              Set(post.images).count == post.images.count else { return nil }
        postID = post.id
        revision = post.revision
        // Preserve the single cover when an older response omits story metadata.
        slots = post.is_story == false ? post.images : [post.images[0]]
    }

    func path(at index: Int) -> String? {
        guard slots.indices.contains(index) else { return nil }
        return "/posts/\(postID)/images/\(slots[index])"
    }
}
