import Foundation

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

    static func collections(signedIn: Bool) -> [Channel] {
        signedIn ? [.saved, .reposts, .topics] : []
    }

    static func root(signedIn: Bool, selected: Channel, previous: Channel) -> Channel {
        guard signedIn else { return .club }
        if Channel.tabs.contains(selected) { return selected }
        return Channel.tabs.contains(previous) ? previous : .community
    }
}

/// Only a composite public key or a specific member post revision survives a detour.
struct FeedPlace: Hashable {
    enum Row: Hashable { case news(String), post(UUID, Int) }
    let channel: Channel
    let row: Row

    func matches(signedIn: Bool, channel: Channel, row: Row) -> Bool {
        guard signedIn, self.channel == channel, self.row == row else { return false }
        switch row {
        case .news(let key): return channel == .club && !key.isEmpty
        case .post(_, let revision): return channel != .club && revision > 0
        }
    }
}

/// Only live rows have a scroll ID. A saved place never carries its old feed ID.
struct FeedRowID: Hashable {
    let source: UUID
    let place: FeedPlace

    func belongs(to source: UUID, channel: Channel) -> Bool {
        self.source == source && place.channel == channel && Channel.tabs.contains(channel)
    }
}

struct FeedRoute {
    private(set) var root = Channel.club
    private var origin: FeedPlace?

    // Consume on the first attempt. A retry or later page cannot move the reader.
    @discardableResult
    mutating func move(signedIn: Bool, from: Channel, to: Channel, visible: FeedPlace?) -> FeedPlace? {
        guard signedIn else { self = FeedRoute(); return nil }
        if !Channel.tabs.contains(to) {
            if Channel.tabs.contains(from) {
                root = FeedDestination.root(signedIn: true, selected: from, previous: root)
                origin = visible?.channel == root ? visible : nil
            }
            return nil
        }
        let returning = !Channel.tabs.contains(from) && to == root ? origin : nil
        root = to
        origin = nil
        return returning
    }
}

/// Feed actions depend on a validated read, never on a generic post or login notice.
struct FeedGuide: Equatable {
    enum Read: CaseIterable { case idle, ready, partial, failed, limited, changed }
    enum Step: String {
        case refresh = "Ανανέωση", retry = "Δοκίμασε ξανά", more = "Περισσότερα", retryPage = "Συνέχεια φόρτωσης"
        case stadium = "Γήπεδο 3D", explore = "Εξερεύνηση", forYou = "Για εσένα"
        case saved = "Αποθηκευμένα", reposts = "Αναδημοσιεύσεις"
    }

    let offset: Int?
    let title, detail: String
    let actions: [Step]

    private init(_ title: String, _ detail: String, _ actions: [Step], offset: Int? = nil) {
        self.title = title
        self.detail = detail
        self.actions = actions
        self.offset = offset
    }

    static func make(signedIn: Bool, channel: Channel, state: Read, empty: Bool, next: Int?) -> Self? {
        guard state != .idle, signedIn || channel == .club else { return nil }
        if let next, channel == .club || next <= 0 { return nil }
        if state == .failed || state == .limited {
            let title = next != nil ? "Δεν φορτώθηκε η επόμενη σελίδα"
                : channel == .club ? "Δεν φορτώθηκαν τα νέα" : "Δεν φορτώθηκαν οι αναρτήσεις"
            let detail = state == .limited ? "Περίμενε λίγο πριν δοκιμάσεις ξανά."
                : "Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά."
            return Self(title, detail, [next == nil ? .retry : .retryPage], offset: next)
        }
        if state == .changed {
            return Self("Η ροή άλλαξε", "Ανανέωσε για να δεις τις διαθέσιμες αναρτήσεις.", [.refresh])
        }
        if state == .partial {
            return Self("Λείπουν κάποια νέα", "Δοκίμασε να τα φορτώσεις ξανά σε λίγο.", [.refresh])
        }
        if let next {
            return Self(empty ? "Υπάρχουν κι άλλες σελίδες" : "",
                        empty ? "Συνέχισε για να δεις αν υπάρχουν διαθέσιμες αναρτήσεις." : "", [.more], offset: next)
        }
        guard empty else { return nil }
        switch channel {
        case .club:
            return Self("Δεν υπάρχουν νέα αυτή τη στιγμή", "Εδώ θα βρεις τις ανακοινώσεις του συλλόγου.",
                        [signedIn ? .forYou : .stadium, .refresh])
        case .community:
            return Self("Δεν υπάρχουν προτάσεις ακόμη", "Ανακάλυψε θέματα ή άνοιξε τις συλλογές σου.",
                        [.explore, .saved, .reposts])
        case .saved:
            return Self("Δεν υπάρχουν αποθηκευμένες αναρτήσεις", channel.empty, [.forYou, .reposts])
        case .reposts:
            return Self("Καμία διαθέσιμη αναδημοσίευση", channel.empty, [.forYou, .saved])
        case .following:
            return Self("Δεν υπάρχει κάτι νέο", "Δες άλλα θέματα ή αναρτήσεις που προτείνουμε για εσένα.",
                        [.explore, .forYou])
        case .topics, .tag:
            return Self("Δεν βρέθηκαν αναρτήσεις", "Δοκίμασε άλλο θέμα στην Εξερεύνηση.", [.explore, .forYou])
        }
    }
}
