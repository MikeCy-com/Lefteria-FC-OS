import SwiftUI

@MainActor
struct TopicBrowser: View {
    @ObservedObject var model: StreamModel
    let token: String
    let open: (String?) -> Void
    @Environment(\.dismiss) private var close
    @Environment(\.scenePhase) private var phase
    @State private var choices: TopicPreferences?
    @State private var trending = [String]()
    @State private var search = ""
    @State private var busy = false
    @State private var notice: String?
    @State private var request = UUID()

    private func current(_ id: UUID) -> Bool {
        request == id && phase == .active && model.token == token && !Task.isCancelled
    }

    private func load(_ action: TopicChoice? = nil, tag: String = "") async {
        guard !busy, model.token == token, phase == .active else { return }
        let id = UUID()
        request = id
        busy = true; notice = nil
        defer { if id == request { busy = false } }
        do {
            let path = API.social + "/my-topics"
            let latest: TopicPreferences
            if let action {
                guard let choices, let expected = choices.applying(action, to: tag) else {
                    notice = "Μπορείς να επιλέξεις έως 50 θέματα σε κάθε λίστα."
                    return
                }
                latest = try await API.request(path, "PUT", token: token, body: [
                    "tag": tag, "action": action.rawValue, "expected_revision": choices.revision
                ])
                guard latest == expected else { throw ClientFailure.conflict }
            } else {
                latest = try await API.request(path, token: token)
            }
            guard current(id) else { return }
            guard latest.valid else { throw ClientFailure.unavailable }
            choices = latest
            trending = []
            do {
                let list: TopicList = try await API.request(API.social + "/topics", token: token)
                guard current(id) else { return }
                guard list.valid else { throw ClientFailure.unavailable }
                trending = list.tags.filter { !latest.muted.contains($0) }
            } catch ClientFailure.invalidSession { throw ClientFailure.invalidSession }
            catch ClientFailure.unauthorised { throw ClientFailure.unauthorised }
            catch {
                if current(id) { notice = "Τα δημοφιλή θέματα δεν φορτώθηκαν." }
            }
        } catch {
            guard current(id) else { return }
            choices = nil; trending = []
            switch error {
            case ClientFailure.invalidSession: model.failure(error); close()
            case ClientFailure.conflict: notice = "Οι επιλογές άλλαξαν. Ανανέωσε πριν συνεχίσεις."
            default: notice = communityNotice(error)
            }
        }
    }

    private func topic(_ tag: String, _ preferences: TopicPreferences) -> some View {
        let following = preferences.followed.contains(tag)
        let muted = preferences.muted.contains(tag)
        return HStack {
            if muted {
                Label("#\(tag)", systemImage: "speaker.slash").foregroundStyle(.secondary)
            } else {
                Button {
                    open(tag)
                } label: {
                    HStack {
                        Text("#\(tag)").font(.headline).multilineTextAlignment(.leading)
                        if following { Image(systemName: "checkmark.circle.fill").accessibilityLabel("Ακολουθείς") }
                    }.frame(maxWidth: .infinity, minHeight: 44, alignment: .leading).contentShape(Rectangle())
                }.buttonStyle(.borderless)
            }
            Spacer(minLength: 0)
            Menu {
                if !following {
                    Button("Ακολούθηση") { Task { await load(.follow, tag: tag) } }
                }
                if !muted {
                    Button("Σίγαση") { Task { await load(.mute, tag: tag) } }
                }
                if muted || following {
                    Button(muted ? "Άρση σίγασης" : "Διακοπή ακολούθησης") {
                        Task { await load(.clear, tag: tag) }
                    }
                }
            } label: {
                Image(systemName: "ellipsis.circle").font(.title2).frame(width: 44, height: 44)
            }.accessibilityLabel("Επιλογές για #\(tag)")
        }
    }

    private func matches(_ tag: String) -> Bool {
        TopicPreferences.matches(tag, query: search) && Channel.topic(search) != tag
    }

    var body: some View {
        NavigationStack {
            List {
                Section {
                    HStack {
                        TextField("Αναζήτηση με #θέμα", text: $search)
                            .autocorrectionDisabled().textInputAutocapitalization(.never).submitLabel(.search)
                            .onSubmit {
                                if let tag = Channel.topic(search), let choices, !choices.muted.contains(tag) { open(tag) }
                            }
                        if !search.isEmpty {
                            Button { search = "" } label: {
                                Image(systemName: "xmark.circle.fill").frame(width: 44, height: 44)
                            }.buttonStyle(.borderless).accessibilityLabel("Καθαρισμός αναζήτησης")
                        }
                    }
                    if let choices, let tag = Channel.topic(search) { topic(tag, choices) }
                    else if !search.isEmpty && Channel.topic(search) == nil {
                        Text("Χρησιμοποίησε έως 64 ελληνικά ή λατινικά γράμματα, αριθμούς ή κάτω παύλες.")
                            .foregroundStyle(.secondary)
                    }
                }
                if busy { ProgressView() }
                if let notice {
                    Text(notice)
                    Button("Δοκίμασε ξανά") { Task { await load() } }
                }
                if let choices {
                    let followed = choices.followed.filter(matches)
                    let popular = trending.filter(matches)
                    let muted = choices.muted.filter(matches)
                    if search.isEmpty || !followed.isEmpty {
                        Section {
                            if search.isEmpty {
                                Button { open(nil) } label: {
                                    Label("Αναρτήσεις από τα θέματά μου", systemImage: "rectangle.stack.fill")
                                        .frame(minHeight: 44)
                                }
                            }
                            ForEach(followed, id: \.self) { tag in topic(tag, choices) }
                        } header: {
                            Text("Ακολουθείς · \(followed.count)")
                        }
                    }
                    if search.isEmpty || !popular.isEmpty {
                        Section("Δημοφιλή αυτή την εβδομάδα · \(popular.count)") {
                            if trending.isEmpty && !busy && notice == nil {
                                Text("Δεν υπάρχουν ακόμη δημοφιλή θέματα.").foregroundStyle(.secondary)
                            }
                            ForEach(popular, id: \.self) { tag in topic(tag, choices) }
                        }
                    }
                    if !muted.isEmpty {
                        Section("Σε σίγαση · \(muted.count)") {
                            ForEach(muted, id: \.self) { tag in topic(tag, choices) }
                        }
                    }
                }
            }
            .tint(feedAccent)
            .disabled(busy || phase != .active || model.token != token)
            .refreshable { await load() }
            .navigationTitle("Εξερεύνηση")
            .toolbar { ToolbarItem(placement: .cancellationAction) { Button("Κλείσιμο") { close() } } }
        }
        .task { await load() }
        .privacySensitive()
        .overlay { if phase != .active || model.token != token { Color.black.ignoresSafeArea() } }
        .onChange(of: model.token) { _, value in if value != token { close() } }
        .onChange(of: phase) { _, value in
            if value == .background { request = UUID(); close() }
            if value == .active && !busy { Task { await load() } }
        }
        .onDisappear { request = UUID() }
    }
}
