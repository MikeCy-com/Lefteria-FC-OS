import Foundation

// Compile with FootVers/{FeedData,FeedDestination}.swift. No SwiftUI or session.
@main
struct FeedDestinationChecks {
    static func guides() {
        let guide = FeedGuide.make
        precondition(guide(false, .club, .ready, true, nil)?.actions == [.stadium, .refresh])
        precondition(guide(true, .club, .ready, true, nil)?.actions == [.forYou, .refresh])
        precondition(guide(false, .club, .partial, false, nil)?.actions == [.refresh])
        precondition(guide(false, .club, .failed, true, nil)?.actions == [.retry])
        precondition(guide(false, .club, .ready, false, nil) == nil)
        precondition(guide(false, .club, .ready, true, 20) == nil)
        for channel in [Channel.community, .following, .saved, .reposts, .topics, .tag] {
            for state in FeedGuide.Read.allCases {
                precondition(guide(false, channel, state, true, nil) == nil)
            }
            precondition(guide(true, channel, .idle, true, nil) == nil)
            precondition(guide(true, channel, .ready, false, nil) == nil)
            precondition(guide(true, channel, .ready, true, 20)?.actions == [.more])
            precondition(guide(true, channel, .ready, false, 40)?.actions == [.more])
            for issue in [FeedGuide.Read.failed, .limited] {
                let retry = guide(true, channel, issue, false, 20)
                precondition(retry?.actions == [.retryPage] && retry?.offset == 20)
                precondition(retry != guide(true, channel, issue, false, 40))
                precondition(retry != guide(true, channel, .ready, false, 20))
                precondition(guide(true, channel, issue, true, nil)?.actions == [.retry])
            }
        }
        precondition(guide(true, .community, .ready, true, nil)?.actions == [.explore, .saved, .reposts])
        precondition(guide(true, .saved, .ready, true, nil)?.actions == [.forYou, .reposts])
        precondition(guide(true, .reposts, .ready, true, nil)?.actions == [.forYou, .saved])
        precondition(guide(true, .tag, .ready, true, nil)?.actions == [.explore, .forYou])
        precondition(guide(true, .tag, .changed, true, nil)?.actions == [.refresh])
    }

    static func returns() {
        precondition(FeedDestination.collections(signedIn: false).isEmpty)
        precondition(FeedDestination.collections(signedIn: true) == [.saved, .reposts, .topics])
        var route = FeedRoute()
        let id = UUID()
        let post = FeedPlace(channel: .following, row: .post(id, 3))
        let source = UUID()
        let marker = FeedRowID(source: source, place: post)
        precondition(marker.belongs(to: source, channel: .following))
        precondition(!marker.belongs(to: UUID(), channel: .following))
        precondition(!marker.belongs(to: source, channel: .community))
        precondition(route.move(signedIn: true, from: .following, to: .saved, visible: post) == nil)
        precondition(route.move(signedIn: true, from: .saved, to: .reposts,
                                visible: FeedPlace(channel: .community, row: .post(UUID(), 3))) == nil)
        precondition(route.move(signedIn: true, from: .reposts, to: .topics, visible: nil) == nil)
        precondition(route.move(signedIn: true, from: .topics, to: .tag, visible: nil) == nil)
        precondition(route.root == .following)
        let target = route.move(signedIn: true, from: .tag, to: .following, visible: nil)
        precondition(target == post)
        precondition(post.matches(signedIn: true, channel: .following, row: .post(id, 3)))
        precondition(!post.matches(signedIn: false, channel: .following, row: .post(id, 3)))
        precondition(!post.matches(signedIn: true, channel: .community, row: .post(id, 3)))
        precondition(!post.matches(signedIn: true, channel: .following, row: .post(UUID(), 3)))
        precondition(!post.matches(signedIn: true, channel: .following, row: .post(id, 4)))
        precondition(route.move(signedIn: true, from: .tag, to: .following, visible: nil) == nil)
        route.move(signedIn: true, from: .following, to: .topics, visible: post)
        precondition(route.move(signedIn: true, from: .topics, to: .community, visible: nil) == nil)
        route.move(signedIn: true, from: .community, to: .saved, visible: post)
        precondition(route.move(signedIn: true, from: .saved, to: .community, visible: nil) == nil)
        route.move(signedIn: true, from: .following, to: .reposts, visible: nil)
        precondition(route.root == .following)
        precondition(route.move(signedIn: true, from: .reposts, to: .following, visible: nil) == nil)
        let news = FeedPlace(channel: .club, row: .news("club:photo:42"))
        route.move(signedIn: true, from: .club, to: .tag, visible: news)
        precondition(route.move(signedIn: true, from: .tag, to: .club, visible: nil) == news)
        precondition(news.matches(signedIn: true, channel: .club, row: .news("club:photo:42")))
        precondition(!news.matches(signedIn: true, channel: .club, row: .news("club:event:42")))
        precondition(!news.matches(signedIn: true, channel: .club, row: .news("other:photo:42")))
        route.move(signedIn: true, from: .following, to: .saved, visible: post)
        route = FeedRoute()
        precondition(route.root == .club)
        precondition(route.move(signedIn: true, from: .saved, to: .following, visible: nil) == nil)
        route.move(signedIn: true, from: .following, to: .saved, visible: post)
        precondition(route.move(signedIn: false, from: .saved, to: .following, visible: nil) == nil)
        precondition(route.root == .club)
    }

    static func finder() {
        let menu = FeedTool.menu
        precondition(menu(false, false, true, true, "activity") == [.signIn, .updates])
        precondition(menu(false, true, true, true, "").isEmpty)
        precondition(menu(true, true, true, true, "activity") == [.saved, .reposts, .topics])
        let all = menu(true, false, true, true, "")
        precondition(all == menu(true, false, true, true, "   \t"))
        precondition(all.contains(.signOut) && !all.contains(.signIn))
        for tool in all where tool != .signOut {
            precondition(menu(true, false, true, true, tool.title).contains(tool))
        }
        precondition(menu(true, false, true, true, "  αΚοΛοΥΘΕΙΣ ") == [.topics])
        precondition(menu(true, false, true, true, "ακολουθείσ") == [.topics])
        precondition(menu(true, false, true, true, "μηνυ\u{0301}ματα") == [.inbox])
        precondition(menu(true, false, true, true, "Activity") == [.activity])
        precondition(menu(true, false, true, true, "DISCOVERY") == [.discover])
        precondition(menu(true, false, true, true, "  map  ΛΕΜΕΣΟΣ") == [.world])
        precondition(menu(true, false, true, true, "bookmarks") == [.saved])
        precondition(menu(true, false, true, true, "update") == [.updates])
        precondition(menu(true, false, true, false, "inbox").isEmpty)
        precondition(menu(true, false, false, true, "ΙΣΤΟΡΙΕΣ").isEmpty)
        precondition(menu(true, false, false, false, "Αποσύνδεση").isEmpty)
        precondition(menu(true, false, true, true, "unknown choice").isEmpty)
    }

    static func dockLayout() {
        for item in [FeedDestination.feed, .world, .create, .inbox, .profile, .stadium, .signIn] {
            precondition(!item.caption(nested: false).isEmpty && !item.caption(nested: true).isEmpty)
            precondition(item.active(nested: false) == (item == .feed) && !item.active(nested: true))
        }
        precondition(FeedDestination.feed.caption(nested: false) == "Feed")
        precondition(FeedDestination.feed.caption(nested: true) == "Πίσω στη ροή")
        precondition(FeedDestination.create.caption(nested: true) == "Ανάρτηση")

        // Natural widths include symbol, caption, gap and padding at the current text size.
        let natural: [CGFloat] = [36, 57, 78, 93, 52]
        let ideal = FeedDockFit(natural: natural, available: nil)
        precondition(ideal.widths == [44, 57, 78, 93, 52] && ideal.span == 324)
        precondition(FeedDockFit(natural: natural, available: 324).widths == ideal.widths)
        precondition(FeedDockFit(natural: natural, available: 323).widths == ideal.widths)
        let expanded = FeedDockFit(natural: natural, available: 379)
        precondition(expanded.widths == [55, 68, 89, 104, 63] && expanded.span == 379)
        precondition(FeedDockFit(natural: [25, 30, 30], available: 131).span == 132)
        precondition(FeedDockFit(natural: [65.5, 80, 110, 125, 94], available: 379).span > 379)
        precondition(FeedDockFit(natural: [146, 151, 220, 275, 177], available: 320).widths[3] == 275)
        precondition(FeedDockFit(natural: natural, available: 0).widths == ideal.widths)
        precondition(FeedDockFit(natural: natural, available: .infinity).span == ideal.span)

        let tabs = FeedDestination.dock(signedIn: true, posts: true, messages: true)
        func window(_ width: CGFloat, _ content: CGFloat, nested: Bool = false,
                    items: [FeedDestination]) -> FeedDockWindow {
            FeedDockWindow(viewport: CGSize(width: width, height: 54),
                           content: CGSize(width: content, height: 54), nested: nested, items: items)
        }
        let current = window(240, 410, items: tabs)
        precondition(current == window(240, 410, items: tabs))
        precondition(current != window(225, 410, items: tabs))
        precondition(current != window(240, 420, items: tabs))
        precondition(current != window(240, 410, nested: true, items: tabs))
        precondition(current != window(240, 410, items: [.feed, .stadium, .signIn]))
    }

    static func main() {
        dockLayout()
        finder()
        returns()
        guides()
        for posts in [true, false] {
            for messages in [true, false] {
                let guest = FeedDestination.dock(signedIn: false, posts: posts, messages: messages)
                precondition(guest == [.feed, .stadium, .signIn])
                let member = FeedDestination.dock(signedIn: true, posts: posts, messages: messages)
                precondition(member.contains(.create) == posts && member.contains(.inbox) == messages)
                precondition(member.count == 3 + (posts ? 1 : 0) + (messages ? 1 : 0))
                precondition(member.first == .feed && member[1] == .world && member.last == .profile)
            }
        }
        precondition(FeedDestination.dock(signedIn: true, posts: true, messages: true)
                     == [.feed, .world, .create, .inbox, .profile])
        for channel in Channel.tabs {
            precondition(FeedDestination.root(signedIn: true, selected: channel, previous: .following) == channel)
            for detail in [Channel.saved, .reposts, .topics, .tag] {
                precondition(FeedDestination.root(signedIn: true, selected: detail, previous: channel) == channel)
                precondition(FeedDestination.root(signedIn: false, selected: detail, previous: channel) == .club)
                precondition(FeedDestination.root(signedIn: true, selected: detail, previous: .tag) == .community)
            }
        }
        print("FootVers · dock sizing and captions, guest, tool finder, feature controls, collection routing and fresh-page return passed.")
    }
}
