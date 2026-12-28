import SwiftUI

struct BusinessEligibilityNotice: View {
    var body: some View {
        Label("Για επαγγελματική σελίδα και διαφήμιση χρειάζεσαι ενεργή πληρωμένη συνδρομή στο ενισχυμένο προφίλ και επιβεβαιωμένη ηλικία 19 ετών και άνω. Η δωρεάν παροχή παίκτη καλύπτει το προσωπικό προφίλ.",
              systemImage: "lock.shield")
            .font(.callout).fixedSize(horizontal: false, vertical: true)
    }
}

struct BusinessBudgetEditor: View {
    @Binding var raw: String

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("Συνολικός προϋπολογισμός (€)").font(.headline)
            TextField("π.χ. 25,00", text: $raw)
                .keyboardType(.decimalPad).textFieldStyle(.roundedBorder)
                .accessibilityLabel("Συνολικός προϋπολογισμός σε ευρώ")
            if let cents = BusinessAmount.cents(raw) {
                Text("Σύνολο για όλες τις ημέρες · \(BusinessAmount.euros(cents))").foregroundStyle(gold)
            } else if !raw.isEmpty {
                Text("Βάλε ποσό από 0,01 έως 100.000 € με έως δύο δεκαδικά, χωρίς διαχωριστικό χιλιάδων.")
                    .foregroundStyle(gold)
            }
            Text("Το όριο περιλαμβάνει όλη τη δαπάνη της διαφήμισης. Η υποβολή δεν χρεώνει κάρτα.")
                .font(.footnote).foregroundStyle(.secondary)
        }.padding(.vertical, 6)
    }
}

private enum BusinessViewport: Hashable { case visible }

extension View {
    func businessViewport() -> some View { coordinateSpace(name: BusinessViewport.visible) }
}

// Lazy lists can create rows well before they enter the viewport. Only record
// a view when at least half the card is visible for a continuous interval.
@MainActor
struct BusinessExposure: ViewModifier {
    @Environment(\.scenePhase) private var phase
    @EnvironmentObject private var account: StreamModel
    let token: String
    let signal: BusinessSignal?
    var until: ContinuousClock.Instant?
    @State private var recorded: BusinessSignal?

    private var active: Bool {
        phase == .active && !token.isEmpty && token == account.token &&
            UIApplication.shared.applicationState == .active
    }

    private func exposed(_ proxy: GeometryProxy) -> Bool {
        guard let viewport = proxy.bounds(of: .scrollView) ??
                proxy.bounds(of: .named(BusinessViewport.visible)) else { return false }
        let card = CGRect(origin: .zero, size: proxy.size)
        let visible = card.intersection(viewport)
        return card.width > 0 && card.height > 0 && !visible.isNull &&
            visible.height * visible.width >= 0.5 * card.height * card.width
    }

    func body(content: Content) -> some View {
        content.background {
            GeometryReader { proxy in
                let visible = active && exposed(proxy) ? signal : nil
                Color.clear
                    .task(id: visible) {
                        guard let visible, recorded != visible else { return }
                        do { try await Task.sleep(for: .milliseconds(750)) } catch { return }
                        guard !Task.isCancelled, active, recorded != visible,
                              until.map({ ContinuousClock.now < $0 }) ?? true else { return }
                        recorded = visible
                        await visible.record(token: token)
                    }
            }.allowsHitTesting(false)
        }
    }
}

extension WorldBusiness {
    func exposure(_ campaign: WorldCampaign) -> BusinessSignal? {
        guard !mine, !campaign.paused, campaign.kind != "ad" || campaign.delivery_id != nil else { return nil }
        return .promotion(id, campaign.id, delivery: campaign.kind == "ad" ? campaign.delivery_id : nil)
    }
}

@MainActor
struct WorldPageLink: View {
    @ObservedObject var store: WorldStore
    let page: WorldBusiness
    let campaign: WorldCampaign
    var requiredSelection: CitySelection?

    var body: some View {
        Button {
            guard store.foreground, let current = store.snapshot, current.deliveryCurrent,
                  let business = current.businesses.first(where: { $0.id == page.id && $0.revision == page.revision }),
                  let live = business.live(campaign.kind, at: current.clock.now), live.id == campaign.id,
                  live.revision == campaign.revision,
                  live.kind != "ad" || live.delivery_id == campaign.delivery_id else { return }
            if let requiredSelection {
                guard store.section == .map, !store.live.starting, !store.live.sharing,
                      current.selection(for: business) == requiredSelection else { return }
            }
            if let event = business.exposure(live) {
                Task { await event.record(token: store.token, click: true) }
            }
            store.destination = .posts(business.id)
        } label: {
            Label(campaign.kind == "ad" ? "Σελίδα διαφημιζομένου" : "Άνοιγμα σελίδας",
                  systemImage: "storefront").frame(minHeight: 44)
        }.buttonStyle(.borderless)
    }
}

// One optional independent placement per feed refresh. A rejected, expired or
// unavailable placement leaves the ordinary feed and its paging untouched.
@MainActor
struct SponsoredFeedCard: View {
    @ObservedObject var account: StreamModel
    let token: String
    let menuCovered: Bool
    let unobscured: Bool
    let open: (UUID) -> Void
    @Environment(\.scenePhase) private var phase
    @State private var current: PageSnapshot<SponsoredPlacement>?
    @State private var attempted = false

    private var active: Bool {
        phase == .active && account.token == token && !token.isEmpty &&
            account.channel == .community && unobscured
    }

    private var interactive: Bool { active && !menuCovered }

    private func load() async {
        guard interactive, !attempted, !Task.isCancelled else { return }
        attempted = true
        guard let result = try? await SponsoredPlacement.load(token: token),
              !Task.isCancelled, interactive, ContinuousClock.now < result.until else { return }
        current = result
    }

    // The menu suspends exposure but the original delivery deadline still applies.
    private func expire() async {
        guard let until = current?.until else { return }
        do { try await ContinuousClock().sleep(until: until) } catch { return }
        guard !Task.isCancelled, current?.until == until else { return }
        current = nil
    }

    private func placement(_ item: SponsoredPlacement, until: ContinuousClock.Instant) -> some View {
        let signal = BusinessSignal.promotion(item.business_id, item.campaign_id, delivery: item.delivery_id)
        return VStack(alignment: .leading, spacing: 10) {
            Label("Χορηγούμενη προβολή", systemImage: "megaphone.fill")
                .font(.subheadline.bold()).foregroundStyle(gold)
            Text(item.name).font(.title2.bold())
            if let post = item.post, let cover = post.cover {
                Cover(path: cover, token: token).id(item.delivery_id)
            }
            if !item.copy.trimmed.isEmpty { Text(item.copy).lineLimit(5) }
            if let post = item.post, !post.body.trimmed.isEmpty, post.body != item.copy {
                Text(post.body).lineLimit(4)
            }
            Button {
                guard interactive, current?.value.delivery_id == item.delivery_id, ContinuousClock.now < until else { return }
                Task { await signal.record(token: token, click: true) }
                open(item.business_id)
            } label: {
                Label("Προβολή σελίδας", systemImage: "storefront").frame(minHeight: 44)
            }.buttonStyle(.bordered)
        }
        .padding()
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(gold.opacity(0.08), in: RoundedRectangle(cornerRadius: 16))
        .overlay { RoundedRectangle(cornerRadius: 16).stroke(gold.opacity(0.45)) }
        // Keep the modifier and its recorded signal mounted across menu transitions.
        .modifier(BusinessExposure(token: token, signal: menuCovered ? nil : signal, until: until))
        .disabled(menuCovered)
        .allowsHitTesting(!menuCovered)
        .accessibilityHidden(menuCovered)
        .environmentObject(account)
    }

    var body: some View {
        ZStack {
            if let current, active, ContinuousClock.now < current.until {
                placement(current.value, until: current.until)
            }
        }
        .task(id: interactive) { await load() }
        .task(id: current?.until) { await expire() }
        .onChange(of: active) { _, visible in if !visible { current = nil } }
        .onDisappear { current = nil }
    }
}
