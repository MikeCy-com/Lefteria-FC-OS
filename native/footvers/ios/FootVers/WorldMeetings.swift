import SwiftUI

struct WorldMeetings: View {
    @ObservedObject var store: WorldStore
    let world: WorldSnapshot
    @State private var response: Response?

    private struct Response: Identifiable {
        let id = UUID()
        let invitation: WorldMeetup
        let decision: String
        var title: String {
            switch decision {
            case "accept": return "Αποδοχή"
            case "decline": return "Άρνηση"
            default: return "Ακύρωση συνάντησης"
            }
        }
        var result: String {
            switch decision {
            case "accept": return "Αποδέχτηκες την πρόσκληση."
            case "decline": return "Αρνήθηκες την πρόσκληση."
            default: return "Η συνάντηση ακυρώθηκε."
            }
        }
    }

    private func answer(_ reply: Response) async {
        let original = reply.invitation
        _ = await store.write(.reply, success: reply.result) { current in
            guard current.meetingsEnabled, let item = current.meetings.first(where: { $0.id == original.id }),
                  item.business_id == original.business_id, item.member_id == original.member_id,
                  item.starts_at == original.starts_at, item.incoming == original.incoming,
                  item.state == original.state, item.replies.contains(reply.decision),
                  item.starts_at > current.clock.now else { return nil }
            if reply.decision == "accept" {
                guard current.canInvite(item.business_id, item.member_id, at: item.starts_at) else { return nil }
            }
            return ["id": item.id.uuidString, "decision": reply.decision]
        }
    }

    private func invitation(_ item: WorldMeetup) -> some View {
        Section {
            VStack(alignment: .leading, spacing: 6) {
                Text(item.incoming ? "Από \(item.contact)" : "Προς \(item.contact)").font(.headline)
                Text(item.business_name).font(.title3.bold())
                Text(item.address)
                Text(WorldText.date(item.starts_at)).font(.callout).foregroundStyle(gold)
            }
            ForEach(item.replies, id: \.self) { action in
                let choice = Response(invitation: item, decision: action)
                Button(choice.title) { response = choice }
                    .disabled(action == "accept" && !world.canInvite(item.business_id, item.member_id, at: item.starts_at))
            }
        } header: {
            Text(WorldText.state(item.state))
        }
    }

    var body: some View {
        let future = world.meetings.filter { $0.starts_at > world.clock.now }
        return Form {
            if world.meetingsEnabled {
                InvitationForm(store: store, world: world)
                if future.isEmpty { Text("Δεν υπάρχουν επόμενες συναντήσεις.") }
                ForEach(future) { invitation($0) }
            } else {
                Text("Οι συναντήσεις είναι απενεργοποιημένες.")
            }
        }
        .pickerStyle(.menu)
        .disabled(store.busy)
        .refreshable { await store.refresh() }
        .alert(item: $response) { choice in
            let item = choice.invitation
            return Alert(title: Text(choice.title),
                         message: Text("\(item.contact) · \(item.business_name)\n\(WorldText.date(item.starts_at))"),
                         primaryButton: .default(Text("Επιβεβαίωση")) { Task { await answer(choice) } },
                         secondaryButton: .cancel(Text("Πίσω")))
        }
    }
}

private struct InvitationForm: View {
    @ObservedObject var store: WorldStore
    let world: WorldSnapshot
    @State private var id = UUID()
    @State private var friend: UUID?
    @State private var time = Date(timeIntervalSinceNow: 3600)
    @State private var confirmation: Invite?

    private struct Invite: Identifiable {
        let id: UUID
        let business: WorldBusiness
        let person: WorldFriend
        let time: Date
    }

    private var moment: Date {
        Date(timeIntervalSince1970: floor(time.timeIntervalSince1970 / 60) * 60)
    }

    private func send(_ request: Invite) async {
        let done = await store.write(.invite, success: "Η πρόσκληση στάλθηκε.") { current in
            guard current.friends.contains(request.person),
                  current.canInvite(request.business.id, request.person.id, at: request.time) else { return nil }
            return ["id": request.id.uuidString, "member_id": request.person.id.uuidString,
                    "business_id": request.business.id.uuidString,
                    "starts_at": ISO8601DateFormatter().string(from: request.time)]
        }
        if done { id = UUID(); friend = nil; store.venue = nil }
    }

    var body: some View {
        let now = world.clock.now
        let venues = world.venues(at: now)
        let selected = venues.first { $0.id == store.venue }
        let recipient = world.friends.first { $0.id == friend }
        return Section {
            Text("Η πρόσκληση περιέχει τον χώρο και την ώρα. Δεν χρειάζεται κοινοποίηση θέσης.").font(.footnote)
            if venues.isEmpty {
                Text("Δεν υπάρχουν ενεργοί χώροι στον χάρτη.")
            } else if world.friends.isEmpty {
                Text("Για πρόσκληση χρειάζεται αμοιβαία φιλία και ενεργή ιδιωτική επικοινωνία.")
            } else {
                Picker("Χώρος", selection: $store.venue) {
                    Text("Επίλεξε χώρο").tag(nil as UUID?)
                    ForEach(venues) { venue in
                        Text("\(venue.name) · \(venue.address)").tag(Optional(venue.id))
                    }
                }
                Picker("Προς", selection: $friend) { WorldFriendOptions(friends: world.friends) }
                DatePicker("Τοπική ώρα", selection: $time, displayedComponents: [.date, .hourAndMinute])
                    .environment(\.locale, Locale(identifier: "el_CY"))
                if let selected, let expiry = selected.live("listing", at: now)?.expires_at {
                    Text("Εντός 30 ημερών, πριν από τη λήξη της καταχώρισης στις \(WorldText.date(expiry)).")
                        .font(.footnote).foregroundStyle(.secondary)
                }
                if let selected, let recipient {
                    if world.canInvite(selected.id, recipient.id, at: moment) {
                        Button("Αποστολή πρόσκλησης") {
                            confirmation = Invite(id: id, business: selected, person: recipient, time: moment)
                        }
                    } else { Text("Διάλεξε μελλοντική ώρα εντός της περιόδου προβολής.").foregroundStyle(gold) }
                }
            }
        } header: {
            Text("Νέα συνάντηση")
        }
        .onChange(of: time) { _, _ in id = UUID() }
        .onChange(of: store.venue) { _, _ in id = UUID() }
        .onChange(of: friend) { _, _ in id = UUID() }
        .alert(item: $confirmation) { request in
            Alert(title: Text("Πρόσκληση προς \(request.person.label);"),
                  message: Text("\(request.business.name) · \(request.business.address)\n\(WorldText.date(request.time))"),
                  primaryButton: .default(Text("Αποστολή")) { Task { await send(request) } },
                  secondaryButton: .cancel(Text("Πίσω")))
        }
    }
}
