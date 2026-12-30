import SwiftUI
import PhotosUI

extension String {
    var trimmed: String { trimmingCharacters(in: .whitespacesAndNewlines) }
    var isBirthDate: Bool {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd"
        format.isLenient = false
        guard let day = format.date(from: self) else { return false }
        return format.string(from: day) == self && day <= Date()
    }
    var instant: Date? {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f.date(from: self) ?? ISO8601DateFormatter().date(from: self)
    }
}

func communityNotice(_ error: Error) -> String {
    switch error {
    case ClientFailure.invalidSession: return "Η σύνδεσή σου έληξε. Συνδέσου ξανά."
    case ClientFailure.unauthorised: return "Η ενέργεια δεν επιτρέπεται για αυτό το προφίλ αυτή τη στιγμή."
    case ClientFailure.conflict: return "Τα στοιχεία άλλαξαν ή το όνομα χρήστη χρησιμοποιείται. Ανανέωσε πριν συνεχίσεις."
    case ClientFailure.limited: return "Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα."
    case ClientFailure.invalidInput: return "Έλεγξε τα στοιχεία ή το αρχείο σου και δοκίμασε ξανά."
    default: return "Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά."
    }
}

enum MemberPanel: Identifiable {
    case profile, author(UUID), pages, business(UUID), compose, stories, inbox, world, activity, predictions, share(Post), comments(UUID)
    var id: String {
        switch self {
        case .world: return "Λεμεσός · Χάρτης 3D"
        case .profile: return "Προφίλ"
        case .author: return "Προφίλ μέλους"
        case .pages: return "Ομάδες και επιχειρήσεις"
        case .business: return "Σελίδα επιχείρησης"
        case .compose: return "Δημιουργία"
        case .stories: return "Ιστορίες"
        case .inbox: return "Μηνύματα"
        case .activity: return "Δραστηριότητα"
        case .predictions: return "Προβλέψεις σκορ"
        case .share: return "Αποστολή σε φίλο"
        case .comments: return "Σχόλια"
        }
    }
}

let lostSession = Notification.Name("FootVers.lostActiveSession")

struct MemberScreen: View {
    @ObservedObject var model: StreamModel
    let token: String
    let destination: MemberPanel
    @State private var holdingMessage = false
    @Environment(\.dismiss) private var close
    @Environment(\.scenePhase) private var phase

    var body: some View {
        NavigationStack {
            Group {
                switch destination {
                case .world: WorldScreen(account: model, token: token)
                case .profile: MyProfile(token: token)
                case .author(let member): AuthorProfile(token: token, member: member).id(member)
                case .pages: CommunityPages(token: token)
                case .business(let id): BusinessPosts(token: token, business: id).id(id)
                case .compose: Creator(token: token, closeEditor: { close() })
                case .stories: Stories(token: token)
                case .inbox: Friends(token: token, sharing: nil)
                case .activity: FanActivity(account: model, token: token)
                case .predictions: ScorePredictions(account: model, token: token)
                case .share(let post): Friends(token: token, sharing: post)
                case .comments(let postID):
                    PostComments(account: model, token: token, postID: postID).id(postID)
                }
            }
            .navigationTitle(destination.id)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                if destination.id != MemberPanel.world.id && destination.id != MemberPanel.compose.id {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Κλείσιμο") { if !holdingMessage { close() } }.disabled(holdingMessage)
                    }
                }
            }
        }
        .environmentObject(model)
        .onPreferenceChange(HoldMessageSheet.self) { holdingMessage = $0 }
        .interactiveDismissDisabled(holdingMessage)
        .privacySensitive()
        .onChange(of: model.token) { _, value in
            if value != token { close() }
        }
        .onReceive(NotificationCenter.default.publisher(for: lostSession)) { _ in
            if model.token == token { model.failure(ClientFailure.invalidSession) }
            close()
        }
        .overlay { if phase != .active { Color.black.ignoresSafeArea() } }
        .onChange(of: phase) { _, value in
            if value == .background { close() }
        }
    }
}

@MainActor
final class RequestState: ObservableObject {
    @Published var working = false
    @Published var notice: String?
    func run(_ operation: @MainActor () async throws -> Void) async {
        guard !working else { return }
        working = true; notice = nil
        defer { working = false }
        do { try await operation() }
        catch is CancellationError {}
        catch ClientFailure.invalidSession {
            NotificationCenter.default.post(name: lostSession, object: nil)
        }
        catch { notice = communityNotice(error) }
    }
}

struct Status: View {
    @ObservedObject var job: RequestState
    var body: some View {
        if job.working { ProgressView() }
        if let message = job.notice { Text(message).font(.callout).foregroundStyle(gold) }
    }
}

struct Owner: Decodable {
    let handle: String?
    let display_name, bio, city: String
    let revision: Int
    let has_cover, can_use_cover: Bool
}

private struct Visibility: Decodable {
    let state: String
    let revision: Int
    let can_request, listed, discoverable, allow_follows, allow_messages: Bool
    var label: String {
        ["private": "Ιδιωτικό", "requested": "Σε έλεγχο από τον σύλλογο",
         "listed": "Εγκεκριμένο", "changed": "Χρειάζεται νέα υποβολή",
         "declined": "Το αίτημα δεν εγκρίθηκε", "suspended": "Σε αναστολή"][state] ?? "Μη διαθέσιμο"
    }
}

private struct MyProfile: View {
    let token: String
    @StateObject private var job = RequestState()
    @State private var profile: Owner?
    @State private var visibility: Visibility?
    @State private var handle = ""
    @State private var display = ""
    @State private var city = ""
    @State private var about = ""
    @State private var searchable = false
    @State private var requests = false
    @State private var messages = false
    @State private var confirmWithdrawal = false
    @State private var cover: PhotosPickerItem?
    @State private var confirmDeletion = false
    @State private var editingDetails = false
    @State private var showingPrivacy = false

    private var valid: Bool {
        handle.lowercased().range(of: #"^[a-z0-9][a-z0-9_.-]{1,28}[a-z0-9]$"#, options: .regularExpression) != nil
        && !display.trimmed.isEmpty && display.utf16.count <= 60 && about.utf16.count <= 240 && city.utf16.count <= 80
    }
    private func apply(_ value: Owner) {
        profile = value
        handle = value.handle ?? ""; display = value.display_name
        city = value.city; about = value.bio
    }
    private func applyVisibility(_ value: Visibility) {
        visibility = value
        searchable = value.discoverable; requests = value.allow_follows; messages = value.allow_messages
    }
    private func load() async {
        await job.run {
            let owner: Owner = try await API.request(API.profile, token: token)
            apply(owner)
            visibility = nil
            applyVisibility(try await API.request(API.network + "/preferences", token: token))
        }
    }

    private func save() async {
        guard let profile, valid else { return }
        await job.run {
            let saved: Owner = try await API.request(API.profile, "PUT", token: token, body: [
                "expected_version": profile.revision, "display_name": display.trimmed, "handle": handle.lowercased(),
                "bio": about.trimmed, "city": city.trimmed
            ])
            apply(saved)
            visibility = nil
            job.notice = "Το προφίλ αποθηκεύτηκε."
            applyVisibility(try await API.request(API.network + "/preferences", token: token))
        }
    }

    private func changeCover(_ item: PhotosPickerItem?) async {
        guard let profile else { return }
        await job.run {
            let photo: Upload?
            if let item {
                guard let selected = try await item.loadTransferable(type: Upload.self), !selected.isMovie else {
                    throw ClientFailure.invalidInput
                }
                photo = selected
            } else { photo = nil }
            let saved = try await API.changeCover(photo, profile: profile, token: token)
            guard saved.has_cover == (item != nil) else { throw ClientFailure.conflict }
            self.profile = saved
            cover = nil
            visibility = nil
            applyVisibility(try await API.request(API.network + "/preferences", token: token))
            job.notice = saved.has_cover ? "Το εξώφυλλο ενημερώθηκε." : "Το εξώφυλλο αφαιρέθηκε."
        }
    }

    private func change(_ action: String) async {
        guard let visibility else { return }
        await job.run {
            let saved: Visibility = try await API.request(API.network + "/preferences", "PUT", token: token, body: [
                "expected_version": visibility.revision, "action": action,
                "discoverable": searchable, "allow_follows": requests, "allow_messages": messages
            ])
            applyVisibility(saved)
            job.notice = saved.label
        }
    }

    var body: some View {
        Form {
            Status(job: job)
            if let profile {
                if visibility != nil || !job.working {
                    Section("Η κάρτα μου") {
                        FootballProfileCard(token: token, member: nil, name: profile.display_name, handle: profile.handle)
                            .id("\(profile.revision)/\(visibility?.revision ?? -1)")
                    }
                }
                Section("Ο λογαριασμός μου") {
                    DisclosureGroup(isExpanded: $editingDetails) {
                        if profile.has_cover {
                            Cover(path: API.profile + "/cover", token: token).id(profile.revision)
                            Button("Αφαίρεση εξωφύλλου", role: .destructive) { confirmDeletion = true }
                                .confirmationDialog("Να αφαιρεθεί το εξώφυλλο;", isPresented: $confirmDeletion) {
                                    Button("Αφαίρεση", role: .destructive) { Task { await changeCover(nil) } }
                                }
                        }
                        if profile.can_use_cover {
                            PhotosPicker("Επιλογή εξωφύλλου έως 5 MiB", selection: $cover, matching: .images)
                            if let cover {
                                Button("Αποθήκευση νέου εξωφύλλου") { Task { await changeCover(cover) } }
                                Button("Ακύρωση επιλογής") { self.cover = nil }
                            }
                        }
                        TextField("Όνομα προβολής", text: $display)
                        TextField("Όνομα χρήστη", text: $handle).textInputAutocapitalization(.never).autocorrectionDisabled()
                        Text("3–30 λατινικοί χαρακτήρες, αριθμοί, τελείες και κάτω παύλες.").font(.caption)
                        TextField("Πόλη", text: $city)
                        TextField("Λίγα λόγια για εσένα", text: $about, axis: .vertical).lineLimit(2...5)
                        Button { Task { await save() } } label: {
                            Label("Αποθήκευση", systemImage: "checkmark").frame(maxWidth: .infinity, minHeight: 44)
                        }
                        .buttonStyle(.borderedProminent).tint(feedAccent).foregroundStyle(.black)
                        .disabled(!valid)
                        Text("Οι αλλαγές μπορεί να χρειαστούν νέο έλεγχο.").font(.caption)
                    } label: {
                        Label("Στοιχεία προφίλ", systemImage: "square.and.pencil").frame(minHeight: 44)
                    }
                    .textFieldStyle(.roundedBorder)
                    .tint(feedAccent)
                }
            }
            if let settings = visibility {
                Section {
                    DisclosureGroup(isExpanded: $showingPrivacy) {
                        Toggle("Εμφάνιση στην αναζήτηση", isOn: $searchable)
                        Toggle("Αιτήματα ακολούθησης", isOn: $requests)
                        Toggle("Μηνύματα από φίλους", isOn: $messages)
                        if settings.listed {
                            Button("Ενημέρωση ρυθμίσεων") { Task { await change("preferences") } }
                        }
                        if settings.can_request && !settings.listed && settings.state != "requested" {
                            Button("Αίτημα έγκρισης προφίλ") { Task { await change("submit") } }
                        }
                        if settings.listed || settings.state == "requested" {
                            Button("Απόσυρση προφίλ", role: .destructive) { confirmWithdrawal = true }
                        }
                    } label: {
                        Label("Απόρρητο · \(settings.label)", systemImage: "lock").frame(minHeight: 44)
                    }
                    .tint(feedAccent)
                }
            }
            Section("Κοινότητα") {
                NavigationLink {
                    CommunityPages(token: token)
                } label: {
                    Label("Ομάδες και επιχειρήσεις", systemImage: "building.2")
                }
                NavigationLink {
                    AdPreferenceScreen(token: token)
                } label: {
                    Label("Προτιμήσεις διαφημίσεων", systemImage: "slider.horizontal.3")
                }
                if visibility?.listed == true {
                    NavigationLink { Directory(token: token, scope: "discover") } label: {
                        Label("Βρες φιλάθλους", systemImage: "person.badge.plus")
                    }
                    NavigationLink { Directory(token: token, scope: "requests") } label: {
                        Label("Αιτήματα ακολούθησης", systemImage: "person.2")
                    }
                    NavigationLink { Directory(token: token, scope: "sent") } label: {
                        Label("Αιτήματα που έστειλα", systemImage: "paperplane")
                    }
                    NavigationLink { Directory(token: token, scope: "following") } label: {
                        Label("Ακολουθώ", systemImage: "checkmark.circle")
                    }
                    NavigationLink { Directory(token: token, scope: "followers") } label: {
                        Label("Ακόλουθοι", systemImage: "person.3")
                    }
                }
                NavigationLink { Directory(token: token, scope: "blocked") } label: {
                    Label("Αποκλεισμένοι χρήστες", systemImage: "person.crop.circle.badge.xmark")
                }
            }
            Button { Task { await load() } } label: {
                Label("Ανανέωση", systemImage: "arrow.clockwise").frame(minHeight: 44)
            }
        }
        .disabled(job.working)
        .task { await load() }
        .confirmationDialog("Να αποσυρθεί το προφίλ σου; Θα χαθούν οι συνδέσεις ακολούθησης.", isPresented: $confirmWithdrawal) {
            Button("Απόσυρση", role: .destructive) { Task { await change("withdraw") } }
        }
    }
}
