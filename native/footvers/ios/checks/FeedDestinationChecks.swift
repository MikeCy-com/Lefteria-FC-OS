// Compile with FootVers/{FeedData,FeedDestination}.swift. No SwiftUI or session.
@main
struct FeedDestinationChecks {
    static func main() {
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
