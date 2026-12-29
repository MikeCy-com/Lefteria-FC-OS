import SwiftUI

private struct Member: Decodable, Identifiable {
    let member_id: UUID
    let handle, display_name, bio, relationship, inbound: String
    let allows_follows, can_message: Bool
    var id: UUID { member_id }
}
private struct Members: Decodable {
    let items: [Member]
    let next_offset: Int?
}

struct Directory: View {
    let token: String
    let scope: String
    @StateObject private var job = RequestState()
    @State private var term = ""
    @State private var applied = ""
    @State private var members = [Member]()
    @State private var next: Int?
    @State private var allowMessages = false
    @State private var action: Change?
    private struct Change: Identifiable {
        let id = UUID()
        let member: Member
        let title, command: String
    }

    private func load(_ offset: Int = 0) async {
        await job.run {
            if offset == 0 { applied = term.trimmed; members = []; next = nil }
            let settings = try? await API.settings()
            allowMessages = settings?.messages == true
            var query = URLComponents()
            query.path = API.network + "/members"
            query.queryItems = [URLQueryItem(name: "offset", value: String(offset)),
                                URLQueryItem(name: "view", value: scope),
                                URLQueryItem(name: "query", value: applied)]
            guard let route = query.string else { throw ClientFailure.invalidInput }
            let result: Members = try await API.request(route, token: token)
            var seen = Set(members.map(\.id))
            members += result.items.filter { seen.insert($0.id).inserted }
            next = result.next_offset.flatMap { $0 == offset + 20 && $0 <= 10_000 ? $0 : nil }
        }
    }

    private func apply(_ change: Change) async {
        await job.run {
            let path = API.network + "/members/\(change.member.id)/relationships"
            let result: RelationshipChange = try await API.request(path, "POST", token: token, body: ["action": change.command])
            guard result.updated else { throw ClientFailure.conflict }
        }
        if job.notice == nil { await load() }
    }

    private func choice(_ label: String, _ command: String, _ member: Member) -> some View {
        Button(label) { action = Change(member: member, title: label, command: command) }
            .buttonStyle(.borderless)
    }

    var body: some View {
        List {
            if scope == "discover" {
                TextField("Όνομα ή όνομα χρήστη", text: $term)
                Button("Αναζήτηση") { Task { await load() } }.disabled(term.utf16.count > 64)
            } else { Button("Ανανέωση") { Task { await load() } } }
            Status(job: job)
            if members.isEmpty && !job.working && job.notice == nil { Text("Δεν υπάρχουν αποτελέσματα.") }
            ForEach(members) { member in
                Section("@\(member.handle)") {
                    if scope == "blocked" {
                        choice("Άρση αποκλεισμού", "unblock", member)
                    } else {
                        NavigationLink {
                            Form {
                                FootballProfileCard(token: token, member: member.id,
                                                    name: member.display_name, handle: member.handle)
                                    .id(member.id)
                            }.navigationTitle("Προφίλ μέλους")
                        } label: {
                            Label(member.display_name, systemImage: "person.crop.rectangle")
                                .font(.headline).frame(minHeight: 44)
                        }.accessibilityHint("Προβολή προφίλ μέλους")
                        if !member.bio.isEmpty { Text(member.bio) }
                        if allowMessages && member.can_message {
                            NavigationLink("Μήνυμα") {
                                Conversation(token: token,
                                             friend: Friend(member_id: member.id, name: member.display_name, handle: member.handle),
                                             sharing: nil)
                            }
                        }
                        if member.inbound == "pending" {
                            choice("Αποδοχή", "accept", member)
                            choice("Απόρριψη", "decline", member)
                        }
                        if member.relationship == "none" && member.allows_follows {
                            choice("Αίτημα ακολούθησης", "follow", member)
                        } else if ["active", "pending"].contains(member.relationship) {
                            choice(member.relationship == "active" ? "Διακοπή ακολούθησης" : "Ακύρωση αιτήματος", "unfollow", member)
                        }
                        choice("Αποκλεισμός χρήστη", "block", member)
                    }
                }
            }
            if let next { Button("Περισσότερα") { Task { await load(next) } } }
        }
        .navigationTitle("Φίλαθλοι")
        .task { await load() }
        .disabled(job.working)
        .alert(item: $action) { selected in
            Alert(title: Text(selected.title), message: Text("@\(selected.member.handle)"),
                  primaryButton: .default(Text("Επιβεβαίωση")) { Task { await apply(selected) } },
                  secondaryButton: .cancel(Text("Ακύρωση")))
        }
    }
}
