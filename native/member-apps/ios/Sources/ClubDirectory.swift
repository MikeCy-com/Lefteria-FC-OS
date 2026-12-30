#if !PLAYER_X
import SwiftUI

/// The active session owns all transport and stale-response checks. Never persist chat content.
struct ClubDirectory: View {
    @ObservedObject var model: MemberSession

    var body: some View {
        if let scope = model.directoryIdentity {
            RoomList(model:model).id(scope)
        }
    }

    private struct RoomList: View {
        @ObservedObject var model: MemberSession
        @State private var rooms: [ClubChat.Room]?
        @State private var selected: ClubChat.Room?
        @State private var teamOnly = false
        @State private var page: ClubChat.Page?
        @State private var offset = 0
        @State private var draft = ""
        private let gold = Color(red:246/255,green:187/255,blue:56/255)

        private func refresh() {
            guard !model.busy else { return }
            page = nil
            selected = nil
            rooms = nil
            draft = ""
            model.directoryRequest(ClubChat.groups) { data in
                rooms = try ClubChat.rooms(data,allowed:model.directoryOwner)
            }
        }

        private func read(_ room: ClubChat.Room, players: Bool, from start: Int = 0) {
            guard !model.busy, model.directoryOwner(room.owner), (0...100000).contains(start),
                  let path = room.path(role:model.role,teamOnly:players) else { return }
            if selected?.id != room.id || teamOnly != players { draft = "" }
            page = nil
            selected = room
            teamOnly = players
            offset = start
            model.directoryRequest(path+"&offset="+String(start)) { data in
                guard model.directoryOwner(room.owner), selected?.id == room.id,
                      teamOnly == players, offset == start else { return }
                page = try ClubChat.Page(data,room:room,teamOnly:players,offset:start)
            }
        }

        private func send(_ room: ClubChat.Room) {
            let text = draft.trimmingCharacters(in:.whitespacesAndNewlines)
            let players = teamOnly
            guard !model.busy, model.directoryOwner(room.owner), selected?.id == room.id,
                  ClubChat.validBody(text), let path = room.path(role:model.role,teamOnly:players) else { return }
            model.directoryRequest(path,body:["content":text]) { data in
                guard model.directoryOwner(room.owner), selected?.id == room.id, players == teamOnly else { return }
                let echo = try ClubChat.Message(data.values,room:room,teamOnly:players)
                guard !echo.deleted, echo.body == text else { throw ApiError.transport }
                draft = ""
                read(room,players:players)
            }
        }

        private func row(_ label: String, _ symbol: String, action: @escaping () -> Void) -> some View {
            Button(action:action) {
                HStack(spacing:12) {
                    Image(systemName:symbol).foregroundStyle(gold)
                    Text(verbatim:label).font(.headline).multilineTextAlignment(.leading)
                    Spacer()
                    Image(systemName:"chevron.right").foregroundStyle(.secondary)
                }.frame(minHeight:48).contentShape(Rectangle())
            }.buttonStyle(.plain)
        }

        @ViewBuilder private func messages(_ room: ClubChat.Room, page: ClubChat.Page) -> some View {
            if offset == 0 {
                TextField("Νέο μήνυμα",text:$draft,axis:.vertical)
                    .autocorrectionDisabled().lineLimit(1...4).padding(14)
                    .background(Color.white.opacity(0.08),in:RoundedRectangle(cornerRadius:16))
                let valid = ClubChat.validBody(draft.trimmingCharacters(in:.whitespacesAndNewlines))
                if !draft.isEmpty && !valid { Text("Γράψε ένα μήνυμα σε μία γραμμή.").font(.footnote) }
                Button { send(room) } label: {
                    Label("Αποστολή",systemImage:"paperplane.fill").frame(maxWidth:.infinity,minHeight:44)
                }.buttonStyle(.borderedProminent).tint(gold).foregroundStyle(.black).disabled(!valid)
            } else { row("Πιο πρόσφατα","arrow.up") { read(room,players:teamOnly) } }
            if page.messages.isEmpty { Text("Δεν υπάρχουν ακόμη μηνύματα.").foregroundStyle(.secondary) }
            ForEach(page.messages) { item in
                VStack(alignment:.leading,spacing:6) {
                    Text(verbatim:item.author).font(.headline).foregroundStyle(gold)
                    Text(item.created,format:.dateTime.day().month().hour().minute())
                        .font(.caption).foregroundStyle(.secondary)
                    Text(verbatim:item.deleted ? "Το μήνυμα διαγράφηκε." : item.body)
                        .fixedSize(horizontal:false,vertical:true)
                }.padding(14).frame(maxWidth:.infinity,alignment:.leading)
                    .background(Color.white.opacity(0.07),in:RoundedRectangle(cornerRadius:16))
            }
            if let next = page.next {
                row("Παλαιότερα μηνύματα","arrow.down") { read(room,players:teamOnly,from:next) }
            }
        }

        var body: some View {
            VStack(alignment:.leading,spacing:12) {
                if let room = selected, model.directoryOwner(room.owner) {
                    row("Όλες οι συνομιλίες","bubble.left.and.bubble.right") { refresh() }
                    Text(verbatim:room.name).font(.title2.bold())
                    Text(teamOnly ? "Κανάλι παικτών" : "Κοινή συζήτηση").foregroundStyle(gold)
                    if ClubChat.players(model.role) {
                        row(teamOnly ? "Κοινή συζήτηση" : "Κανάλι παικτών","person.2") {
                            read(room,players:!teamOnly)
                        }
                    }
                    row("Ανανέωση συζήτησης","arrow.clockwise") { read(room,players:teamOnly) }
                    if let page { messages(room,page:page) }
                } else {
                    Text("Μηνύματα").font(.largeTitle.bold())
                    row("Ανανέωση ομάδων","arrow.clockwise") { refresh() }
                    if let rooms {
                        if rooms.isEmpty { Text("Δεν υπάρχουν διαθέσιμες συνομιλίες για την επιλογή σου.") }
                        ForEach(["lefteria_fc_academy","lefteria_fc"],id:\.self) { owner in
                            let group = rooms.filter { $0.owner == owner }
                            if !group.isEmpty {
                                Text(ClubAgenda.owners[owner] ?? "").font(.headline).foregroundStyle(gold)
                                ForEach(group) { item in
                                    row(item.name,"message") { read(item,players:false) }
                                }
                            }
                        }
                    }
                }
                if model.busy { ProgressView() }
            }
            .disabled(model.busy)
            .onAppear { if rooms == nil { refresh() } }
        }
    }
}
#endif
