#if !PLAYER_X
import SwiftUI

@MainActor
struct ClubInvitationReview: View {
    private typealias Style = ClubChatStyle
    let person: ClubPrivate.Person
    let context: String
    let close: () -> Void
    let submit: (Bool) -> Void
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:10)) : AnyLayout(HStackLayout(spacing:12))
        ScrollView {
            VStack(alignment:.leading,spacing:16) {
                HStack {
                    Style.title("Πρόσκληση συνομιλίας",size:28)
                    Spacer(minLength:4)
                    Button(action:close) {
                        Image(systemName:"xmark").frame(width:44,height:44)
                            .background(Color.white.opacity(0.08),in:Circle())
                    }.buttonStyle(.plain).accessibilityLabel("Κλείσιμο")
                }
                Style.detail(person,context:context)
                Divider()
                Text("Η συνομιλία ανοίγει μετά την αποδοχή σου.").foregroundStyle(Style.muted)
                layout {
                    Button("Απόρριψη") { submit(false) }.buttonStyle(MemberButton(primary:false))
                    Button { submit(true) } label: { Label("Αποδοχή",systemImage:"checkmark") }
                        .buttonStyle(MemberButton(primary:true))
                }
            }.padding(20)
        }.presentationDetents([.height(314),.large])
         .presentationDragIndicator(.visible).presentationBackground(Color(white:0.095))
         .preferredColorScheme(.dark)
    }
}

/// A contact list is valid for one viewer, one organization and one selected room only.
@MainActor
struct ClubPrivateInvite: View {
    private typealias Style = ClubChatStyle
    @ObservedObject var model: MemberSession
    let scope: String
    let viewer: ClubPrivate.Viewer
    let rooms: [ClubChat.Room]
    let inbox: [ClubPrivate.Conversation]
    let submit: (ClubPrivate.ContactList,ClubPrivate.Person) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var selected: ClubChat.Room?
    @State private var directory: ClubPrivate.ContactList?
    @State private var recipient: ClubPrivate.Person?
    @State private var confirm = false

    private var valid: Bool { model.directoryIdentity == scope && viewer.canInvite && !model.busy }

    private func load(_ room: ClubChat.Room) {
        guard valid, rooms.contains(where:{ $0.id == room.id }), model.directoryOwner(room.owner),
              let path = viewer.contactsPath(room) else { return }
        recipient = nil
        directory = nil
        selected = room
        confirm = false
        model.directoryRequest(path) { data in
            guard model.directoryIdentity == scope, selected?.id == room.id else { return }
            directory = try ClubPrivate.ContactList(data,viewer:viewer,room:room,allowed:model.directoryOwner)
        }
    }

    private func field(_ text: String) -> some View {
        HStack {
            Text(verbatim:text).multilineTextAlignment(.leading)
            Spacer(minLength:4)
            Image(systemName:"chevron.down").font(.footnote)
        }.padding(.horizontal,16).padding(.vertical,8).frame(minHeight:54)
         .background(Style.raised,in:RoundedRectangle(cornerRadius:16))
    }

    @ViewBuilder private var fields: some View {
        Text("Κοινή ομάδα").font(Style.label())
        Menu {
            ForEach(rooms) { room in
                Button(Style.roomName(room)) { load(room) }
            }
        } label: {
            field(selected.map(Style.roomName) ?? "Επίλεξε ομάδα")
        }.buttonStyle(.plain)
        if let room = selected {
            if let directory, directory.room.id == room.id {
                let contacts = directory.people.filter { person in
                    !inbox.contains { $0.owner == room.owner && $0.group == room.group && $0.partner.id == person.id }
                }
                if contacts.isEmpty {
                    Text("Δεν υπάρχουν νέες διαθέσιμες επαφές σε αυτή την ομάδα.").foregroundStyle(Style.muted)
                } else {
                    Text("Παραλήπτης").font(Style.label()).padding(.top,12)
                    Menu {
                        ForEach(contacts) { person in
                            Button(Style.personName(person)) { recipient = person }
                        }
                    } label: {
                        field(recipient.map { Style.personName($0) } ?? "Επίλεξε επαφή")
                    }.buttonStyle(.plain)
                    Text("Εμφανίζονται μόνο οι διαθέσιμες επαφές της συγκεκριμένης ομάδας.")
                        .font(.subheadline).foregroundStyle(Style.muted)
                }
            } else if !model.busy {
                Button("Ανανέωση επαφών") { load(room) }.buttonStyle(MemberButton(primary:false))
            }
        }
        if model.busy { ProgressView("Έλεγχος επαφών…").tint(Style.gold) }
        if !model.warning.isEmpty { Text(model.warning).foregroundStyle(Style.gold) }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:12) {
            HStack {
                Button { dismiss() } label: {
                    Image(systemName:"arrow.left").frame(width:44,height:44)
                }.accessibilityLabel("Πίσω")
                Text("Ιδιωτική συνομιλία").font(Style.label(15)).foregroundStyle(Style.muted)
            }.buttonStyle(.plain)
            ScrollView {
                VStack(alignment:.leading,spacing:12) {
                    Style.title("Νέα πρόσκληση").padding(.bottom,12)
                    fields
                }.frame(maxWidth:.infinity,alignment:.leading)
            }
            Button { confirm = true } label: {
                Label("Αποστολή πρόσκλησης",systemImage:"paperplane")
            }.buttonStyle(MemberButton(primary:recipient != nil)).disabled(recipient == nil)
        }.padding(.horizontal,20).padding(.bottom,12)
         .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
         .background(Style.ink.ignoresSafeArea()).preferredColorScheme(.dark)
         .disabled(!valid)
         .onAppear { if rooms.count == 1, selected == nil, let room = rooms.first { load(room) } }
         .confirmationDialog("Αποστολή ιδιωτικής πρόσκλησης;",isPresented:$confirm,
                             titleVisibility:.visible,presenting:recipient) { person in
             Button("Αποστολή") {
                 guard valid, let directory, selected?.id == directory.room.id,
                       person == recipient, model.directoryOwner(directory.room.owner) else { return }
                 submit(directory,person)
             }
             Button("Ακύρωση",role:.cancel) {}
         } message: { person in
             Text(Style.personName(person)+"\n"+(selected.map(Style.roomName) ?? ""))
         }
    }
}

/// One reader for private and group history. A write consumes the composer immediately.
/// When a POST or the confirming GET fails, only a new read can restore sending.
@MainActor
struct ClubConversation: View {
    private typealias Style = ClubChatStyle
    @ObservedObject var model: MemberSession
    let scope: String
    let viewer: ClubPrivate.Viewer
    let channel: ClubPrivate.Channel
    @Environment(\.dismiss) private var dismiss
    @Environment(\.dynamicTypeSize) private var size
    @State private var players = false
    @State private var page: ClubPrivate.Page?
    @State private var offset = 0
    @State private var draft = ""
    @State private var confirmingSend = false

    private var active: Bool {
        model.directoryIdentity == scope && model.directoryOwner(channel.owner) &&
            ClubPrivate.Viewer(model.directoryActor,role:model.role) == viewer
    }

    private var title: String {
        switch channel {
        case .group(let room,_): return Style.roomName(room)
        case .direct(let thread): return thread.partner.name
        }
    }

    private var caption: String {
        switch channel {
        case .group: return players ? "Κανάλι παικτών" : "Κοινή συζήτηση"
        case .direct: return "Ιδιωτική συνομιλία"
        }
    }

    private func read(players target: Bool,offset start: Int = 0) {
        guard active, !model.busy, let path = channel.path(viewer,players:target,offset:start) else { return }
        if players != target { draft = "" }
        page = nil
        offset = start
        players = target
        model.directoryRequest(path) { data in
            guard active, players == target, offset == start else { return }
            page = try ClubPrivate.Page(data,channel:channel,viewer:viewer,players:target,offset:start)
            confirmingSend = false
        }
    }

    private func send() {
        let text = draft.trimmingCharacters(in:.whitespacesAndNewlines)
        let target = players
        guard active, !model.busy, !confirmingSend, offset == 0, page != nil,
              ClubChat.validBody(text), let path = channel.path(viewer,players:target) else { return }
        confirmingSend = true
        draft = ""
        page = nil
        model.directoryRequest(path,body:["content":text]) { data in
            guard active, players == target, confirmingSend else { return }
            try channel.verifySend(data,text:text,viewer:viewer,players:target)
            read(players:target)
        }
    }

    private var header: some View {
        VStack(alignment:.leading,spacing:10) {
            HStack {
                Button { dismiss() } label: {
                    Image(systemName:"arrow.left").frame(width:44,height:44)
                }.accessibilityLabel("Όλες οι συνομιλίες")
                Text(caption).font(Style.label(15)).foregroundStyle(Style.muted)
                Spacer(minLength:4)
                Menu {
                    Button("Ανανέωση συζήτησης",systemImage:"arrow.clockwise") { read(players:players) }
                    if case .group = channel, ClubChat.players(viewer.role) {
                        Button(players ? "Κοινή συζήτηση" : "Κανάλι παικτών",systemImage:"person.2") {
                            read(players:!players)
                        }
                    }
                } label: {
                    Image(systemName:"ellipsis").rotationEffect(.degrees(90)).frame(width:44,height:44)
                }.accessibilityLabel("Επιλογές συζήτησης")
            }.buttonStyle(.plain)
            Text(verbatim:title)
                .font(.custom("FiraSansExtraCondensed-Bold",size:size.isAccessibilitySize ? 25 : 36,relativeTo:.title))
                .lineLimit(2).minimumScaleFactor(0.75).accessibilityAddTraits(.isHeader)
        }
    }

    private func bubble(_ item: ClubPrivate.Message) -> some View {
        let mine = item.mine
        let content = item.deleted ? "Το μήνυμα διαγράφηκε." : item.body
        let spoken = [mine ? "Εγώ" : item.name,content,item.date.formatted(date:.abbreviated,time:.shortened)]
        let shape = UnevenRoundedRectangle(topLeadingRadius:20,bottomLeadingRadius:mine ? 20 : 5,
                                           bottomTrailingRadius:mine ? 5 : 20,topTrailingRadius:20)
        return VStack(alignment:.leading,spacing:7) {
            if !mine { Text(verbatim:item.name).font(Style.label(14)).foregroundStyle(Style.gold) }
            Text(verbatim:content).fixedSize(horizontal:false,vertical:true)
            Text(item.date,format:.dateTime.hour().minute()).font(.caption)
                .foregroundStyle(mine ? Style.ink.opacity(0.75) : Style.muted)
        }.padding(14).foregroundStyle(mine ? Style.ink : Color.white)
         .background(mine ? Style.gold : Style.raised,in:shape)
         .padding(mine ? .leading : .trailing,size.isAccessibilitySize ? 0 : 42)
         .frame(maxWidth:.infinity,alignment:mine ? .trailing : .leading)
         .accessibilityElement(children:.combine).accessibilityLabel(spoken.joined(separator:", "))
    }

    private func history(_ batch: ClubPrivate.Page) -> some View {
        let messages = Array(batch.messages.reversed())
        return ScrollViewReader { reader in
            ScrollView {
                LazyVStack(spacing:14) {
                    if let next = batch.next {
                        Button("Παλαιότερα μηνύματα") { read(players:players,offset:next) }
                            .frame(minHeight:44).foregroundStyle(Style.gold)
                    }
                    if messages.isEmpty {
                        Text("Δεν υπάρχουν ακόμη μηνύματα.").foregroundStyle(Style.muted)
                    }
                    ForEach(messages.indices,id:\.self) { i in
                        let item = messages[i]
                        if i == 0 || !Calendar.current.isDate(item.date,inSameDayAs:messages[i-1].date) {
                            Text(item.date,format:.dateTime.day().month(.wide).year())
                                .font(.subheadline).foregroundStyle(Style.muted)
                        }
                        VStack(alignment:item.mine ? .trailing : .leading,spacing:4) {
                            bubble(item)
                            if !item.reactions.isEmpty {
                                Text(verbatim:item.reactions).font(Style.label(13)).foregroundStyle(Style.gold)
                                    .padding(.horizontal,10).padding(.vertical,6)
                                    .background(Style.gold.opacity(0.12),in:RoundedRectangle(cornerRadius:10))
                            }
                        }
                    }
                    Color.clear.frame(height:1).id("latest")
                }
            }.scrollDismissesKeyboard(.interactively)
             .onAppear { reader.scrollTo("latest",anchor:.bottom) }
        }
    }

    @ViewBuilder private var composer: some View {
        if offset == 0 {
            let valid = ClubChat.validBody(draft.trimmingCharacters(in:.whitespacesAndNewlines))
            HStack(alignment:.bottom,spacing:8) {
                TextField("Γράψε μήνυμα…",text:$draft,axis:.vertical)
                    .autocorrectionDisabled().lineLimit(1...(size.isAccessibilitySize ? 2 : 4)).frame(minHeight:46)
                Button(action:send) {
                    Image(systemName:"arrow.up").font(.system(size:23,weight:.semibold))
                        .frame(width:46,height:46).foregroundStyle(Style.ink).background(Style.gold,in:Circle())
                }.buttonStyle(.plain).disabled(!valid).accessibilityLabel("Αποστολή")
            }.padding(.leading,16).padding(6).background(Style.raised,in:RoundedRectangle(cornerRadius:28))
            if !draft.isEmpty && !valid {
                Text("Γράψε μήνυμα σε μία γραμμή, έως 10.000 χαρακτήρες.").font(.footnote).foregroundStyle(Style.muted)
            }
        } else {
            Button("Πιο πρόσφατα μηνύματα") { read(players:players) }.buttonStyle(MemberButton(primary:false))
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:14) {
            if active {
                header
                if let page {
                    history(page)
                    composer
                } else if model.busy {
                    ProgressView("Ανανέωση συζήτησης…").tint(Style.gold)
                    Spacer()
                } else {
                    if !model.warning.isEmpty { Text(model.warning).foregroundStyle(Style.gold) }
                    if confirmingSend {
                        Text("Η αποστολή δεν επιβεβαιώθηκε. Έλεγξε τα πρόσφατα μηνύματα πριν στείλεις ξανά.")
                    }
                    Button("Ανανέωση συζήτησης") { read(players:players) }.buttonStyle(MemberButton(primary:false))
                    Spacer()
                }
            }
        }.padding(.horizontal,20).padding(.bottom,12)
         .frame(maxWidth:.infinity,maxHeight:.infinity,alignment:.topLeading)
         .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
         .background(Style.ink.ignoresSafeArea()).preferredColorScheme(.dark)
         .disabled(model.busy)
         .onAppear { if page == nil && !confirmingSend { read(players:channel.startsInPlayers,offset:offset) } }
    }
}
#endif
