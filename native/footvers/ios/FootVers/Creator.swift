import SwiftUI
import PhotosUI
import CoreTransferable
import AVKit
import UniformTypeIdentifiers
import ImageIO

struct VideoPermission: Decodable {
    let video_upload_enabled: Bool
    let max_video_bytes, max_video_seconds: Int
    var enabled: Bool { video_upload_enabled && max_video_bytes == 52_428_800 && max_video_seconds == 60 }
}

struct Upload: Transferable {
    let id = UUID()
    let bytes: Data
    let mime: String
    var isMovie: Bool { mime.hasPrefix("video/") }

    static var transferRepresentation: some TransferRepresentation {
        FileRepresentation(importedContentType: .image) { file in
            let count = try file.file.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
            guard (1...5_242_880).contains(count),
                  let source = CGImageSourceCreateWithURL(file.file as CFURL, nil),
                  let picture = CGImageSourceCreateThumbnailAtIndex(source, 0, [
                    kCGImageSourceCreateThumbnailFromImageAlways: true,
                    kCGImageSourceCreateThumbnailWithTransform: true,
                    kCGImageSourceThumbnailMaxPixelSize: 2048
                  ] as CFDictionary),
                  let jpeg = UIImage(cgImage: picture).jpegData(compressionQuality: 0.88),
                  jpeg.count <= 5_242_880 else { throw ClientFailure.invalidInput }
            return Upload(bytes: jpeg, mime: "image/jpeg")
        }
        FileRepresentation(importedContentType: .movie) { file in
            let info = try file.file.resourceValues(forKeys: [.fileSizeKey, .contentTypeKey])
            guard (1...52_428_800).contains(info.fileSize ?? 0), let mime = info.contentType?.preferredMIMEType,
                  ["video/mp4", "video/quicktime"].contains(mime) else { throw ClientFailure.invalidInput }
            let duration = try await AVURLAsset(url: file.file).load(.duration)
            guard duration.seconds > 0 && duration.seconds <= 60 else { throw ClientFailure.invalidInput }
            let bytes = try Data(contentsOf: file.file)
            guard bytes.count == info.fileSize else { throw ClientFailure.invalidInput }
            return Upload(bytes: bytes, mime: mime)
        }
    }
}

@MainActor
struct PostMedia: View {
    let post: Post
    let token: String
    var authorizePlayback: (@MainActor () async throws -> Void)? = nil
    var allowPlayback = true
    @State private var lease: UUID?
    @State private var movie: AVPlayer?
    @State private var local: URL?
    @State private var request: Task<Void, Never>?
    @State private var failed = false
    @Environment(\.scenePhase) private var phase

    private func stop() {
        PlaybackLease.shared.release(lease)
    }

    private func clearPlayback() {
        lease = nil
        request?.cancel(); request = nil
        movie?.pause(); movie?.replaceCurrentItem(with: nil); movie = nil
        if let local { try? FileManager.default.removeItem(at: local) }
        local = nil
    }

    private func load(_ video: Post.Video) {
        guard allowPlayback, phase == .active, !token.isEmpty else { return }
        let selection = PlaybackLease.shared.claim(stop: clearPlayback)
        lease = selection
        failed = false
        let path = API.social + "/posts/\(post.id)/video/\(video.id)/content"
        request = Task { @MainActor in
            do {
                try check(selection)
                try await authorizePlayback?()
                try check(selection)
                let content = try await API.playback(path, token: token)
                try check(selection)
                try await authorizePlayback?()
                try check(selection)
                let url = FileManager.default.temporaryDirectory.appendingPathComponent("fv-\(UUID()).mp4")
                local = url
                try content.write(to: url, options: [.atomic, .completeFileProtection])
                let video = AVPlayer(url: url)
                video.allowsExternalPlayback = false
                movie = video
                video.play()
                request = nil
            } catch {
                guard PlaybackLease.shared.owns(selection) else { return }
                failed = !Task.isCancelled
                PlaybackLease.shared.release(selection)
            }
        }
    }

    private func check(_ selection: UUID) throws {
        guard lease == selection, PlaybackLease.shared.owns(selection), allowPlayback,
              phase == .active, !Task.isCancelled else { throw CancellationError() }
    }

    var body: some View {
        VStack(alignment: .leading) {
            if let movie {
                VideoPlayer(player: movie).frame(height: 320)
                Button("Κλείσιμο βίντεο") { stop() }
            } else {
                if let path = post.cover { Cover(path: path, token: token) }
                if let video = post.video, video.state == "ready" {
                    if request != nil { ProgressView() }
                    else { Button("Αναπαραγωγή βίντεο") { load(video) } }
                }
                if failed { Text("Το βίντεο δεν είναι διαθέσιμο.") }
            }
        }
        .onChange(of: token) { _, _ in stop() }
        .onChange(of: post.id) { _, _ in stop() }
        .onChange(of: post.revision) { _, _ in stop() }
        .onChange(of: post.video?.id) { _, _ in stop() }
        .onChange(of: post.video?.state) { _, _ in stop() }
        .onChange(of: allowPlayback) { _, allowed in if !allowed { stop() } }
        .onChange(of: phase) { _, value in if value != .active { stop() } }
        .onDisappear { stop() }
    }
}

struct Creator: View {
    let token: String
    var closeEditor: (() -> Void)? = nil
    @Environment(\.dismiss) private var back
    @Environment(\.scenePhase) private var phase
    @EnvironmentObject private var account: StreamModel
    @State private var previewing = false
    @State private var discarding = false
    @Environment(\.dynamicTypeSize) private var typeSize
    @StateObject private var job = RequestState()
    @State private var settings: FeatureSettings?
    @State private var canImage = false
    @State private var canVideo = false
    @State private var story = false
    @State private var id = UUID()
    @State private var caption = ""
    @State private var audience = "private"
    @State private var post: Post?
    @State private var selected: PhotosPickerItem?
    @State private var upload: Upload?
    @State private var submit = false
    @State private var deletePost = false
    @State private var history: [Post] = []

    private var allowed: Bool { settings?.posts == true && (!story || settings?.stories == true) }
    private var editing: Bool { post == nil || post?.state == "draft" }
    private var content: Bool {
        !caption.trimmed.isEmpty || upload != nil || post?.video != nil || post?.images.isEmpty == false
    }
    private var changed: Bool { caption.trimmed != (post?.body ?? "") || upload != nil }
    private var canSave: Bool { allowed && editing && changed && content && caption.utf16.count <= 2000 }
    private var audienceLabel: String {
        ["followers":"Ακόλουθοι", "friends":"Φίλοι", "public":"Κοινότητα"][audience] ?? "Μόνο εγώ"
    }
    private var canPublish: Bool {
        guard let post else { return false }
        return allowed && editing && post.body == caption.trimmed && upload == nil && audience != "private" &&
            (post.video == nil || post.video?.state == "ready")
    }
    private func receive(_ saved: Post) throws {
        guard saved.own, saved.id == id, (saved.is_story == true) == story else { throw ClientFailure.conflict }
        post = saved
        caption = saved.body
        history.removeAll { $0.id == saved.id }
        history.insert(saved, at: 0)
    }
    private func load() async {
        await job.run {
            settings = try await API.settings()
            let profile: Owner? = try? await API.request(API.profile, token: token)
            canImage = profile?.can_use_cover == true
            let flags: VideoPermission? = try? await API.request(API.social + "/capabilities", token: token)
            canVideo = flags?.enabled == true
            let mine: SocialFeed = try await API.request(API.social + "/feed?view=mine&offset=0", token: token)
            guard mine.items.allSatisfy(\.own) else { throw ClientFailure.unauthorised }
            history = mine.items
        }
    }
    private func select(_ item: Post?) {
        post = item; story = item?.is_story == true; audience = "private"
        id = item?.id ?? UUID(); caption = item?.body ?? ""
        selected = nil; upload = nil; job.notice = nil
    }
    private func save() async {
        await job.run {
            settings = try await API.settings()
            guard allowed, editing, content, caption.utf16.count <= 2000 else { throw ClientFailure.invalidInput }
            if post == nil || post?.body != caption.trimmed {
                let initialStory = post == nil && story
                let path = initialStory ? "/stories/\(id)/draft" : "/posts/\(id)"
                var input: [String: Any] = ["body": caption.trimmed]
                if !initialStory { input["expected_version"] = post?.revision ?? 0 }
                let draft: Post = try await API.request(API.social + path, "PUT", token: token, body: input)
                guard draft.state == "draft", draft.audience == "private" else { throw ClientFailure.conflict }
                try receive(draft)
            }
            if let upload, let draft = post {
                let saved = try await API.attach(upload, to: draft, token: token)
                try receive(saved)
                self.upload = nil; selected = nil
            }
            job.notice = "Το πρόχειρο αποθηκεύτηκε μόνο για εσένα."
        }
    }
    private func publish() async {
        await job.run {
            settings = try await API.settings()
            guard canPublish, let post else { throw ClientFailure.conflict }
            let result: Post = try await API.request(API.social + "/posts/\(id)/publication", "POST", token: token,
                body: ["audience": audience, "expected_version": post.revision])
            guard result.audience == audience, ["checking", "pending", "published"].contains(result.state)
            else { throw ClientFailure.conflict }
            try receive(result)
            job.notice = result.state == "published" ? "Δημοσιεύτηκε." : "Παραμένει ιδιωτικό μέχρι να ολοκληρωθεί ο έλεγχος."
        }
    }

    private struct Deletion: Decodable { let deleted: Bool }
    private func remove(_ original: Post) async {
        await job.run {
            settings = try await API.settings()
            guard allowed, original.own, original.id == id, post?.revision == original.revision else {
                throw ClientFailure.conflict
            }
            let route = API.social + "/posts/\(original.id)?version=\(original.revision)"
            let receipt: Deletion = try await API.request(route, "DELETE", token: token)
            guard receipt.deleted else { throw ClientFailure.conflict }
            history.removeAll { $0.id == original.id }
            select(nil)
            job.notice = "Η διαγραφή ολοκληρώθηκε."
        }
    }

    private var formatPicker: some View {
        Picker("Μορφή", selection: $story) {
            Text("Ανάρτηση").tag(false)
            Text("Ιστορία").tag(true)
        }
    }

    private func state(_ item: Post) -> String {
        if let video = item.video, video.state != "ready" {
            return video.state == "rejected" ? "Το βίντεο απορρίφθηκε" : "Το βίντεο ετοιμάζεται"
        }
        if item.state == "published" && item.is_story == true && item.story_active != true { return "Αρχείο" }
        return ["draft":"Πρόχειρο", "published":"Δημοσιευμένο", "checking":"Σε έλεγχο",
                "pending":"Σε αναμονή έγκρισης", "rejected":"Χρειάζονται αλλαγές"][item.state] ?? "Άγνωστη κατάσταση"
    }

    private func leave() {
        guard account.token == token, phase == .active, !job.working else { return }
        if let closeEditor { closeEditor() } else { back() }
    }

    private var saveButton: some View {
        Button {
            Task {
                await save()
                if !changed { previewing = false }
            }
        } label: {
            Label("Ιδιωτική αποθήκευση", systemImage: "lock")
                .frame(maxWidth: .infinity, minHeight: 44)
        }
        .buttonStyle(.borderedProminent).tint(feedAccent).foregroundStyle(.black)
        .disabled(!canSave)
    }

    private var preview: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                Status(job: job)
                VStack(alignment: .leading, spacing: 12) {
                    Label(story ? "Ιστορία · 24 ώρες από την έγκριση" : "Ανάρτηση",
                          systemImage: story ? "clock" : "rectangle.stack")
                        .foregroundStyle(feedAccent).font(.headline)
                    if !caption.trimmed.isEmpty { Text(caption.trimmed).foregroundStyle(.white) }
                    if let upload {
                        if upload.isMovie { Label("Επιλεγμένο βίντεο", systemImage: "video") }
                        else if let image = UIImage(data: upload.bytes) {
                            Image(uiImage: image).resizable().scaledToFit().frame(maxHeight: 320)
                        }
                    } else if let post { PostMedia(post: post, token: token) }
                }
                .frame(maxWidth: .infinity, alignment: .leading).padding()
                .background(Color(white: 18 / 255), in: RoundedRectangle(cornerRadius: 16))
                Button { previewing = false } label: {
                    Label("Επεξεργασία", systemImage: "pencil")
                        .frame(maxWidth: .infinity, minHeight: 44)
                }.buttonStyle(.bordered).tint(feedAccent)
                if changed { saveButton }
                else { Label("Ιδιωτικό πρόχειρο", systemImage: "lock") }
            }.padding()
        }
    }

    private var editor: some View {
        Form {
            Status(job: job)
            if let settings, allowed {
                Section(story ? "Ιστορία · 24 ώρες από την έγκριση" : "Ανάρτηση") {
                    if settings.stories && post == nil {
                        if typeSize.isAccessibilitySize {
                            formatPicker.pickerStyle(.menu)
                        } else {
                            formatPicker.pickerStyle(.segmented)
                        }
                    }
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Μοιράσου μια στιγμή").font(.headline)
                        TextField("Γράψε κάτι για την ομάδα σου…", text: $caption, axis: .vertical)
                            .lineLimit(5...10).textFieldStyle(.roundedBorder).disabled(!editing)
                        Text("\(caption.utf16.count) / 2000").font(.caption.monospacedDigit())
                            .frame(maxWidth: .infinity, alignment: .trailing)
                            .foregroundStyle(caption.utf16.count > 2000 ? Color.red : Color.secondary)
                    }
                    if let post {
                        PostMedia(post: post, token: token)
                        Text(state(post)).foregroundStyle(gold)
                        Button("Ενημέρωση κατάστασης") {
                            Task {
                                await job.run {
                                    let current: Post = try await API.request(API.social + "/posts/\(id)", token: token)
                                    try receive(current)
                                }
                            }
                        }.disabled(changed)
                    }
                    if editing && canImage && post?.video == nil && post?.images.isEmpty != false {
                        if let upload {
                            if upload.isMovie { Text("Επιλέχθηκε βίντεο") }
                            else if let image = UIImage(data: upload.bytes) {
                                Image(uiImage: image).resizable().scaledToFit().frame(maxHeight: 180)
                            }
                            Button("Αφαίρεση επιλογής") { self.upload = nil; selected = nil }
                        } else {
                            PhotosPicker(selection: $selected, matching: canVideo ? .any(of: [.images, .videos]) : .images) {
                                Label(canVideo ? "Φωτογραφία ή βίντεο" : "Φωτογραφία", systemImage: "photo")
                                    .frame(maxWidth: .infinity, minHeight: 44)
                            }.buttonStyle(.bordered).tint(feedAccent)
                            Text(canVideo ? "Φωτογραφία έως 5 MiB · Βίντεο έως 50 MiB και 60 δευτ." : "Φωτογραφία έως 5 MiB")
                                .font(.caption).foregroundStyle(.secondary)
                        }
                    }
                    if editing {
                        Button { previewing = true } label: {
                            Label("Προεπισκόπηση", systemImage: "eye")
                                .frame(maxWidth: .infinity, minHeight: 44)
                        }.buttonStyle(.bordered).tint(feedAccent).disabled(!content)
                        saveButton
                    }
                }
                if editing && post != nil {
                    Section("Ποιος μπορεί να το δει") {
                        Picker("Κοινό", selection: $audience) {
                            Text("Μόνο εγώ").tag("private")
                            Text("Ακόλουθοι").tag("followers")
                            Text("Φίλοι").tag("friends")
                            Text("Κοινότητα").tag("public")
                        }
                        Button("Υποβολή για δημοσίευση") { submit = true }.disabled(!canPublish)
                        Text("Η δημοσίευση υπόκειται σε έλεγχο.").font(.caption)
                    }
                }
                if let post {
                    Button("Νέα δημιουργία") { select(nil) }.disabled(changed)
                    Button("Διαγραφή", role: .destructive) { deletePost = true }
                        .disabled(changed)
                        .confirmationDialog("Να διαγραφεί οριστικά η δημιουργία σου;", isPresented: $deletePost) {
                            Button("Διαγραφή", role: .destructive) { Task { await remove(post) } }
                            Button("Ακύρωση", role: .cancel) {}
                        }
                }
            }
            Section("Πρόσφατες δημιουργίες") {
                if history.isEmpty && !job.working { Text("Δεν υπάρχουν αποθηκευμένες αναρτήσεις.") }
                ForEach(history) { item in
                    Button { select(item) } label: {
                        VStack(alignment: .leading) {
                            Text(item.body.isEmpty ? (item.is_story == true ? "Ιστορία" : "Ανάρτηση") : item.body).lineLimit(1)
                            Text(state(item)).font(.caption)
                        }
                    }.disabled(changed)
                }
                Button("Ανανέωση") { Task { await load() } }
            }
        }
    }

    var body: some View {
        VStack(spacing: 0) {
            if previewing { preview } else { editor }
        }
        .navigationTitle(previewing ? "Προεπισκόπηση" : "Δημιουργία")
        .disabled(job.working)
        .preference(key: HoldMessageSheet.self, value: job.working || changed || previewing)
        .interactiveDismissDisabled(job.working || changed || previewing)
        .navigationBarBackButtonHidden(previewing || changed || job.working)
        .toolbar {
            if closeEditor != nil || changed || previewing {
                ToolbarItem(placement: .topBarLeading) {
                    Button(previewing || closeEditor == nil ? "Πίσω" : "Κλείσιμο") {
                        if previewing { previewing = false }
                        else if changed { discarding = true }
                        else { leave() }
                    }.disabled(job.working)
                }
            }
        }
        .alert("Απόρριψη αλλαγών;", isPresented: $discarding) {
            Button("Συνέχεια επεξεργασίας", role: .cancel) {}
            Button("Απόρριψη", role: .destructive) { leave() }
        } message: { Text("Οι αλλαγές που δεν αποθήκευσες θα χαθούν.") }
        .task { await load() }
        .onChange(of: selected) { _, item in
            guard let item else { return }
            Task {
                await job.run {
                    guard let media = try await item.loadTransferable(type: Upload.self),
                          !media.isMovie || canVideo else { throw ClientFailure.invalidInput }
                    upload = media
                }
                if upload == nil { selected = nil }
            }
        }
        .confirmationDialog("Υποβολή για έλεγχο · \(audienceLabel);", isPresented: $submit) {
            Button("Υποβολή") { Task { await publish() } }
        }
    }
}
