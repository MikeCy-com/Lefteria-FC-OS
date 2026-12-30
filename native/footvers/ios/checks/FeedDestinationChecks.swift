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

    static func main() {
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
        print("FootVers · guest, feature controls and channel return passed.")
    }
}
