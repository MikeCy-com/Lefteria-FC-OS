import SwiftUI

extension FeedTool {
    var destination: MemberPanel? {
        switch self {
        case .activity: return .activity
        case .profile: return .profile
        case .pages: return .pages
        case .stories: return .stories
        case .inbox: return .inbox
        case .world: return .world
        case .predictions: return .predictions
        case .saved, .reposts, .topics, .alerts, .discover, .updates, .signIn, .signOut: return nil
        }
    }

    var symbol: String {
        switch self {
        case .discover: return "magnifyingglass"
        case .activity: return "bell"
        case .updates: return "arrow.triangle.2.circlepath"
        case .profile: return "person.crop.circle"
        case .pages: return "person.3.fill"
        case .stories: return "circle.dotted"
        case .inbox: return "bubble.left.and.bubble.right"
        case .world: return "map"
        case .predictions: return "soccerball"
        case .saved: return "bookmark.fill"
        case .reposts: return "arrow.2.squarepath"
        case .topics: return "number"
        case .alerts: return "bell.badge"
        case .signIn: return "person.crop.circle"
        case .signOut: return "rectangle.portrait.and.arrow.right"
        }
    }

    func available(signedIn: Bool, features: FeatureSettings?) -> Bool {
        // App Store checks stay in their own inline control.
        self != .updates && available(signedIn: signedIn, stories: features?.stories == true,
                                      messages: features?.messages == true)
    }
}

struct FeedMenuSession {
    let account: String?
    let source: UUID
    let collectionsOnly: Bool
    var pending: FeedTool?
}

@MainActor
struct MemberTools: View {
    @ObservedObject var model: StreamModel
    @ObservedObject var updates: AppStoreUpdates
    let session: FeedMenuSession
    let select: (FeedTool) -> Void
    @Environment(\.dismiss) private var close
    @Environment(\.scenePhase) private var phase
    @State private var query = ""
    @FocusState private var editing: Bool

    private var current: Bool {
        phase == .active && model.token == session.account && model.feedID == session.source
    }

    private var visibleTools: [FeedTool] {
        FeedTool.menu(signedIn: session.account != nil, collectionsOnly: session.collectionsOnly,
                      stories: model.features?.stories == true, messages: model.features?.messages == true,
                      query: query)
    }

    private var finder: some View {
        HStack(spacing: 8) {
            Image(systemName: "magnifyingglass").foregroundStyle(feedAccent).accessibilityHidden(true)
            TextField("Αναζήτηση στο μενού", text: $query)
                .textInputAutocapitalization(.never).autocorrectionDisabled()
                .submitLabel(.done).focused($editing)
                .onSubmit { editing = false }
                .accessibilityLabel("Αναζήτηση στο μενού")
            if !query.isEmpty {
                Button { query = "" } label: {
                    Image(systemName: "xmark.circle.fill").font(.title3)
                        .frame(width: 44, height: 44).contentShape(Rectangle())
                }.accessibilityLabel("Καθαρισμός αναζήτησης")
            }
        }
        .padding(.leading, 14).padding(.trailing, 4)
        .frame(minHeight: 48)
        .background(Color(white: 35 / 255), in: RoundedRectangle(cornerRadius: 18))
        .padding(.horizontal, 16).padding(.vertical, 8)
    }

    private func action(_ tool: FeedTool) -> some View {
        let selected = tool.collection == model.channel
        return Button(role: tool == .signOut ? .destructive : nil) {
            guard current, !model.busy, visibleTools.contains(tool) else { return }
            select(tool)
        } label: {
            HStack {
                Label(tool.title, systemImage: tool.symbol)
                Spacer()
                if selected { Image(systemName: "checkmark").accessibilityHidden(true) }
            }.frame(minHeight: 44).contentShape(Rectangle())
        }.accessibilityAddTraits(selected ? .isSelected : [])
    }

    @ViewBuilder private func group(_ title: String, _ tools: [FeedTool], matching results: [FeedTool]) -> some View {
        let matches = tools.filter { results.contains($0) }
        if !matches.isEmpty {
            Section(title) {
                ForEach(matches, id: \.self) { action($0) }
            }
        }
    }

    private func tools(_ results: [FeedTool]) -> some View {
        List {
            if results.isEmpty {
                VStack(alignment: .leading, spacing: 8) {
                    Text("Δεν βρέθηκαν επιλογές").font(.headline)
                    Text("Δοκίμασε άλλη λέξη ή καθάρισε την αναζήτηση.").foregroundStyle(.secondary)
                }.padding(.vertical, 12).accessibilityElement(children: .combine)
            } else if session.collectionsOnly {
                Section { ForEach(results, id: \.self) { action($0) } }
            } else if session.account == nil {
                Section {
                    action(.signIn)
                } footer: {
                    Text("Συνδέσου για αναρτήσεις, ομάδες και επιχειρήσεις.")
                }
            } else {
                group("Συλλογές", [.saved, .reposts, .topics], matching: results)
                group("Κοινότητα", [.discover, .activity, .pages, .stories, .inbox, .world, .predictions], matching: results)
                group("Λογαριασμός", [.profile, .alerts], matching: results)
            }
            if results.contains(.updates) {
                Section("Εφαρμογή") {
                    AppStoreUpdateAction(updates: updates, name: "FootVers")
                    if updates.hasNotice {
                        AppStoreUpdatePanel(updates: updates, name: "FootVers", accent: gold)
                    }
                }
            }
            if results.contains(.signOut) { Section { action(.signOut) } }
        }
        .scrollDismissesKeyboard(.interactively)
        .onChange(of: results.isEmpty) { _, empty in
            if empty && current { UIAccessibility.post(notification: .announcement, argument: "Δεν βρέθηκαν επιλογές") }
        }
    }

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                if session.account != nil && !session.collectionsOnly { finder }
                tools(visibleTools)
            }
            .navigationTitle(session.collectionsOnly ? "Συλλογές" : "Μενού FootVers")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Κλείσιμο") { close() } }
            }
            .disabled(!current || model.busy)
        }
        .tint(gold)
        .privacySensitive()
        .overlay {
            if !current { Color.black.ignoresSafeArea() }
        }
        .presentationBackgroundInteraction(.disabled)
        .presentationDetents([session.collectionsOnly ? .height(310) : .fraction(0.82), .large])
        .presentationDragIndicator(.visible)
    }
}

private let feedAccent = Color(red: 112 / 255, green: 1, blue: 40 / 255) // Stadium lime

struct FeedHeader: View {
    let signedIn: Bool
    let activity, discover, menu: () -> Void

    private var branding: some View {
        HStack(spacing: 4) {
            Image("FootVersLogo").resizable().scaledToFit().frame(width: 58, height: 50)
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 4) {
                    Image("Crest").resizable().scaledToFit().frame(width: 22, height: 22)
                    Text("powered by\nΛΕΥΤΕΡΙΑ FC").font(.caption).foregroundStyle(gold).fixedSize()
                }
                Image("Crest").resizable().scaledToFit().frame(width: 22, height: 22)
                Color.clear.frame(width: 0, height: 0)
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel("FootVers · ΛΕΥΤΕΡΙΑ FC")
    }

    private func icon(_ label: String, _ symbol: String, _ perform: @escaping () -> Void) -> some View {
        Button(action: perform) {
            Image(systemName: symbol).font(.system(size: 20, weight: .medium))
                .frame(width: 44, height: 44).contentShape(Rectangle())
        }.foregroundStyle(.white).accessibilityLabel(label)
    }

    var body: some View {
        HStack(spacing: 4) {
            branding
            Spacer(minLength: 0)
            if signedIn {
                icon("Εξερεύνηση", "magnifyingglass", discover)
                icon("Δραστηριότητα", "bell", activity)
            }
            icon("Μενού FootVers", "line.3.horizontal", menu)
                .accessibilityHint("Επιλογές λογαριασμού και έλεγχος για ενημέρωση")
        }
        .padding(.horizontal, 12).padding(.vertical, 4)
    }
}

// Lazy stacks prefetch offscreen cards. Use the actual viewport and choose
// the first visible content row, ignoring ads, notices and the stadium.
struct FirstVisibleRow: PreferenceKey {
    static var defaultValue: FeedRowID? { nil }
    static func reduce(value: inout FeedRowID?, nextValue: () -> FeedRowID?) {
        if value == nil { value = nextValue() }
    }
}

extension View {
    func feedRow(_ row: FeedRowID, tracking: Bool) -> some View {
        background {
            if tracking {
                GeometryReader { proxy in
                    if let viewport = proxy.bounds(of: .scrollView),
                       CGRect(origin: .zero, size: proxy.size).intersection(viewport).height > 0 {
                        Color.clear.preference(key: FirstVisibleRow.self, value: row)
                    }
                }.allowsHitTesting(false)
            }
        }.id(row)
    }
}

/// The shortcut stays in reach even when the channel strip scrolls.
struct FeedCollectionsButton: View {
    let selected: Bool
    let open: () -> Void
    @Environment(\.horizontalSizeClass) private var width
    @Environment(\.dynamicTypeSize) private var type

    var body: some View {
        Button(action: open) {
            HStack(spacing: 4) {
                Image(systemName: selected ? "bookmark.fill" : "bookmark")
                if width == .regular && !type.isAccessibilitySize {
                    Text("Συλλογές").font(.subheadline.bold()).fixedSize()
                }
                Image(systemName: "chevron.down").font(.caption.bold())
            }
            .foregroundStyle(feedAccent)
            .padding(.horizontal, 8)
            .frame(minWidth: 48, minHeight: 44)
            .background(feedAccent.opacity(0.14), in: Capsule())
            .contentShape(Rectangle())
        }
        .accessibilityLabel("Συλλογές")
        .accessibilityHint("Αποθηκευμένα, αναδημοσιεύσεις και θέματα που ακολουθείς")
        .accessibilityAddTraits(selected ? .isSelected : [])
        .accessibilityShowsLargeContentViewer { Label("Συλλογές", systemImage: "bookmark") }
    }
}

/// Keep channels next to the content and leave the bottom row for app-wide actions.
struct FeedChannels: View {
    let channel: Channel
    let signedIn: Bool
    let open: (Channel) -> Void
    let videos: () -> Void

    private var choices: some View {
        HStack(spacing: 4) {
            ForEach(Channel.tabs, id: \.self) { tab in
                let current = channel == tab
                Button { open(tab) } label: {
                    Text(tab.rawValue)
                        .font(.subheadline.weight(current ? .bold : .medium))
                        .fixedSize(horizontal: true, vertical: false)
                        .padding(.horizontal, 8)
                        .frame(maxWidth: .infinity, minHeight: 44)
                        .background(feedAccent.opacity(current ? 0.14 : 0), in: Capsule())
                        .contentShape(Rectangle())
                }
                .foregroundStyle(current ? feedAccent : Color.white)
                .accessibilityAddTraits(current ? .isSelected : [])
                .id(tab)
            }
            if signedIn {
                Button(action: videos) {
                    Text("Βίντεο").font(.subheadline.bold()).fixedSize()
                        .padding(.horizontal, 8).frame(maxWidth: .infinity, minHeight: 44)
                        .contentShape(Rectangle())
                }.foregroundStyle(.white).accessibilityLabel("Βίντεο σε πλήρη οθόνη")
            }
        }
        .padding(.horizontal, 6).padding(.bottom, 6)
    }

    var body: some View {
        ViewThatFits(in: .horizontal) {
            choices
            ScrollViewReader { reader in
                ScrollView(.horizontal, showsIndicators: false) { choices }
                    .onChange(of: channel, initial: true) { _, selected in
                        reader.scrollTo(selected, anchor: .center)
                    }
            }
        }
        .fixedSize(horizontal: false, vertical: true)
    }
}

private extension FeedDestination {
    var symbol: String {
        switch self {
        case .feed: return "house"
        case .world: return "map"
        case .create: return "plus"
        case .inbox: return "bubble.left"
        case .profile, .signIn: return "person"
        case .stadium: return "sportscourt"
        }
    }

    func title(nested: Bool) -> String {
        switch self {
        case .feed: return nested ? "Επιστροφή στη ροή" : "Αρχή ροής"
        case .world: return "Χάρτης 3D · Λεμεσός"
        case .create: return "Νέα ανάρτηση"
        case .stadium: return "Περιήγηση στο γήπεδο"
        default: return rawValue
        }
    }
}

struct FeedDock: View {
    let destinations: [FeedDestination]
    let nested: Bool
    let choose: (FeedDestination) -> Void

    private func item(_ destination: FeedDestination) -> some View {
        let active = destination == .feed && !nested
        let title = destination.title(nested: nested)
        return Button { choose(destination) } label: {
            Group {
                if destination == .create {
                    Image(systemName: destination.symbol)
                        .font(.system(size: 20, weight: .bold)).foregroundStyle(.black)
                        .frame(width: 46, height: 36).background(feedAccent, in: Capsule())
                } else {
                    VStack(spacing: 3) {
                        Image(systemName: active ? "house.fill" : destination.symbol).font(.system(size: 21, weight: .medium))
                            .frame(height: 24)
                        ViewThatFits(in: .horizontal) {
                            Text(destination.rawValue).font(.caption2.bold()).fixedSize()
                            Color.clear.frame(width: 0, height: 0)
                        }
                    }
                    .foregroundStyle(active ? feedAccent : Color.white)
                }
            }
            .frame(maxWidth: .infinity, minHeight: 58)
            .contentShape(Rectangle())
        }
        .accessibilityLabel(title)
        .accessibilityAddTraits(active ? .isSelected : [])
        .accessibilityShowsLargeContentViewer { Label(title, systemImage: destination.symbol) }
    }

    var body: some View {
        HStack(spacing: 0) {
            ForEach(destinations, id: \.self) { destination in item(destination) }
        }
        .padding(.horizontal, 4).padding(.vertical, 2)
        .frame(maxWidth: .infinity)
        .background(Color(white: 18 / 255).ignoresSafeArea(edges: .bottom))
    }
}

struct FeedGuideCard: View {
    let guide: FeedGuide
    let choose: (FeedGuide.Step) -> Void

    private func action(_ step: FeedGuide.Step) -> some View {
        let primary = guide.actions.first == step && step != .more
        return Button { choose(step) } label: {
            Text(step.rawValue).font(.subheadline.bold()).multilineTextAlignment(.center)
                .foregroundStyle(primary ? Color.black : feedAccent)
                .padding(.horizontal, 12).padding(.vertical, 8)
                .frame(maxWidth: .infinity, minHeight: 48)
                .background(primary ? feedAccent : Color.clear, in: RoundedRectangle(cornerRadius: 16))
                .contentShape(Rectangle())
        }
    }

    var body: some View {
        if guide.title.isEmpty {
            action(.more)
        } else {
            VStack(alignment: .leading, spacing: 8) {
                Text(guide.title).font(.title3.bold()).accessibilityAddTraits(.isHeader)
                Text(guide.detail).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
                    .padding(.bottom, 8)
                ForEach(guide.actions, id: \.self) { action($0) }
            }
            .padding(18)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background(Color(white: 18 / 255), in: RoundedRectangle(cornerRadius: 16))
        }
    }
}

struct GuestStadium: View {
    @Environment(\.dismiss) private var close
    var body: some View {
        NavigationStack {
            ScrollView { Stadium().padding() }
                .navigationTitle("FootVers").navigationBarTitleDisplayMode(.inline)
                .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Κλείσιμο") { close() } } }
        }
        .tint(gold)
    }
}

struct StadiumDisclosure: View {
    @State private var expanded = false

    var body: some View {
        DisclosureGroup(isExpanded: $expanded) {
            if expanded { Stadium() }
        } label: {
            Label("Περιήγηση στο γήπεδο", systemImage: "view.3d")
                .font(.subheadline.bold()).frame(minHeight: 44)
        }
    }
}
