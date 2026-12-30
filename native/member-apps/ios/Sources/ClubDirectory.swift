#if !PLAYER_X
import SwiftUI

enum ClubChatStyle {
    static let gold = Color(red:246/255,green:187/255,blue:56/255)
    static let ink = Color(white:8/255)
    static let raised = Color(white:28/255)
    static let muted = Color(white:0.74)

    static func title(_ text: String,size: CGFloat = 36) -> some View {
        Text(verbatim:text).font(.custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title))
            .fixedSize(horizontal:false,vertical:true).accessibilityAddTraits(.isHeader)
    }

    static func label(_ size: CGFloat = 16) -> Font {
        .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
    }

    static func avatar(_ name: String) -> some View {
        let initials = name.split(whereSeparator:{ $0.isWhitespace }).prefix(2).compactMap { $0.first }
        return Text(String(initials).uppercased()).font(label(15)).lineLimit(1).minimumScaleFactor(0.65)
            .frame(width:44,height:44).background(Color(white:0.15),in:Circle()).accessibilityHidden(true)
    }

    static func roomName(_ room: ClubChat.Room) -> String {
        let org = ClubAgenda.owners[room.owner] ?? ""
        return room.name == org ? room.name : room.name+" · "+org
    }

    @MainActor static func personName(_ person: ClubPrivate.Person) -> String {
        person.name+" · "+(MemberSession.clubRoles[person.role] ?? "")
    }

    static func detail(_ person: ClubPrivate.Person,context: String) -> some View {
        HStack(spacing:12) {
            avatar(person.name)
            VStack(alignment:.leading,spacing:4) {
                Text(verbatim:person.name).font(label(17))
                Text(verbatim:context).font(.subheadline).foregroundStyle(muted)
            }
        }.multilineTextAlignment(.leading).fixedSize(horizontal:false,vertical:true)
    }
}

/// All child views are discarded when the active identity, role or workspace changes.
@MainActor
struct ClubDirectory: View {
    @ObservedObject var model: MemberSession

    var body: some View {
        if let scope = model.directoryIdentity, let viewer = ClubPrivate.Viewer(model.directoryActor,role:model.role) {
            RoomList(model:model,scope:scope,viewer:viewer).id(scope)
        } else {
            Text("Η συνεδρία δεν επιβεβαιώθηκε. Συνδέσου ξανά.").foregroundStyle(.secondary)
        }
    }

    @MainActor private struct RoomList: View {
        typealias Style = ClubChatStyle
        typealias Thread = ClubPrivate.Conversation
        @ObservedObject var model: MemberSession
        let scope: String
        let viewer: ClubPrivate.Viewer
        @Environment(\.dynamicTypeSize) private var size
        @State private var loaded = false
        @State private var privateTab = false
        @State private var search = ""
        @State private var rooms: [ClubChat.Room]?
        @State private var inbox: [Thread]?
        @State private var channel: ClubPrivate.Channel?
        @State private var invitation: Thread?
        @State private var newInvite = false
        @State private var confirmingWrite = false

        private var valid: Bool { model.directoryIdentity == scope && !model.busy }

        private func refresh() {
            guard valid else { return }
            rooms = nil
            inbox = nil
            model.directoryRequest(ClubChat.groups) { data in
                guard model.directoryIdentity == scope else { return }
                let allowed = try ClubChat.rooms(data,allowed:model.directoryOwner)
                rooms = allowed
                readInbox(allowed)
            }
        }

        private func readInbox(_ groups: [ClubChat.Room]) {
            guard valid else { return }
            inbox = nil
            // The private endpoint requires at least one current membership.
            guard groups.contains(where:{ model.directoryOwner($0.owner) }) else {
                inbox = []
                confirmingWrite = false
                return
            }
            model.directoryRequest(ClubPrivate.conversations) { data in
                guard model.directoryIdentity == scope else { return }
                inbox = try ClubPrivate.inbox(data,viewer:viewer,allowed:model.directoryOwner)
                confirmingWrite = false
            }
        }

        private func verifyInbox(_ then: @escaping ([Thread]) -> Void) {
            confirmingWrite = true
            inbox = nil
            privateTab = true
            model.directoryRequest(ClubPrivate.conversations) { data in
                guard model.directoryIdentity == scope, confirmingWrite else { return }
                let fresh = try ClubPrivate.inbox(data,viewer:viewer,allowed:model.directoryOwner)
                then(fresh)
            }
        }

        private func changed(_ fresh: [Thread]) {
            inbox = fresh
            confirmingWrite = false
            model.warning = "Οι προσκλήσεις ή οι διαθέσιμες επαφές άλλαξαν. Έλεγξε ξανά τη λίστα."
        }

        private func respond(_ thread: Thread,accept: Bool) {
            guard valid, invitation == thread, thread.canRespond, !confirmingWrite,
                  let rooms, inbox?.contains(thread) == true, model.directoryOwner(thread.owner) else { return }
            invitation = nil
            verifyInbox { fresh in
                guard fresh.contains(thread), model.directoryOwner(thread.owner) else { changed(fresh); return }
                model.directoryRequest(thread.path+"/respond",body:["accept":accept]) { data in
                    guard model.directoryIdentity == scope, model.directoryOwner(thread.owner) else { return }
                    try thread.verifyResponse(data,accepted:accept)
                    readInbox(rooms)
                }
            }
        }

        private func invite(_ list: ClubPrivate.ContactList,_ person: ClubPrivate.Person) {
            guard valid, newInvite, !confirmingWrite, let rooms, let inbox,
                  let selected = rooms.first(where:{ $0.id == list.room.id }),
                  let path = viewer.contactsPath(selected),
                  !inbox.contains(where:{ $0.group == selected.group && $0.owner == selected.owner && $0.partner.id == person.id }),
                  list.invitation(person,as:viewer,in:selected,allowed:model.directoryOwner) != nil else { return }
            newInvite = false
            verifyInbox { fresh in
                guard model.directoryOwner(selected.owner),
                      !fresh.contains(where:{ $0.group == selected.group && $0.owner == selected.owner && $0.partner.id == person.id })
                else { changed(fresh); return }
                model.directoryRequest(path) { data in
                    guard model.directoryIdentity == scope, confirmingWrite else { return }
                    let current = try ClubPrivate.ContactList(data,viewer:viewer,room:selected,allowed:model.directoryOwner)
                    guard let body = current.invitation(person,as:viewer,in:selected,allowed:model.directoryOwner)
                    else { changed(fresh); return }
                    model.directoryRequest(ClubPrivate.invitations,body:body) { response in
                        guard model.directoryIdentity == scope, model.directoryOwner(selected.owner) else { return }
                        try current.verify(response,recipient:person)
                        readInbox(rooms)
                    }
                }
            }
        }

        private var tabs: some View {
            let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:4)) : AnyLayout(HStackLayout(spacing:4))
            return layout {
                ForEach([false,true],id:\.self) { direct in
                    let selected = direct == privateTab
                    Button {
                        privateTab = direct
                        if direct && inbox == nil && !confirmingWrite { refresh() }
                    } label: {
                        Text(direct ? "Ιδιωτικά" : "Ομάδες").font(Style.label(15))
                            .frame(maxWidth:.infinity,minHeight:44)
                            .foregroundStyle(selected ? Style.ink : Color.white)
                            .background(selected ? Style.gold : Color.clear,in:RoundedRectangle(cornerRadius:14))
                    }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
                }
            }.padding(4).background(Style.raised,in:RoundedRectangle(cornerRadius:18))
        }

        private func groupRow(_ room: ClubChat.Room,players: Bool) -> some View {
            let subtitle = players ? "Μαζί με το επιτελείο · "+(ClubAgenda.owners[room.owner] ?? "") : "Κοινή συζήτηση"
            return Button {
                guard valid, model.directoryOwner(room.owner), room.path(role:viewer.role,teamOnly:players) != nil else { return }
                channel = .group(room,players:players)
            } label: {
                HStack(spacing:12) {
                    if players {
                        Image(systemName:"person.2").foregroundStyle(Style.gold).frame(width:44,height:44)
                            .background(Style.raised,in:RoundedRectangle(cornerRadius:14)).accessibilityHidden(true)
                    } else {
                        Image("crest-512").resizable().scaledToFit().frame(width:44,height:44).accessibilityHidden(true)
                    }
                    VStack(alignment:.leading,spacing:4) {
                        Text(verbatim:players ? room.name+" · Παίκτες" : Style.roomName(room)).font(Style.label(17))
                        Text(verbatim:subtitle).font(.subheadline).foregroundStyle(Style.muted)
                    }.multilineTextAlignment(.leading)
                    Spacer(minLength:4)
                    Image(systemName:"chevron.right").foregroundStyle(Style.muted)
                }.frame(minHeight:72).contentShape(Rectangle())
            }.buttonStyle(.plain)
        }

        @ViewBuilder private var groupList: some View {
            if let rooms {
                let query = ClubAnnouncements.folded(search.trimmingCharacters(in:.whitespacesAndNewlines))
                let matches = rooms.filter { query.isEmpty || ClubAnnouncements.folded(Style.roomName($0)).contains(query) }
                HStack(spacing:10) {
                    Image(systemName:"magnifyingglass").foregroundStyle(Style.muted)
                    TextField("Αναζήτηση ομάδας",text:$search).autocorrectionDisabled()
                    if !search.isEmpty {
                        Button { search = "" } label: {
                            Image(systemName:"xmark.circle.fill").frame(width:44,height:44)
                        }.accessibilityLabel("Καθαρισμός αναζήτησης")
                    }
                }.padding(.horizontal,14).frame(minHeight:50).background(Style.raised,in:RoundedRectangle(cornerRadius:16))
                if matches.isEmpty {
                    Text(rooms.isEmpty ? "Δεν υπάρχουν διαθέσιμες ομάδες." : "Δεν βρέθηκε ομάδα.").foregroundStyle(Style.muted)
                }
                LazyVStack(spacing:0) {
                    ForEach(matches) { room in
                        groupRow(room,players:false)
                        Divider()
                        if ClubChat.players(viewer.role) {
                            groupRow(room,players:true)
                            Divider()
                        }
                    }
                }
            }
        }

        private func context(_ thread: Thread) -> String {
            let team = rooms?.first { $0.owner == thread.owner && $0.group == thread.group }
            let name = team.map(Style.roomName) ?? ClubAgenda.owners[thread.owner] ?? ""
            return name+" · "+(MemberSession.clubRoles[thread.partner.role] ?? "")
        }

        @ViewBuilder private func threads(_ rows: [Thread],title: String) -> some View {
            if !rows.isEmpty {
                if privateTab {
                    Text(title.uppercased(with:Locale(identifier:"el_GR"))).font(Style.label(13))
                        .tracking(1).foregroundStyle(Style.gold).accessibilityAddTraits(.isHeader)
                } else { Style.title(title,size:28) }
                LazyVStack(spacing:0) {
                    ForEach(rows) { thread in
                        let prompt = thread.initiator ? "Στάλθηκε πρόσκληση" : "Αναμένει απάντηση"
                        let pending = thread.status == .pending
                        Button {
                            guard valid, model.directoryOwner(thread.owner), inbox?.contains(thread) == true else { return }
                            if thread.canRespond { invitation = thread }
                            else if !pending { channel = .direct(thread) }
                        } label: {
                            HStack(spacing:8) {
                                Style.detail(thread.partner,context:pending ? prompt+" · "+context(thread) : context(thread))
                                Spacer(minLength:4)
                                Image(systemName:pending && thread.initiator ? "clock" : "chevron.right")
                                    .foregroundStyle(Style.muted)
                            }.frame(minHeight:68).contentShape(Rectangle())
                        }.buttonStyle(.plain).disabled(pending && thread.initiator)
                        Divider()
                    }
                }
            }
        }

        @ViewBuilder private var bodyContent: some View {
            HStack(alignment:.top) {
                Style.title(privateTab ? "Ιδιωτικά μηνύματα" : "Μηνύματα")
                Spacer(minLength:4)
                Button { refresh() } label: {
                    Image(systemName:"arrow.clockwise").frame(width:44,height:44)
                }.accessibilityLabel("Ανανέωση συνομιλιών")
            }
            tabs
            if !privateTab { groupList }
            if let inbox {
                let requests = inbox.filter { $0.status == .pending && (privateTab || $0.canRespond) }
                threads(requests,title:"Προσκλήσεις")
                if privateTab {
                    if inbox.isEmpty { Text("Δεν υπάρχουν ακόμη ιδιωτικές συνομιλίες.").foregroundStyle(Style.muted) }
                    threads(inbox.filter { $0.status == .accepted },title:"Συζητήσεις")
                }
                if viewer.canInvite && rooms?.isEmpty == false {
                    Button { newInvite = true } label: {
                        Label("Νέα ιδιωτική πρόσκληση",systemImage:"person.badge.plus")
                    }.buttonStyle(MemberButton(primary:false)).padding(.top,10)
                }
            } else if !model.busy {
                if confirmingWrite {
                    Text("Η αλλαγή δεν επιβεβαιώθηκε. Ανανέωσε τις συνομιλίες πριν συνεχίσεις.").foregroundStyle(Style.muted)
                }
                Button("Επανάληψη ανάγνωσης") { refresh() }.buttonStyle(MemberButton(primary:false))
            }
        }

        var body: some View {
            VStack(alignment:.leading,spacing:16) { bodyContent }
                .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
                .disabled(model.busy)
                .onAppear {
                    guard !loaded else { return }
                    loaded = true
                    // openTeamChat has revalidated this room and its name on selection.
                    if let landing = model.directoryLanding, model.directoryOwner(landing.owner) {
                        channel = .group(landing)
                    } else { refresh() }
                }
                .fullScreenCover(item:$channel,onDismiss:{
                    if model.directoryIdentity == scope, model.directoryLanding != nil {
                        model.back()
                    } else if inbox == nil, let rooms { readInbox(rooms) }
                }) { target in
                    if model.directoryIdentity == scope && model.directoryOwner(target.owner) {
                        ClubConversation(model:model,scope:scope,viewer:viewer,channel:target)
                    }
                }
                .sheet(item:$invitation) { thread in
                    if model.directoryIdentity == scope, model.directoryOwner(thread.owner), thread.canRespond {
                        ClubInvitationReview(person:thread.partner,context:context(thread),
                                             close:{ invitation = nil },submit:{ respond(thread,accept:$0) })
                    }
                }
                .fullScreenCover(isPresented:$newInvite) {
                    if model.directoryIdentity == scope, viewer.canInvite, let rooms, let inbox {
                        ClubPrivateInvite(model:model,scope:scope,viewer:viewer,rooms:rooms,inbox:inbox,submit:invite)
                    }
                }
        }
    }
}
#endif
