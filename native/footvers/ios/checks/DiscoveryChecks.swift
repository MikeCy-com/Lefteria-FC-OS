import Foundation

// Compile with FootVers/{FeedData,DiscoveryData}.swift. No network or private media.
@main
struct DiscoveryChecks {
    static let member = UUID()
    static let postID = UUID()
    static let ready = Post.Video(id: UUID(), state: "ready")
    static let zero = UUID(uuidString: "00000000-0000-0000-0000-000000000000")!

    static func row(_ id: UUID = postID, author: UUID? = member, revision: Int = 1, story: Bool? = false,
                    audience: String = "friends", state: String = "published", own: Bool = false,
                    images: [Int] = [], video: Post.Video? = ready) -> Post {
        Post(id: id, body: "⚽", state: state, revision: revision, audience: audience,
             is_story: story, story_active: nil, story_expires_at: nil, signals: nil,
             own: own, author: .init(display_name: "Δοκιμή", member_id: author),
             images: images, video: video, liked: false, likes_count: 0)
    }

    static func topics() {
        precondition(Channel.topic(" #ΛΕΜΕΣΟΣ ") == "λεμεσοσ")
        precondition(TopicPreferences.matches("ποδόσφαιρο", query: "#ΠΟΔΟΣ"))
        precondition(TopicPreferences.matches("λίγκα_1", query: "ιγκα_1"))
        precondition(TopicPreferences.matches("club", query: "#"))
        precondition(!TopicPreferences.matches("ποδόσφαιρο", query: "γήπεδο"))
        precondition(!TopicPreferences.matches("goal", query: "a/b"))
        precondition(Channel.topic("Α\u{301}λφα_2") == "άλφα_2")
        precondition(Channel.topic("Football_24") == "football_24")
        precondition(Channel.topic(String(repeating: "α", count: 64)) != nil)
        for tag in ["", "#", "a&offset=0", "##goal", "δύο λέξεις", "a\nb", String(repeating: "a", count: 65)] {
            precondition(Channel.topic(tag) == nil)
        }
        let url = Channel.tag.path(offset: 20, tag: "μπάλα")
        let parts = URLComponents(string: url!)
        precondition(parts?.queryItems?.map(\.value) == ["tag", "20", "μπάλα"])
        precondition(Channel.tag.path(offset: 0) == nil)
        precondition(Channel.tag.path(offset: 0, tag: "x&view=saved") == nil)
        precondition(Channel.topics.path(offset: 0) == "/feed?view=topics&offset=0")
        precondition(Channel.topics.path(offset: 0, tag: "fan") == nil)
        precondition(!Channel.topics.accepts(row(story: nil)) && !Channel.tag.accepts(row(story: true)))
        precondition(TopicList(tags: ["x", "y"]).valid)
        precondition(!TopicList(tags: Array(repeating: "x", count: 2)).valid)
        precondition(!TopicList(tags: (0...8).map(String.init)).valid)
        let current = TopicPreferences(revision: 4, followed: ["one", "two"], muted: ["three"])
        let follow = current.applying(.follow, to: "three")
        precondition(follow == TopicPreferences(revision: 5, followed: ["three", "one", "two"], muted: []))
        precondition(follow != current)
        let muted = follow?.applying(.mute, to: "two")
        precondition(muted == TopicPreferences(revision: 6, followed: ["three", "one"], muted: ["two"]))
        precondition(muted?.applying(.clear, to: "two") == TopicPreferences(revision: 7, followed: ["three", "one"], muted: []))
        let full = TopicPreferences(revision: 1, followed: (0..<50).map(String.init), muted: [])
        precondition(full.valid && full.applying(.follow, to: "extra") == nil)
        precondition(!TopicPreferences(revision: 0, followed: ["a"], muted: ["a"]).valid)
        precondition(TopicPreferences(revision: Int(Int32.max), followed: [], muted: []).applying(.follow, to: "a") == nil)
        precondition(current.applying(.mute, to: "a/b") == nil)
    }

    static func clips() {
        let reference = ClipReference(row())!
        precondition(reference.content == "/posts/\(postID)/video/\(ready.id)/content")
        precondition(reference.matches(row()))
        for changed in [row(UUID()), row(revision: 2), row(author: UUID()), row(own: true),
                        row(audience: "public"), row(video: .init(id: UUID(), state: "ready"))] {
            precondition(!reference.matches(changed))
        }
        let invalid = [row(zero), row(author: zero), row(video: .init(id: zero, state: "ready")),
                       row(video: .init(id: UUID(), state: "processing")), row(video: nil), row(images: [1]),
                       row(state: "draft"), row(revision: 0), row(story: true), row(story: nil), row(audience: "private")]
        for item in invalid {
            precondition(ClipReference(item) == nil && !reference.matches(item))
        }
        precondition(ClipPages.channels == [.community, .following, .topics] && ClipPages.scanLimit == 3)
        let source = UUID()
        let loaded = [row(UUID()), row(UUID(), video: nil), row()]
        let launch = ClipLaunch(feedID: source, channel: .following, selected: reference, loaded: loaded, next: 20)!
        precondition(launch.channel == .following && launch.feedID == source)
        precondition(launch.position == 1 && launch.pages.references[launch.position] == reference)
        precondition(launch.pages.next == 20 && launch.pages.references.count == 2)
        for channel in [Channel.club, .saved, .reposts, .tag] {
            precondition(ClipLaunch(feedID: source, channel: channel, selected: reference, loaded: loaded, next: nil) == nil)
        }
        for stale in [[row(revision: 2)], [row(author: UUID())], [row(story: true)], [row(), row()]] {
            precondition(ClipLaunch(feedID: source, channel: .topics, selected: reference, loaded: stale, next: nil) == nil)
        }
        precondition(ClipLaunch(feedID: source, channel: .community, selected: reference, loaded: loaded, next: 21) == nil)
        precondition(ClipLaunch(feedID: source, channel: .topics).pages.next == 0)
        precondition(ClipLaunch(feedID: source, channel: .club).channel == .community)
        var pages = ClipPages()
        let text = (0..<20).map { _ in row(UUID(), video: nil) }
        precondition(!pages.append(.init(items: text, next_offset: 21), offset: 0))
        precondition(!pages.append(.init(items: [row()], next_offset: 20), offset: 0))
        precondition(!pages.append(.init(items: text + [row()], next_offset: nil), offset: 0))
        for offset in [0,20,40] {
            precondition(pages.append(.init(items: text, next_offset: offset + 20), offset: offset))
        }
        precondition(pages.next == 60 && pages.references.isEmpty)
        precondition(!pages.append(.init(items: [row()], next_offset: nil), offset: 40))
        precondition(!pages.append(.init(items: [row(), row(revision: 2)], next_offset: nil), offset: 60))
        precondition(pages.next == 60 && pages.references.isEmpty)
        precondition(pages.append(.init(items: invalid + [row(), row()], next_offset: nil), offset: 60))
        precondition(pages.references == [reference] && pages.next == nil)
    }

    static func profiles() {
        let gallery = row(images: [4,1], video: nil)
        precondition(ProfileFilter.images.shows(gallery, member: member))
        precondition(ProfileFilter.clips.shows(row(), member: member))
        precondition(!ProfileFilter.images.shows(row(), member: member))
        precondition(!ProfileFilter.clips.shows(gallery, member: member))
        precondition(!ProfileFilter.images.shows(row(images: [1,1], video: nil), member: member))
        for invalid in [row(author: nil), row(author: UUID()), row(own: true), row(story: true), row(state: "draft")] {
            precondition(ProfileFilter.allCases.allSatisfy { !$0.shows(invalid, member: member) })
        }
    }

    static func messages() throws {
        func note(_ id: Int64, outgoing: Bool = true, shared: Bool = false) -> Note {
            Note(number: id, created_at: "2026-12-25T13:05:00Z", outgoing: outgoing, body: "Γεια",
                 attachment: shared ? .init(kind: "post", available: true) : nil)
        }
        let full = String(repeating:"😀",count:500)
        precondition(MessageForm.ready(full) && !MessageForm.ready(full+"α"))
        precondition(!MessageForm.ready("  \n\u{a0}") && MessageForm.ready("",optional:true))
        precondition(!MessageForm.ready(full+"x",optional:true))
        precondition(MessageForm.matches("Αγώνας στην Πάφο",query:"παφο αγωνας"))
        precondition(!MessageForm.matches("Αγώνας στην Πάφο",query:"παφο Λευκωσία"))
        let attempt = MessageAttempt(text: "Γεια", latest: 7)
        let page = History(items: [note(7, outgoing: false), note(8)], next_before: nil)
        precondition(page.confirms(text: attempt.text, after: attempt.latest))
        precondition(!page.confirms(text: "Άλλο", after: 7) && !page.confirms(text: "Γεια", after: 8))
        precondition(!page.valid(before: 8) && page.valid(before: 9))
        for stale in [[note(0)], [note(8), note(8)], [note(9), note(8)], [note(8, outgoing: false)],
                      [note(8, shared: true)]] {
            precondition(!History(items: stale, next_before: nil).confirms(text: "Γεια", after: 7))
        }
        let older = (1...30).map { note(Int64($0)) }
        precondition(History(items: older, next_before: 1).valid(before: 31))
        precondition(!History(items: older, next_before: 2).valid(before: 31))
        precondition(!History(items: older + [note(31)], next_before: nil).valid(before: nil))
        let receipt = try JSONDecoder().decode(MessageReceipt.self, from: Data("""
        {"client_id":"\(attempt.id)","member_id":"\(member)","number":19}
        """.utf8))
        precondition(receipt.confirms(attempt: attempt.id, recipient: member))
        precondition(!receipt.confirms(attempt: UUID(), recipient: member))
        precondition(!receipt.confirms(attempt: attempt.id, recipient: UUID()))
    }

    static func transport() {
        precondition(ClipTime.label(0) == "0:00")
        precondition(ClipTime.label(59.999) == "0:59" && ClipTime.label(60) == "1:00")
        precondition(ClipTime.label(125.1) == "2:05" && ClipTime.label(3600) == "60:00")
        for invalid in [Double.nan, .infinity, -.infinity, .greatestFiniteMagnitude, -1] {
            precondition(ClipTime.label(invalid) == "--:--")
            precondition(ClipTime.seek(0, duration: invalid) == nil)
        }
        precondition(ClipTime.seek(0, duration: 0) == nil)
        precondition(ClipTime.seek(.nan, duration: 10) == nil)
        precondition(ClipTime.seek(.infinity, duration: 10) == nil)
        precondition(ClipTime.seek(2 - 5, duration: 10) == 0)
        precondition(ClipTime.seek(2 + 5, duration: 10) == 7)
        precondition(ClipTime.seek(9 + 5, duration: 10) == 9.9)
        precondition(ClipTime.seek(10, duration: 10)! < 10)
        precondition(ClipTime.seek(1, duration: 0.06) == 0)
    }

    @MainActor static func playback() async {
        let playback = PlaybackLease()
        var stops: [String] = []
        var pending: Task<Bool, Never>?
        let first = playback.claim {
            stops.append("pending")
            pending?.cancel()
        }
        pending = Task { @MainActor in
            // A transfer can still return bytes after cancellation.
            await Task.yield()
            return playback.owns(first)
        }
        let second = playback.claim { stops.append("inline") }
        precondition(pending?.isCancelled == true && stops == ["pending"])
        let mayPlay = await pending!.value
        precondition(!mayPlay && playback.owns(second))
        playback.release(first)
        precondition(playback.owns(second) && stops == ["pending"])
        let screen = playback.claim { stops.append("screen") }
        precondition(!playback.owns(second) && playback.owns(screen))
        precondition(stops == ["pending", "inline"])
        playback.release(second)
        playback.release(screen)
        playback.release(screen)
        precondition(!playback.owns(screen) && !playback.owns(nil))
        precondition(stops == ["pending", "inline", "screen"])
    }

    static func contacts() {
        let applied = ContactQuery(" Νίκος ")!.next!
        precondition(applied.number == 2 && applied.offset == 20 && applied.matches("Νίκος"))
        precondition(!applied.matches("Μαρία") && applied.next?.offset == 40)
        precondition(applied.previous?.number == 1 && applied.previous?.previous == nil)
        precondition(ContactQuery(String(repeating: "🏆", count: 31)) == nil)
        precondition(ContactQuery("  ") == .all && applied.text == "Νίκος")
        let person = Friend(member_id: member, name: "Νίκος", handle: "nikos")
        let other = Friend(member_id: UUID(), name: "Νίκος", handle: "nikos")
        let renamed = Friend(member_id: member, name: "Νίκος", handle: "new")
        let one = FriendPage(enabled: true, items: [person], next_offset: nil)
        precondition(one.contains(person) && !one.contains(other) && !one.contains(renamed))
        precondition(!FriendPage(enabled: false, items: [person], next_offset: nil).contains(person))
        precondition(!FriendPage(enabled: true, items: [person, person], next_offset: nil).valid(at: 0))
        precondition(!FriendPage(enabled: true, items: [person], next_offset: 20).valid(at: 0))
        let invalid = Friend(member_id: zero, name: "Νίκος", handle: "nikos")
        precondition(!FriendPage(enabled: true, items: [invalid], next_offset: nil).valid(at: 0))
        let ids = (0..<20).map { Friend(member_id: UUID(), name: "Όνομα", handle: "fan\($0)") }
        let full = FriendPage(enabled: true, items: ids, next_offset: 40)
        precondition(full.valid(at: applied.offset) && !full.valid(at: 0) && !full.valid(at: 40))
        let similar = (0..<20).map { Friend(member_id: UUID(), name: "Νίκος", handle: "nikos\($0)") }
        let partial = FriendPage(enabled: true, items: similar, next_offset: 20)
        precondition(partial.recipientCheck(person, selection: applied) == .checkSelection)
        precondition(partial.recipientCheck(person, selection: .all) == .checkSelection)
        precondition(partial.recipientCheck(person, selection: ContactQuery("nikos")?.next) == .checkSelection)
        precondition(partial.recipientCheck(person, selection: nil) == .denied)
        precondition(partial.recipientCheck(person, selection: ContactQuery("NIKOS")) == .denied)
        precondition(partial.recipientCheck(similar[0], selection: applied) == .verified)
        let changed = Friend(member_id: similar[0].id, name: "Νίκος", handle: "nikos")
        let collision = Friend(member_id: member, name: "Νίκος", handle: similar[0].handle)
        precondition(partial.recipientCheck(changed, selection: applied) == .denied)
        precondition(partial.recipientCheck(collision, selection: applied) == .denied)
        precondition(FriendPage(enabled: true, items: similar, next_offset: nil).recipientCheck(person, selection: applied) == .denied)
        precondition(FriendPage(enabled: false, items: similar, next_offset: 20).recipientCheck(person, selection: applied) == .denied)
        precondition(full.recipientCheck(person, selection: applied) == .denied)
        let recovered = FriendPage(enabled: true, items: [person] + similar.dropFirst(), next_offset: 40)
        precondition(recovered.contains(person, at: applied.offset) && !recovered.contains(person, at: 0))
        precondition(!recovered.contains(other, at: applied.offset) && !recovered.contains(renamed, at: applied.offset))
        precondition(!FriendPage(enabled: true, items: ids, next_offset: 10020).valid(at: 10000))
        precondition(!FriendPage(enabled: true, items: ids + [person], next_offset: nil).valid(at: 0))
        precondition(MessageExit(draft: "", attempted: false) == .leave)
        precondition(MessageExit(draft: "Γεια", attempted: false) == .discard)
        precondition(MessageExit(draft: "", attempted: true) == .uncertain)
        precondition(MessageExit(draft: "Γεια", attempted: true) == .uncertain)
    }

    static func main() async throws {
        contacts()
        await playback()
        transport()
        topics()
        clips()
        profiles()
        try messages()
        print("FootVers · Discovery, exclusive playback, clip eligibility and paging, author filtering, message receipts passed.")
    }
}
