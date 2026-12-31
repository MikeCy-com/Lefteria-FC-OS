import Foundation

// Compile with FootVers/FeedData.swift. No network, stored session or private media.
@main
struct FeedChecks {
    static func post(id: UUID = UUID(), version: Int = 1, audience: String = "public",
                     state: String = "published", story: Bool? = false, own: Bool = false,
                     marked: Bool? = false, canRepost: Bool? = true, saved: Bool? = false,
                     images: [Int] = [], video: Post.Video? = nil) -> Post {
        Post(id: id, body: "⚽", state: state, revision: version, audience: audience,
             is_story: story, story_active: nil, story_expires_at: nil,
             signals: .init(can_share: false, saved: saved, can_repost: canRepost, reposted: marked),
             own: own, author: .init(display_name: "Δοκιμή", member_id: nil), images: images,
             video: video, liked: false, likes_count: 0)
    }

    static func main() throws {
        precondition(Channel.tabs == [.club, .community, .following])
        precondition(Channel.club.path(offset: 0) == nil)
        precondition(Channel.saved.path(offset: 0) == "/feed?view=saved&offset=0")
        precondition(Channel.reposts.path(offset: 20) == "/feed?view=reposts&offset=20")
        precondition(Channel.community.path(offset: -1) == nil && Channel.community.path(offset: 10_001) == nil)
        let legacy = Data("""
        {"items":[{"id":"52d952da-7d32-4363-a85b-126dad18dfa2","body":"","state":"published",
        "revision":1,"audience":"public","own":false,"author":{"display_name":"Δοκιμή"},
        "images":[2,1],"liked":false,"likes_count":1}],"next_offset":null}
        """.utf8)
        let first = try JSONDecoder().decode(SocialFeed.self, from: legacy).items[0]
        precondition(Channel.community.accepts(first) && !Channel.saved.accepts(first))
        precondition(FeedAlbum(first)?.slots == [2] && !first.reportable)
        precondition(FeedMark.repost.change(for: first, canPost: true) == nil)
        marks()
        paging()
        photos()
        print("FootVers · Feed collections, receipts, controls, paging and image order passed.")
    }

    static func marks() {
        let save = FeedMark.save, repost = FeedMark.repost
        let source = post()
        let added = post(id: source.id, marked: true, canRepost: false)
        precondition(save.change(for: source, canPost: false) == true)
        precondition(save.change(for: post(saved: nil), canPost: true) == nil)
        precondition(save.change(for: post(saved: true), canPost: false) == false)
        precondition(repost.change(for: source, canPost: true) == true)
        precondition(repost.change(for: source, canPost: false) == nil)
        precondition(repost.change(for: added, canPost: false) == false)
        precondition(repost.confirms(added, for: source, enabled: true))
        precondition(repost.confirms(source, for: added, enabled: false))
        precondition(Channel.reposts.accepts(added) && !Channel.reposts.accepts(source))
        precondition(Channel.saved.accepts(post(audience: "friends", saved: true)))
        for invalid in [post(version: 0), post(audience: "private"), post(story: true), post(story: nil),
                        post(state: "draft"), post(state: "pending")] {
            precondition(save.change(for: invalid, canPost: true) == nil)
            precondition(repost.change(for: invalid, canPost: true) == nil)
        }
        for invalid in [post(own: true), post(own: true, marked: true), post(audience: "followers"),
                        post(audience: "friends", marked: true), post(marked: nil),
                        post(canRepost: false), post(canRepost: nil)] {
            precondition(repost.change(for: invalid, canPost: true) == nil)
        }
        for receipt in [post(saved: true), post(id: source.id, version: 2, saved: true),
                        post(id: source.id, audience: "friends", saved: true), post(id: source.id, own: true, saved: true),
                        post(id: source.id, story: true, saved: true), post(id: source.id, saved: nil), source] {
            precondition(!save.confirms(receipt, for: source, enabled: true))
        }
        let receipt = post(id: source.id, saved: true)
        precondition(save.confirms(receipt, for: source, enabled: true))
        precondition(save.confirms(source, for: receipt, enabled: false) && !Channel.saved.accepts(source))
    }

    static func paging() {
        let items = (0..<20).map { _ in post(saved: true) }
        var cursor = FeedPaging()
        let first = SocialFeed(items: items, next_offset: 20)
        precondition(cursor.additions(first, to: [], channel: .saved, offset: 0)?.count == 20)
        precondition(cursor.takeOffset(near: items[2].id, posts: items) == nil)
        precondition(cursor.takeOffset(near: items[17].id, posts: items) == 20)
        precondition(cursor.takeOffset(near: items[19].id, posts: items) == nil)
        precondition(cursor.takeOffset(near: nil, posts: items) == 20)
        // Retry the same read manually. No automatic replay even if rows reappear.
        precondition(cursor.next == 20 && cursor.takeOffset(near: items[18].id, posts: items) == nil)
        precondition(cursor.takeOffset(near: nil, posts: items) == 20)
        let overlap = SocialFeed(items: items, next_offset: 40)
        precondition(cursor.additions(overlap, to: items, channel: .saved, offset: 20)?.isEmpty == true)
        precondition(cursor.takeOffset(near: items[19].id, posts: items) == nil)
        precondition(cursor.next == 40 && cursor.takeOffset(near: nil, posts: items) == 40)
        let last = SocialFeed(items: [items[19], post(saved: true)], next_offset: nil)
        precondition(cursor.additions(last, to: items, channel: .saved, offset: 40)?.count == 1)
        precondition(cursor.next == nil)
        cursor = FeedPaging()
        for bad in [SocialFeed(items: [post(saved: true)], next_offset: 20),
                    SocialFeed(items: items, next_offset: 0), SocialFeed(items: items, next_offset: 30),
                    SocialFeed(items: items, next_offset: 10_001), SocialFeed(items: items + [items[0]], next_offset: nil),
                    SocialFeed(items: [post()], next_offset: nil),
                    SocialFeed(items: [items[0], post(id: items[0].id, version: 2, saved: true)], next_offset: nil)] {
            precondition(cursor.additions(bad, to: [], channel: .saved, offset: 0) == nil && cursor.next == nil)
        }
        precondition(cursor.additions(last, to: [], channel: .saved, offset: 20) == nil)
        precondition(cursor.additions(first, to: [], channel: .reposts, offset: 0) == nil)
        precondition(cursor.additions(SocialFeed(items: [], next_offset: nil), to: [], channel: .saved, offset: 0)?.isEmpty == true)
    }

    static func photos() {
        let source = post(images: [3, 1, 4, 2])
        guard let album = FeedAlbum(source) else { fatalError("Expected a complete album") }
        precondition(album.slots == [3, 1, 4, 2])
        precondition(album.path(at: 2) == "/posts/\(source.id)/images/4")
        precondition(album.path(at: -1) == nil && album.path(at: 4) == nil)
        precondition(FeedAlbum(post(id: source.id, version: 2, images: source.images)) != album)
        for slots in [[], [0], [1, 5], [2, 2], [1, 2, 3, 4, 1]] {
            precondition(FeedAlbum(post(images: slots)) == nil)
        }
        precondition(FeedAlbum(post(story: true, images: [1])) == nil)
        precondition(FeedAlbum(post(images: [1], video: .init(id: UUID(), state: "ready"))) == nil)
    }
}
