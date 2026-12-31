import SwiftUI

// A Reel is an attached public business post. Never resolve a supplied video
// URL or infer eligibility from a map coordinate or a campaign's copy.
@MainActor
struct WorldReels: View {
    @ObservedObject var store: WorldStore
    let venue: WorldBusiness
    let listing: WorldCampaign
    @Binding var watching: UUID?
    @State private var snapshot: PageSnapshot<BusinessPostsResponse>?
    @State private var offset = 0
    @State private var selected: UUID?
    @State private var retry = UUID()
    @State private var failed = false

    private var allowed: Bool {
        guard store.foreground, store.section == .map, !store.live.starting, !store.live.sharing,
              watching == venue.id, let current = store.snapshot,
              let business = current.venues(at: current.clock.now).first(where: { $0.id == venue.id }),
              business.revision == venue.revision,
              let live = business.live("listing", at: current.clock.now) else { return false }
        return live.id == listing.id && live.revision == listing.revision
    }

    private func read(_ page: Int) async throws -> PageSnapshot<BusinessPostsResponse> {
        guard allowed, page == offset else { throw ClientFailure.unauthorised }
        let start = ContinuousClock.now
        let result = try await BusinessPostsResponse.load(token: store.token, business: venue.id,
                                                          offset: page, available: false)
        try Task.checkCancellation()
        let until = min(result.until, start.advanced(by: .seconds(25)))
        guard allowed, page == offset, ContinuousClock.now < until else { throw ClientFailure.unauthorised }
        return PageSnapshot(value: result.value, until: until)
    }

    private func validate(_ post: Post, page: Int) async throws {
        let fresh = try await read(page)
        guard selected == post.id, let video = post.video, video.state == "ready",
              fresh.value.items.contains(where: {
                  $0.id == post.id && $0.revision == post.revision &&
                      $0.video?.state == "ready" && $0.video?.id == video.id
              }) else { throw ClientFailure.conflict }
    }

    private func watch() async {
        let page = offset
        failed = false
        while !Task.isCancelled, allowed, page == offset {
            do {
                let latest = try await read(page)
                snapshot = latest
                let clips = latest.value.items.filter { $0.video?.state == "ready" }
                if !clips.contains(where: { $0.id == selected }) { selected = clips.first?.id }
                try await Task.sleep(for: .seconds(12))
            } catch {
                if !Task.isCancelled, page == offset { snapshot = nil; failed = true }
                return
            }
        }
    }

    private func move(_ page: Int) {
        snapshot = nil
        selected = nil
        offset = page
        failed = false
        retry = UUID()
    }

    @ViewBuilder private func films(_ data: BusinessPostsResponse) -> some View {
        let clips = data.items.filter { $0.video?.state == "ready" }
        if let clip = clips.first(where: { $0.id == selected }) {
            if clips.count > 1 {
                Picker("Βίντεο", selection: $selected) {
                    ForEach(Array(clips.enumerated()), id: \.element.id) { index, item in
                        Text("Reel \(offset + index + 1)").tag(Optional(item.id))
                    }
                }
            }
            if !clip.body.trimmed.isEmpty { Text(clip.body).lineLimit(5) }
            let page = offset
            PostMedia(post: clip, token: store.token, authorizePlayback: { try await validate(clip, page: page) })
                .id("\(clip.id)-\(clip.revision)")
                .buttonStyle(.borderless)
        } else {
            Text("Δεν υπάρχουν διαθέσιμα Reels σε αυτή τη σελίδα.").font(.callout)
        }
        HStack {
            if offset > 0 { Button("Προηγούμενα") { move(max(0, offset - 20)) } }
            Spacer()
            if let next = data.next_offset { Button("Περισσότερα") { move(next) } }
        }.buttonStyle(.borderless)
    }

    var body: some View {
        DisclosureGroup(isExpanded: Binding(get: { watching == venue.id }, set: {
            watching = $0 ? venue.id : nil
            move(0)
        })) {
            if watching == venue.id {
                VStack(alignment: .leading, spacing: 10) {
                    if failed {
                        Text("Η πρόσβαση στα βίντεο διακόπηκε.")
                        Button("Νέα προσπάθεια") { move(offset) }.buttonStyle(.borderless)
                    } else if allowed, let snapshot, ContinuousClock.now < snapshot.until {
                        films(snapshot.value)
                    } else {
                        ProgressView("Έλεγχος βίντεο…")
                    }
                }
                .task(id: retry) { await watch() }
            }
        } label: {
            Label("Reels σελίδας", systemImage: "play.rectangle.on.rectangle")
                .frame(minHeight: 44)
        }
        .onDisappear {
            if watching == venue.id { watching = nil }
            snapshot = nil
        }
    }
}
