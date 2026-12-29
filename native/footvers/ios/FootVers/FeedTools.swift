import SwiftUI

enum FeedTool: CaseIterable {
    case profile, pages, stories, inbox, world, predictions, saved, reposts, alerts, signIn, signOut

    var collection: Channel? {
        switch self {
        case .saved: return .saved
        case .reposts: return .reposts
        default: return nil
        }
    }

    var destination: MemberPanel? {
        switch self {
        case .profile: return .profile
        case .pages: return .pages
        case .stories: return .stories
        case .inbox: return .inbox
        case .world: return .world
        case .predictions: return .predictions
        case .saved, .reposts, .alerts, .signIn, .signOut: return nil
        }
    }

    var title: String {
        switch self {
        case .alerts: return "Ειδοποιήσεις συσκευής"
        case .signIn: return "Σύνδεση"
        case .signOut: return "Αποσύνδεση"
        default: return collection?.rawValue ?? destination?.id ?? ""
        }
    }

    var symbol: String {
        switch self {
        case .profile: return "person.crop.circle"
        case .pages: return "person.3.fill"
        case .stories: return "circle.dotted"
        case .inbox: return "bubble.left.and.bubble.right"
        case .world: return "map"
        case .predictions: return "soccerball"
        case .saved: return "bookmark.fill"
        case .reposts: return "arrow.2.squarepath"
        case .alerts: return "bell.badge"
        case .signIn: return "person.crop.circle"
        case .signOut: return "rectangle.portrait.and.arrow.right"
        }
    }

    func available(signedIn: Bool, features: FeatureSettings?) -> Bool {
        guard signedIn else { return self == .signIn }
        switch self {
        case .stories: return features?.stories == true
        case .inbox: return features?.messages == true
        case .signIn: return false
        default: return true
        }
    }
}

struct FeedMenuSession {
    let account: String?
    var pending: FeedTool?
}

@MainActor
struct MemberTools: View {
    @ObservedObject var model: StreamModel
    @ObservedObject var updates: AppStoreUpdates
    let account: String?
    let select: (FeedTool) -> Void
    @Environment(\.dismiss) private var close
    @Environment(\.scenePhase) private var phase

    @ViewBuilder private func action(_ tool: FeedTool) -> some View {
        if tool.available(signedIn: account != nil, features: model.features) {
            let selected = tool.collection == model.channel
            Button(role: tool == .signOut ? .destructive : nil) { select(tool) } label: {
                HStack {
                    Label(tool.title, systemImage: tool.symbol)
                    Spacer()
                    if selected { Image(systemName: "checkmark").accessibilityHidden(true) }
                }.frame(minHeight: 44).contentShape(Rectangle())
            }.accessibilityAddTraits(selected ? .isSelected : [])
        }
    }

    var body: some View {
        NavigationStack {
            List {
                if account == nil {
                    Section {
                        action(.signIn)
                    } footer: {
                        Text("Συνδέσου για αναρτήσεις, ομάδες και επιχειρήσεις.")
                    }
                } else {
                    Section("Συλλογές") {
                        action(.saved)
                        action(.reposts)
                    }
                    Section("Κοινότητα") {
                        action(.pages)
                        action(.stories)
                        action(.inbox)
                        action(.world)
                        action(.predictions)
                    }
                    Section("Λογαριασμός") {
                        action(.profile)
                        action(.alerts)
                    }
                }
                Section("Εφαρμογή") {
                    AppStoreUpdateAction(updates: updates, name: "FootVers")
                    if updates.hasNotice {
                        AppStoreUpdatePanel(updates: updates, name: "FootVers", accent: gold)
                    }
                }
                if account != nil { Section { action(.signOut) } }
            }
            .navigationTitle("Μενού FootVers")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) { Button("Κλείσιμο") { close() } }
            }
            .disabled(phase != .active || model.busy || model.token != account)
        }
        .tint(gold)
        .privacySensitive()
        .overlay {
            if phase != .active || model.token != account { Color.black.ignoresSafeArea() }
        }
        .presentationBackgroundInteraction(.disabled)
        .presentationDetents([.fraction(0.82), .large])
        .presentationDragIndicator(.visible)
    }
}

struct FeedHeader: View {
    let signedIn, canPost: Bool
    let signIn, compose, activity, world, discover, videos, menu: () -> Void

    private var branding: some View {
        HStack(spacing: 4) {
            Image("FootVersLogo").resizable().scaledToFit().frame(width: 58, height: 50)
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 4) {
                    Image("Crest").resizable().scaledToFit().frame(width: 22, height: 22)
                    Text("powered by\nΛΕΥΤΕΡΙΑ FC").font(.caption).fixedSize()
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
        }.accessibilityLabel(label)
    }

    var body: some View {
        HStack(spacing: 4) {
            branding
            Spacer(minLength: 0)
            if signedIn {
                if canPost { icon("Δημιουργία ανάρτησης", "plus.square", compose) }
                icon("Δραστηριότητα", "bell", activity)
            } else {
                Button(action: signIn) {
                    ViewThatFits(in: .horizontal) {
                        Text("Σύνδεση").font(.subheadline.bold()).fixedSize()
                        Image(systemName: "person.crop.circle")
                    }.frame(minWidth: 44, minHeight: 44)
                }.accessibilityLabel("Σύνδεση")
            }
            Button(action: menu) {
                HStack(spacing: 6) {
                    Image(systemName: "line.3.horizontal").font(.system(size: 17, weight: .semibold))
                    ViewThatFits(in: .horizontal) {
                        Text("Μενού").font(.subheadline.bold()).fixedSize()
                        Color.clear.frame(width: 0, height: 0)
                    }
                }
                .padding(.horizontal, 10)
                .frame(minWidth: 44, minHeight: 44)
                .background(gold.opacity(0.12), in: Capsule())
            }
            .accessibilityLabel("Μενού FootVers")
            .accessibilityHint("Επιλογές λογαριασμού και έλεγχος για ενημέρωση")
        }
        .padding(.horizontal, 12).padding(.vertical, 4)
        if signedIn {
            HStack(spacing: 4) {
                shortcut("Εξερεύνηση", "magnifyingglass", discover)
                shortcut("Βίντεο", "play.rectangle.fill", videos)
                shortcut("Χάρτης 3D", "map.fill", world)
            }.padding(.horizontal, 8)
        }
    }

    private func shortcut(_ label: String, _ icon: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            ViewThatFits(in: .horizontal) {
                Label(label, systemImage: icon).fixedSize()
                Text(label).fixedSize()
                Image(systemName: icon)
            }.font(.subheadline.bold()).frame(maxWidth: .infinity, minHeight: 44)
                .contentShape(Rectangle())
        }.accessibilityLabel(label)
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
