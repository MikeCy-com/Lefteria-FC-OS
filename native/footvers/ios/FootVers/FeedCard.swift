import SwiftUI

struct FeedConfirmation: Identifiable {
    enum Action { case block, repost }
    let id = UUID()
    let action: Action
    let post: Post
    let feedID: UUID
}

@MainActor
struct FeedCard: View {
    @ObservedObject var model: StreamModel
    let post: Post
    let feedID: UUID
    let allowPlayback: Bool
    let openClip: (ClipReference) -> Void
    let panel: (MemberPanel) -> Void
    let confirm: (FeedConfirmation) -> Void
    @Environment(\.scenePhase) private var phase

    private var canPost: Bool { model.features?.posts == true }

    private func change(_ mark: FeedMark, enabled: Bool) {
        guard phase == .active, feedID == model.feedID else { return }
        if mark == .repost && enabled {
            confirm(FeedConfirmation(action: .repost, post: post, feedID: feedID))
        } else {
            Task { @MainActor in
                guard phase == .active else { return }
                await model.set(mark, enabled: enabled, post: post, in: feedID)
            }
        }
    }

    private var author: some View {
        HStack {
            if post.own || post.author.member_id != nil {
                Button {
                    if post.own { panel(.profile) }
                    else if let member = post.author.member_id { panel(.author(member)) }
                } label: {
                    Label(post.author.display_name, systemImage: "person.crop.circle")
                        .font(.headline).multilineTextAlignment(.leading).frame(minHeight: 44)
                }.accessibilityHint("Προβολή προφίλ").disabled(model.busy)
            } else {
                Text(post.author.display_name).font(.headline).foregroundStyle(gold)
            }
            Spacer()
            if !post.own && (post.reportable || post.author.member_id != nil) {
                Menu {
                    if post.reportable {
                        Button("Αναφορά ανάρτησης") { model.beginReport(post) }
                    }
                    if post.author.member_id != nil {
                        Button("Αποκλεισμός χρήστη", role: .destructive) {
                            confirm(FeedConfirmation(action: .block, post: post, feedID: feedID))
                        }
                    }
                } label: { Image(systemName: "ellipsis").frame(width: 44, height: 44) }
                    .accessibilityLabel("Ενέργειες ανάρτησης").disabled(model.busy)
            }
        }
    }

    private func action(_ label: String, _ symbol: String, selected: Bool = false,
                        perform: @escaping () -> Void) -> some View {
        Button(action: perform) {
            Image(systemName: symbol)
                .foregroundStyle(selected ? gold : Color.primary)
                .frame(width: 44, height: 44).contentShape(Rectangle())
        }.accessibilityLabel(label)
            .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private var actions: some View {
        HStack(spacing: 0) {
            Button { Task { await model.like(post) } } label: {
                Label {
                    Text(post.likes_count, format: .number.notation(.compactName))
                        .font(.subheadline.monospacedDigit()).lineLimit(1).minimumScaleFactor(0.75)
                } icon: { Image(systemName: post.liked ? "heart.fill" : "heart") }
                    .foregroundStyle(post.liked ? gold : Color.primary)
                    .frame(minWidth: 44, minHeight: 44).contentShape(Rectangle())
            }.accessibilityLabel(post.liked ? "Αφαίρεση Μου αρέσει" : "Μου αρέσει")
                .accessibilityValue("\(post.likes_count)").disabled(!canPost)
            if post.regularPost {
                action("Σχόλια", "bubble.left") { panel(.comments(post.id)) }
            }
            if let enabled = FeedMark.repost.change(for: post, canPost: canPost) {
                action(enabled ? "Αναδημοσίευση" : "Αφαίρεση αναδημοσίευσης",
                       enabled ? "arrow.2.squarepath" : "repeat.circle.fill",
                       selected: !enabled) { change(.repost, enabled: enabled) }
            }
            if post.audience == "public", post.signals?.can_share == true, model.features?.messages == true {
                action("Αποστολή σε φίλο", "paperplane") { panel(.share(post)) }
            }
            Spacer(minLength: 0)
            if let enabled = FeedMark.save.change(for: post, canPost: canPost) {
                action(enabled ? "Αποθήκευση" : "Αφαίρεση από τα αποθηκευμένα",
                       enabled ? "bookmark" : "bookmark.fill",
                       selected: !enabled) { change(.save, enabled: enabled) }
            }
        }.font(.title3).buttonStyle(.plain).disabled(model.busy)
    }

    private func verify(_ ref: ClipReference, token: String) async throws {
        guard allowPlayback, phase == .active, model.token == token, model.feedID == feedID,
              model.posts.contains(where: ref.matches) else { throw ClientFailure.unauthorised }
        let current: Post = try await API.request(API.social + ref.detail, token: token)
        guard model.token == token, model.feedID == feedID, ref.matches(current),
              model.posts.contains(where: ref.matches) else { throw ClientFailure.unauthorised }
    }

    private func preview(_ ref: ClipReference, path: String, token: String) -> some View {
        Button {
            guard allowPlayback, phase == .active, model.token == token, feedID == model.feedID else { return }
            openClip(ref)
        } label: {
            Cover(path: path, token: token).frame(maxWidth: .infinity, minHeight: 160)
                .overlay {
                    Image(systemName: "play.fill").font(.title2).foregroundStyle(.white)
                        .frame(width: 56, height: 56).background(.black.opacity(0.65), in: Circle())
                }.contentShape(Rectangle())
        }.buttonStyle(.plain)
            .accessibilityLabel("Αναπαραγωγή σε πλήρη οθόνη · \(post.author.display_name)")
            .disabled(!allowPlayback || model.busy)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            author
            if let token = model.token {
                if let album = FeedAlbum(post) {
                    FeedPhotos(album: album, token: token).id(album)
                } else if let clip = ClipReference(post), let cover = post.cover {
                    if ClipPages.channels.contains(model.channel) {
                        preview(clip, path: cover, token: token).id(post.revision)
                    } else {
                        PostMedia(post: post, token: token, authorizePlayback: { try await verify(clip, token: token) },
                                  allowPlayback: allowPlayback).id(post.revision)
                    }
                } else if post.images.isEmpty {
                    PostMedia(post: post, token: token, allowPlayback: allowPlayback).id(post.revision)
                } else {
                    Text("Οι φωτογραφίες δεν είναι διαθέσιμες.").foregroundStyle(.secondary)
                }
            }
            if !post.body.isEmpty { Text(post.body) }
            actions
        }
        .frame(maxWidth: .infinity, alignment: .leading).padding(.horizontal, 12).padding(.vertical, 8)
        .background(Color(white: 18 / 255), in: RoundedRectangle(cornerRadius: 16))
        .privacySensitive()
    }
}

// One selected slot owns one cancellable image request and its retry state.
// Changing feed, revision, slot or attempt removes the previous view entirely.
struct FeedPhotos: View {
    let album: FeedAlbum
    let token: String
    @State private var index = 0
    @State private var attempt = 0

    private var position: String { "Φωτογραφία \(index + 1) από \(album.slots.count)" }

    private func move(_ step: Int) {
        guard album.slots.indices.contains(index + step) else { return }
        index += step
        attempt = 0
    }

    private func step(_ delta: Int) -> some View {
        Button { move(delta) } label: {
            Image(systemName: delta < 0 ? "chevron.left" : "chevron.right")
                .frame(width: 44, height: 44).contentShape(Rectangle())
        }
        .accessibilityLabel(delta < 0 ? "Προηγούμενη φωτογραφία" : "Επόμενη φωτογραφία")
        .disabled(!album.slots.indices.contains(index + delta))
    }

    var body: some View {
        VStack(spacing: 0) {
            if let path = album.path(at: index) {
                Cover(path: API.social + path, token: token, retry: { attempt += 1 })
                    .id(attempt).id(index)
                    .frame(maxWidth: .infinity, minHeight: 175)
                    .contentShape(Rectangle())
                    .simultaneousGesture(DragGesture(minimumDistance: 28).onEnded { value in
                        let dx = value.translation.width
                        guard abs(dx) > 1.5 * abs(value.translation.height) else { return }
                        move(dx < 0 ? 1 : -1)
                    })
            }
            if album.slots.count > 1 {
                HStack(spacing: 8) {
                    step(-1)
                    Text("\(index + 1) / \(album.slots.count)")
                        .font(.subheadline.monospacedDigit())
                        .accessibilityLabel(position)
                        .accessibilityAdjustableAction { direction in
                            switch direction {
                            case .increment: move(1)
                            case .decrement: move(-1)
                            @unknown default: break
                            }
                        }
                    step(1)
                }
            }
        }
    }
}
