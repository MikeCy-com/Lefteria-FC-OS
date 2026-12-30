/// Only the feed is a root. The other destinations open over it and retain its channel.
enum FeedDestination: String {
    case feed = "Feed", world = "Χάρτης", create = "Ανάρτηση", inbox = "Μηνύματα"
    case profile = "Προφίλ", stadium = "Γήπεδο", signIn = "Σύνδεση"

    static func dock(signedIn: Bool, posts: Bool, messages: Bool) -> [Self] {
        guard signedIn else { return [.feed, .stadium, .signIn] }
        var result: [Self] = [.feed, .world]
        if posts { result.append(.create) }
        if messages { result.append(.inbox) }
        result.append(.profile)
        return result
    }

    static func root(signedIn: Bool, selected: Channel, previous: Channel) -> Channel {
        guard signedIn else { return .club }
        if Channel.tabs.contains(selected) { return selected }
        return Channel.tabs.contains(previous) ? previous : .community
    }
}
