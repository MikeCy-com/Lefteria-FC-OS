#if !PLAYER_X
import SwiftUI

private let clubGold = Color(red:246/255,green:187/255,blue:56/255)
private let clubSurface = Color(white:28/255)
private let clubInk = Color(white:8/255)
private func heading(_ points: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:points,relativeTo:.title)
}

/// Scope controls never broaden the workspace selected on Home.
private struct ClubScopePills: View {
    let labels: [String]
    let selected: String
    let choose: (String) -> Void
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:4)) : AnyLayout(HStackLayout(spacing:4))
        layout {
            ForEach(labels,id:\.self) { id in
                let current = selected == id
                Button {
                    if !current { choose(id) }
                } label: {
                    Text(ClubAgenda.owners[id] ?? "Όλα").font(.custom("FiraSans-SemiBold",size:14,relativeTo:.body))
                        .frame(maxWidth:.infinity,minHeight:44)
                        .foregroundStyle(current ? clubInk : .white)
                        .background(current ? clubGold : Color.clear,in:RoundedRectangle(cornerRadius:12))
                }.buttonStyle(.plain)
                 .accessibilityAddTraits(current ? .isSelected : [])
            }
        }.padding(4).background(clubSurface,in:RoundedRectangle(cornerRadius:16))
    }
}

@MainActor
struct ClubTeams: View {
    @ObservedObject var model: MemberSession
    @Environment(\.openURL) private var openURL
    @State private var rooms: [ClubChat.Room]?
    @State private var query = ""
    @State private var filter = ""
    @State private var office = false

    private var matched: [ClubChat.Room] {
        let term = ClubAnnouncements.folded(query.trimmingCharacters(in:.whitespacesAndNewlines))
        return (rooms ?? []).filter { room in
            let label = room.name+" "+(ClubAgenda.owners[room.owner] ?? "")
            return model.managedClubs.contains(room.owner) && (filter.isEmpty || filter == room.owner)
                && (term.isEmpty || ClubAnnouncements.folded(label).contains(term))
        }
    }

    private func reload() {
        rooms = nil
        model.loadTeams { rooms = $0 }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text("Ομάδες και τμήματα").font(heading(36)).accessibilityAddTraits(.isHeader)
            HStack(spacing:12) {
                Image(systemName:"magnifyingglass").foregroundStyle(.secondary)
                TextField("Αναζήτηση ομάδας",text:$query).autocorrectionDisabled()
                if !query.isEmpty {
                    Button { query = "" } label: {
                        Image(systemName:"xmark.circle.fill").frame(width:44,height:44)
                    }.accessibilityLabel("Καθαρισμός αναζήτησης")
                }
            }.padding(.horizontal,14).frame(minHeight:52).background(clubSurface,in:RoundedRectangle(cornerRadius:16))
            if model.managedClubs.count > 1 {
                ClubScopePills(labels:[""]+model.managedClubs,selected:filter) { filter = $0 }
            }
            if rooms != nil {
                let items = matched
                if items.isEmpty { Text("Δεν βρέθηκαν ομάδες.").foregroundStyle(.secondary) }
                LazyVStack(alignment:.leading,spacing:0) {
                    ForEach(items) { room in
                        Button { model.openTeamChat(room) } label: {
                            HStack(spacing:12) {
                                Image(systemName:"tshirt").foregroundStyle(clubGold)
                                    .frame(width:44,height:44).background(clubSurface,in:RoundedRectangle(cornerRadius:13))
                                VStack(alignment:.leading,spacing:4) {
                                    Text(room.name).font(.custom("FiraSans-SemiBold",size:17,relativeTo:.body))
                                    Text(ClubAgenda.owners[room.owner] ?? "").font(.subheadline).foregroundStyle(.secondary)
                                }
                                Spacer(minLength:6)
                                Image(systemName:"chevron.right").foregroundStyle(.secondary).font(.caption)
                            }.frame(minHeight:72).contentShape(Rectangle())
                        }.buttonStyle(.plain).accessibilityHint("Άνοιγμα κοινής συζήτησης")
                        Divider()
                    }
                }
            }
            Button { office = true } label: {
                Label("Διαχείριση τμημάτων",systemImage:"arrow.up.right")
            }.buttonStyle(MemberButton(primary:false))
            Button("Ανανέωση λίστας") { reload() }.frame(maxWidth:.infinity,minHeight:44).foregroundStyle(clubGold)
        }
        .onAppear { if rooms == nil { reload() } }
        .confirmationDialog("Χρειάζεται ξεχωριστή σύνδεση διαχειριστή",isPresented:$office,titleVisibility:.visible) {
            if Client.configured {
                Button("Άνοιγμα στο πρόγραμμα περιήγησης") {
                    guard model.screen == .clubGroups, model.canNavigate, !model.managedClubs.isEmpty,
                          let url = URL(string:Client.club+"/admin/groups"), url.host == Client.clubHost else { return }
                    openURL(url)
                }
            }
            Button("Ακύρωση",role:.cancel) {}
        } message: {
            Text(Client.configured ? "Ισχύουν τα δικαιώματα του λογαριασμού διαχείρισης." :
                 "Δεν έχει ρυθμιστεί η διεύθυνση του συλλόγου.")
        }
    }
}

@MainActor
struct ClubPollScreen: View {
    @ObservedObject var model: MemberSession

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text("Δημοσκοπήσεις").font(heading(36)).accessibilityAddTraits(.isHeader)
            if let label = ClubAgenda.owners[model.pollOwner] {
                VStack(alignment:.leading,spacing:6) {
                    Spacer(minLength:86)
                    Text(label.uppercased(with:Locale(identifier:"el_GR")))
                        .font(.custom("FiraSans-SemiBold",size:13,relativeTo:.subheadline))
                        .tracking(1).foregroundStyle(clubGold)
                    Text("Η γνώμη σου μετράει").font(heading(31))
                }
                .padding(18).frame(maxWidth:.infinity,minHeight:185,alignment:.bottomLeading)
                .background {
                    ZStack {
                        Image("club_home_family").resizable().scaledToFill().accessibilityHidden(true)
                        LinearGradient(colors:[.clear,clubInk.opacity(0.94)],startPoint:.top,endPoint:.bottom)
                    }
                }.clipShape(RoundedRectangle(cornerRadius:20))
            }
            if model.pollOwners.count>1 {
                ClubScopePills(labels:model.pollOwners,selected:model.pollOwner) { model.loadPolls($0) }
            }
            if !model.pollMessage.isEmpty {
                Text(model.pollMessage).foregroundStyle(clubGold).accessibilityAddTraits(.isStaticText)
            }
            if let items = model.ballots {
                if items.isEmpty {
                    Text(model.pollOwners.isEmpty ? "Δεν βρέθηκε ενεργό τμήμα." : "Δεν υπάρχει ενεργή δημοσκόπηση.")
                        .foregroundStyle(.secondary)
                }
                LazyVStack(alignment:.leading,spacing:22) {
                    ForEach(items) { poll in
                        ClubBallot(model:model,poll:poll,revision:model.pollRevision)
                        Divider()
                    }
                }.id(model.pollRevision)
            }
            Button("Ανανέωση") { model.loadPolls() }.buttonStyle(MemberButton(primary:false))
        }
    }
}

@MainActor
private struct ClubBallot: View {
    @ObservedObject var model: MemberSession
    let poll: ClubPolls.Poll
    let revision: Int
    @State private var picks: Set<UUID>
    @State private var confirming = false
    @State private var closed = false

    init(model: MemberSession,poll: ClubPolls.Poll,revision: Int) {
        self.model = model
        self.poll = poll
        self.revision = revision
        _picks = State(initialValue:poll.previous)
    }

    private func option(_ choice: ClubPolls.Option) -> some View {
        let chosen = picks.contains(choice.id)
        let icon = poll.multi ? (chosen ? "checkmark.square.fill" : "square") : (chosen ? "checkmark.circle.fill" : "circle")
        return Button {
            if poll.multi && chosen { picks.remove(choice.id) }
            else if poll.multi { picks.insert(choice.id) }
            else { picks = [choice.id] }
        } label: {
            VStack(alignment:.leading,spacing:6) {
                HStack(spacing:12) {
                    Image(systemName:icon).foregroundStyle(clubGold)
                    Text(choice.label).font(.custom("FiraSans-SemiBold",size:17,relativeTo:.body))
                        .multilineTextAlignment(.leading)
                    Spacer(minLength:4)
                }.frame(minHeight:48)
                if !poll.previous.isEmpty {
                    ProgressView(value:choice.percent,total:100).tint(clubGold).accessibilityHidden(true)
                    Text(String(format:"%.1f%% · %d ψήφοι",locale:Locale(identifier:"el_GR"),choice.percent,choice.votes))
                        .font(.footnote).foregroundStyle(.secondary)
                }
            }.frame(maxWidth:.infinity,alignment:.leading).contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityAddTraits(chosen ? .isSelected : []).disabled(closed)
    }

    private var summary: String {
        let rows = poll.options.filter { picks.contains($0.id) }.map(\.label)
        return ([poll.question]+rows).joined(separator:"\n\n")
    }

    var body: some View {
        VStack(alignment:.leading,spacing:10) {
            Text(poll.question).font(heading(27)).accessibilityAddTraits(.isHeader)
            if !poll.details.isEmpty { Text(poll.details).foregroundStyle(.secondary) }
            Text(poll.multi ? "Πολλαπλές επιλογές" : "Μία επιλογή").font(.subheadline).foregroundStyle(clubGold)
            if let expires = poll.expires {
                Text("Λήξη \(expires, format:.dateTime.day().month().hour().minute())").font(.footnote)
            }
            ForEach(poll.options) { item in
                option(item)
                Divider()
            }
            Text("Συμμετοχές · \(poll.total)").font(.subheadline).foregroundStyle(.secondary)
            Button(closed ? "Η ψηφοφορία έληξε" : (poll.previous.isEmpty ? "Υποβολή ψήφου" : "Αλλαγή ψήφου")) {
                confirming = true
            }.buttonStyle(MemberButton(primary:true))
             .disabled(closed || poll.command(picks,at:Date()) == nil)
             .opacity(closed || poll.command(picks,at:Date()) == nil ? 0.55 : 1)
        }
        .task(id:poll.expires) {
            guard let end = poll.expires else { return }
            while end > Date() && !Task.isCancelled {
                let delay = max(0.01,min(end.timeIntervalSinceNow,3600))
                do { try await Task.sleep(nanoseconds:UInt64(delay*1_000_000_000)) } catch { return }
            }
            if !Task.isCancelled { closed = true; confirming = false }
        }
        .confirmationDialog("Επιβεβαίωση ψήφου",isPresented:$confirming,titleVisibility:.visible) {
            Button("Υποβολή") { model.confirmVote(poll,picks:picks,revision:revision) }
            Button("Ακύρωση",role:.cancel) {}
        } message: { Text(verbatim:summary) }
    }
}
#endif
