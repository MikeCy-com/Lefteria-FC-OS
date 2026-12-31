#if !PLAYER_X
import SwiftUI

private let gold = Color(red:246/255,green:187/255,blue:56/255)
private let surface = Color(white:28/255)
private let muted = Color(white:0.74)
private let ink = Color(white:8/255)

private func display(_ size: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title)
}

private func labelFont(_ size: CGFloat = 16) -> Font {
    .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
}

struct ClubKit: View {
    var body: some View {
        Text("Επίσημη εμφάνιση").font(display(36)).accessibilityAddTraits(.isHeader)
        Image("club_kit").resizable().scaledToFit()
            .clipShape(RoundedRectangle(cornerRadius:20))
            .accessibilityLabel("Η εμφάνιση της Λευτεριάς FC")
        Text("ELDERA  /  ΛΕΥΤΕΡΙΑ FC").font(labelFont(13)).tracking(1).foregroundStyle(gold)
        ForEach(["Κίτρινη φανέλα με το σήμα αριστερά στο στήθος","Μαύρο παντελονάκι","Κίτρινες κάλτσες"],id:\.self) { part in
            Label(part,systemImage:"checkmark").font(labelFont()).tint(gold)
            Divider()
        }
        Label("Πάρε μαζί σου επικαλαμίδες και νερό.",systemImage:"shield")
            .padding().frame(maxWidth:.infinity,alignment:.leading)
            .background(surface,in:RoundedRectangle(cornerRadius:18))
    }
}

/// The role views share the signed-in calendar, its current child or workspace, and its expiry.
@MainActor
struct ClubHome: View {
    typealias Card = MemberSession.HomeAgenda
    @ObservedObject var model: MemberSession
    let choose: (MemberNavigation.Route) -> Void
    @Environment(\.dynamicTypeSize) private var size
    @Environment(\.openURL) private var openURL
    @State private var admin: String?
    @State private var monthlyDetails = false

    private var parent: Bool { model.role == "parent" }
    private var player: Bool { model.role == "player" }
    private var management: Bool { model.role == "management" }
    private var coach: Bool { model.role == "coach" }
    private var asset: String { "club_home_" + (parent ? "family" : model.role) }
    private var horizontal: AnyLayout {
        size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:8)) : AnyLayout(HStackLayout(spacing:8))
    }
    private var scopeTitle: String {
        ClubAgenda.owners[model.organizationFilter ?? model.organization?.owner ?? ""] ?? "Όλος ο σύλλογος"
    }

    var body: some View {
        VStack(alignment:.leading,spacing:12) {
            if !model.agendaReady {
                if management { workspace }
            } else if model.homePanel {
                panel
            } else {
                hero(model.homeAgenda)
                if management { workspace }
                if let card = model.homeAgenda {
                    if management { today(card) }
                    else if let next = card.next {
                        if player { playerEvent(card,next) }
                        event(card,next)
                        if coach { participation(card,next) }
                        if parent || player { reply(card,next) }
                    } else {
                        Text(card.partial ? "Δεν βρέθηκε επόμενη δραστηριότητα στη σελίδα." :
                             "Δεν υπάρχει άλλη προγραμματισμένη δραστηριότητα αυτόν τον μήνα.")
                            .foregroundStyle(muted)
                        if parent || (player && card.goalTarget != nil) { kit }
                    }
                } else { loadState }
                shortcuts
                if let card = model.homeAgenda, card.partial {
                    Text("Στοιχεία πρώτης σελίδας του μήνα").font(.footnote).foregroundStyle(muted)
                }
            }
        }
        .font(.custom("FiraSans-Regular",size:16,relativeTo:.body))
        .frame(maxWidth:.infinity,alignment:.leading)
        .task(id:model.homeAgenda?.expires) {
            if let expires = model.homeAgenda?.expires { await model.expireAgenda(expires) }
        }
        .confirmationDialog("Χρειάζεται ξεχωριστή σύνδεση διαχειριστή",
            isPresented:Binding(get:{ admin != nil },set:{ if !$0 { admin = nil } }),
            titleVisibility:.visible,presenting:admin) { path in
                Button("Άνοιγμα στο πρόγραμμα περιήγησης") {
                    guard management, model.agendaReady, model.canNavigate, Client.configured,
                          let url = URL(string:Client.club+"/admin"+(path.isEmpty ? "" : "/"+path)), url.host == Client.clubHost else { return }
                    openURL(url)
                }
                Button("Ακύρωση",role:.cancel) {}
            } message: { _ in
                Text(Client.configured ? "Η πρόσβαση εξαρτάται από τα δικαιώματα του λογαριασμού διαχείρισης." :
                        "Δεν έχει ρυθμιστεί η διεύθυνση του συλλόγου.")
            }
    }

    @ViewBuilder private var loadState: some View {
        if model.homeReadFailed {
            Text(model.dailySummary).foregroundStyle(muted)
            Button("Ανανέωση προγράμματος") { model.retryHomeAgenda() }.buttonStyle(MemberButton(primary:true))
            if model.homeSelectionFailed {
                Button("Επιλογή από την αρχή") { model.resetHomeChild() }.buttonStyle(MemberButton(primary:false))
            }
        } else { ProgressView("Έλεγχος προγράμματος…").tint(gold) }
    }

    @ViewBuilder private var workspace: some View {
        if let scope = model.organization {
            if scope.combined {
                let choices: [String?] = [nil] + scope.options.sorted(by:>).map { Optional($0) }
                horizontal {
                    ForEach(choices,id:\.self) { owner in
                        let selected = model.organizationFilter == owner
                        Button {
                            if !selected { model.filterOrganization(owner) }
                        } label: {
                            Text(ClubAgenda.owners[owner ?? ""] ?? "Όλα").font(labelFont(14))
                                .minimumScaleFactor(0.82).frame(maxWidth:.infinity,minHeight:44)
                                .foregroundStyle(selected ? ink : Color.white)
                                .background(selected ? gold : Color.clear,in:RoundedRectangle(cornerRadius:14))
                        }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected : [])
                    }
                }.padding(4).background(surface,in:RoundedRectangle(cornerRadius:18))
            } else {
                if scope.requiresSelection || model.homePanel {
                    Text(ClubAgenda.owners[scope.owner ?? ""] ?? "Επίλεξε οργανισμό").font(labelFont())
                }
                ForEach(scope.options,id:\.self) { id in
                    if id != scope.owner, let name = ClubAgenda.owners[id] {
                        row(name,"building.2") { model.selectOrganization(id) }
                    }
                }
            }
        } else { row("Έλεγχος οργανισμού","arrow.clockwise") { model.refresh() } }
    }

    private func hero(_ card: Card?) -> some View {
        let next = card?.next
        let date = management ? ClubDay.today() : next?["date"] ?? ClubDay.today()
        let title = management ? scopeTitle : player ? model.name :
            next?["title"] ?? (parent ? "Η οικογένειά μου" : "Η ομάδα μου")
        return VStack(alignment:.leading,spacing:6) {
            if let card, let family = card.family, let current = family.current {
                Menu {
                    ForEach(family.profiles) { profile in
                        Button(profile.label) { model.chooseHomeChild(profile.id,sequence:card.sequence) }
                    }
                } label: {
                    HStack(spacing:8) {
                        Image(systemName:"person")
                        Text(current.label).font(labelFont(14)).lineLimit(2)
                        Image(systemName:"chevron.down").font(.caption)
                    }.padding(.horizontal,14).frame(minHeight:44).background(ink.opacity(0.82),in:Capsule())
                     .overlay(Capsule().stroke(.white.opacity(0.35)))
                }.buttonStyle(.plain).accessibilityHint("Επιλογή παιδιού")
            }
            Spacer(minLength:parent ? 40 : 88)
            Text(player ? (ClubAgenda.owners[card?.owner ?? ""] ?? "Λευτεριά FC").uppercased() :
                    ClubAgenda.label(date,day:true).uppercased(with:Locale(identifier:"el_GR")))
                .font(labelFont(13)).tracking(1).foregroundStyle(gold)
            Text(title).font(display(management || coach ? 40 : 46))
                .fixedSize(horizontal:false,vertical:true).lineSpacing(-2)
                .shadow(color:.black.opacity(0.7),radius:3).accessibilityAddTraits(.isHeader)
        }.padding(.horizontal,20).padding(.top,13).padding(.bottom,5)
         .frame(maxWidth:.infinity,minHeight:management ? 179 : 209,alignment:.bottomLeading)
         .background {
            GeometryReader { geo in
                Image(asset).resizable().scaledToFill()
                    .frame(width:geo.size.width,height:geo.size.height,alignment:.topTrailing).clipped()
                LinearGradient(colors:[ink.opacity(0.72),.clear],startPoint:.leading,endPoint:.trailing)
                LinearGradient(colors:[.clear,ink.opacity(0.12),ink],startPoint:.top,endPoint:.bottom)
            }.accessibilityHidden(true)
         }.padding(.horizontal,-20)
    }

    private func playerEvent(_ card: Card,_ next: Record) -> some View {
        VStack(alignment:.leading,spacing:10) {
            Text(ClubAgenda.label(String(card.day.prefix(7)))).font(.footnote).foregroundStyle(muted)
            monthlyCounts(card)
            Divider()
            HStack {
                Text(next["title"]).font(display(25))
                Spacer()
                Text(next["date"] == card.day ? "ΣΗΜΕΡΑ" : ClubAgenda.label(next["date"],day:true))
                    .font(labelFont(13)).foregroundStyle(gold)
            }
        }
    }

    private func time(_ title: String,_ value: String,accent: Bool = false) -> some View {
        VStack(alignment:accent ? .trailing : .leading,spacing:0) {
            Text(title).font(.footnote).foregroundStyle(muted)
            Text(String(value.prefix(5))).font(display(42)).foregroundStyle(accent ? gold : Color.white)
        }
    }

    @ViewBuilder private func event(_ card: Card,_ next: Record) -> some View {
        Button { model.openAgenda(.next,sequence:card.sequence) } label: {
            VStack(alignment:.leading,spacing:10) {
                horizontal {
                    if !next["arrival_time"].isEmpty {
                        time("Άφιξη",next["arrival_time"])
                        if !size.isAccessibilitySize {
                            HStack(spacing:0) {
                                Circle().stroke(muted,lineWidth:2).frame(width:7,height:7)
                                Rectangle().frame(height:1).foregroundStyle(muted.opacity(0.6))
                                Image(systemName:"chevron.right").font(.caption).foregroundStyle(gold)
                            }.accessibilityHidden(true)
                        }
                    }
                    if !next["start_time"].isEmpty { time("Έναρξη",next["start_time"],accent:true) }
                }
                if !next["location"].isEmpty {
                    Divider()
                    HStack(spacing:12) {
                        Image(systemName:"mappin").foregroundStyle(gold)
                        Text(next["location"]).font(labelFont())
                        Spacer()
                        Image(systemName:"arrow.up.right").foregroundStyle(muted).font(.caption)
                    }.frame(minHeight:34)
                }
                Divider()
            }.frame(maxWidth:.infinity,minHeight:44,alignment:.leading).contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityHint("Άνοιγμα δραστηριότητας")
        if parent || (player && card.goalTarget != nil) { kit }
    }

    private var kit: some View {
        row("Επίσημη εμφάνιση","tshirt") { model.openKit() }
    }

    @ViewBuilder private func reply(_ card: Card,_ item: Record) -> some View {
        if ClubAgenda.canReply(item,role:model.role,selected:card.selected),
           let current = ClubDay.ownReply(item,selected:card.selected) {
            VStack(alignment:.leading,spacing:7) {
                Text(parent ? "Θα συμμετάσχει το παιδί;" : "Θα συμμετάσχεις;")
                    .font(display(24)).accessibilityAddTraits(.isHeader)
                horizontal {
                    ForEach([ClubAgenda.Answer.going,.away],id:\.self) { value in
                        let selected = current == value
                        let title = parent ? (value == .going ? "Θα έρθει" : "Δεν θα έρθει") :
                            (value == .going ? "Πάω" : "Δεν πάω")
                        Button {
                            model.openAgenda(.next,sequence:card.sequence,action:.reply(value.rawValue))
                        } label: {
                            HStack(spacing:6) {
                                if selected { Image(systemName:"checkmark") }
                                Text(title).font(labelFont())
                            }.frame(maxWidth:.infinity,minHeight:48)
                             .foregroundStyle(selected ? ink : Color.white)
                             .background(selected ? gold : surface,in:RoundedRectangle(cornerRadius:16))
                        }.buttonStyle(.plain).disabled(selected)
                         .accessibilityAddTraits(selected ? .isSelected : [])
                    }
                }
            }
        }
    }

    @ViewBuilder private func participation(_ card: Card,_ next: Record) -> some View {
        if model.responseTarget(next) != nil {
            row("Δηλώσεις συμμετοχής","person.2") {
                model.openAgenda(.next,sequence:card.sequence,action:.players)
            }
            if let counts = model.homeCounts {
                horizontal {
                    metric("Ναι",counts[.going] ?? 0,true)
                    metric("Όχι",counts[.away] ?? 0)
                    metric("Εκκρεμεί",counts[.pending] ?? 0)
                }
            }
        }
    }

    private func quick(_ title: String,_ symbol: String,_ primary: Bool = false,
                       perform: @escaping () -> Void) -> some View {
        Button(action:perform) {
            VStack(spacing:6) {
                Image(systemName:symbol).font(.system(size:18,weight:.medium))
                    .foregroundStyle(primary ? ink : gold)
                Text(title).font(display(17)).minimumScaleFactor(0.8)
                    .fixedSize(horizontal:false,vertical:true)
            }.padding(.horizontal,3).padding(.vertical,7)
             .frame(maxWidth:.infinity,minHeight:66).foregroundStyle(primary ? ink : Color.white)
             .background(primary ? gold : surface,in:RoundedRectangle(cornerRadius:16))
             .overlay(RoundedRectangle(cornerRadius:16).stroke(Color.white.opacity(0.09)))
        }.buttonStyle(.plain)
    }

    private var shortcuts: some View {
        horizontal {
            if parent {
                quick("Χρεώσεις","wallet.pass",true) { choose(.finance) }
            } else if player { quick("PlayerX","arrow.up.forward.app",true) { choose(.playerX) } }
            else if management { quick("Χρεώσεις","wallet.pass",true) { admin = "finance" } }
            else if let card = model.homeAgenda, let next = card.next,
                    let target = model.responseTarget(next), ClubMatch.path(target) != nil {
                quick("Αποστολή","tshirt",true) { model.openAgenda(.next,sequence:card.sequence,action:.squad) }
            } else { quick("Σήμερα","calendar.badge.clock",true) { choose(.today) } }

            quick("Ανακοινώσεις","megaphone") { choose(.news) }

            if parent { quick("Μαθήματα","book") { choose(.parents) } }
            else if coach { quick("Παρουσίες","checklist") { choose(.report) } }
            else if management { quick("Τμήματα","person.3") { model.openTeams() } }
            else if let card = model.homeAgenda, card.goalTarget != nil {
                quick("Στόχοι","target") { model.openGoals(sequence:card.sequence) }
            } else { quick("Στολή","tshirt") { model.openKit() } }
        }.padding(.top,3)
    }

    private func row(_ title: String,_ symbol: String,detail: String? = nil,
                     perform: @escaping () -> Void) -> some View {
        Button(action:perform) {
            HStack(spacing:12) {
                Image(systemName:symbol).foregroundStyle(gold).frame(width:22)
                VStack(alignment:.leading,spacing:3) {
                    Text(title).font(labelFont())
                    if let detail { Text(detail).font(.footnote).foregroundStyle(muted) }
                }
                Spacer(minLength:4)
                Image(systemName:"chevron.right").font(.caption).foregroundStyle(muted)
            }.frame(maxWidth:.infinity,minHeight:44).contentShape(Rectangle())
        }.buttonStyle(.plain)
    }

    private func metric(_ caption: String,_ count: Int,_ highlight: Bool = false) -> some View {
        VStack(spacing:3) {
            Text(String(count)).font(display(32)).foregroundStyle(highlight ? gold : Color.white)
            Text(caption).font(.custom("FiraSans-Regular",size:13,relativeTo:.footnote)).foregroundStyle(muted)
        }.frame(maxWidth:.infinity).accessibilityElement(children:.combine)
    }

    private func monthlyCounts(_ card: Card) -> some View {
        let active = card.items.filter { !$0.flag("is_cancelled") }
        return horizontal {
            metric("Προπονήσεις",active.filter { $0["kind"] == "training" }.count,true)
            metric("Αγώνες",active.filter { $0["kind"] == "match" }.count)
            metric("Εκδηλώσεις",active.filter { $0["kind"] == "event" }.count)
        }
    }

    private func monthly(_ card: Card) -> some View {
        let month = ClubAgenda.label(String(card.day.prefix(7)))
        return VStack(alignment:.leading,spacing:12) {
            Button { monthlyDetails.toggle() } label: {
                HStack {
                    Text(month.uppercased(with:Locale(identifier:"el_GR"))).font(labelFont(13)).tracking(1)
                    Spacer()
                    Image(systemName:monthlyDetails ? "chevron.up" : "arrow.up.right")
                }.frame(minHeight:44).foregroundStyle(gold)
            }.buttonStyle(.plain)
            monthlyCounts(card)
            if monthlyDetails {
                Divider()
                ForEach([ClubDay.Kind.training,.match,.event],id:\.self) { kind in
                    let rows = card.items.filter { $0["kind"] == kind.rawValue }
                    let active = rows.filter { !$0.flag("is_cancelled") }
                    let before = active.filter { $0["end_date"] < card.day }.count
                    Text(kind.label).font(labelFont())
                    Text("Πριν \(before)  ·  Από σήμερα \(active.count-before)  ·  Ακυρώσεις \(rows.count-active.count)")
                        .font(.footnote).foregroundStyle(muted)
                }
            }
            if card.partial { Text("Στοιχεία πρώτης σελίδας").font(.footnote).foregroundStyle(muted) }
        }.padding(.horizontal,16).padding(.bottom,16)
         .background(LinearGradient(colors:[gold.opacity(0.18),gold.opacity(0.05)],
                                    startPoint:.topLeading,endPoint:.bottomTrailing),in:RoundedRectangle(cornerRadius:20))
    }

    @ViewBuilder private func today(_ card: Card) -> some View {
        let events = card.items.filter { ClubDay.onDay($0,card.day) && !$0.flag("is_cancelled") }
        if events.isEmpty {
            Text(card.partial ? "Δεν βρέθηκε δραστηριότητα για σήμερα στη σελίδα." : model.dailySummary)
                .foregroundStyle(muted)
        } else {
            VStack(spacing:0) {
                ForEach(events.prefix(3).indices,id:\.self) { index in
                    let item = events[index]
                    Button { model.openAgenda(.today,sequence:card.sequence) } label: {
                        HStack(spacing:12) {
                            Text(String(item["start_time"].prefix(5))).font(display(26))
                                .foregroundStyle(index == 0 ? gold : Color.white)
                            VStack(alignment:.leading,spacing:3) {
                                Text(item["title"]).font(labelFont())
                                Text([ClubAgenda.owners[item["organization_id"]] ?? "",item["location"]]
                                    .filter { !$0.isEmpty }.joined(separator:" · ")).font(.footnote).foregroundStyle(muted)
                            }
                            Spacer(minLength:4)
                            Image(systemName:"chevron.right").font(.caption).foregroundStyle(muted)
                        }.frame(minHeight:60).contentShape(Rectangle())
                    }.buttonStyle(.plain).accessibilityHint("Πρόγραμμα ημέρας")
                    if index < min(3,events.count)-1 { Divider() }
                }
                if events.count > 3 {
                    row("Άλλες \(events.count-3) δραστηριότητες","ellipsis") {
                        model.openAgenda(.today,sequence:card.sequence)
                    }
                }
            }
        }
    }

    @ViewBuilder private var panel: some View {
        Text(model.navigation.roleTab?.label ?? model.scheduleTitle)
            .font(display(36)).accessibilityAddTraits(.isHeader)
        if management { workspace }
        if let card = model.homeAgenda {
            if let family = card.family {
                if family.profiles.isEmpty {
                    Text("Δεν υπάρχει συνδεδεμένο παιδί.").foregroundStyle(muted)
                    row("Ανανέωση","arrow.clockwise") { model.glance() }
                }
                ForEach(family.profiles) { profile in
                    let active = profile.id == family.current?.id
                    row(profile.label,active ? "checkmark.circle.fill" : "person.crop.circle",
                        detail:ClubAgenda.owners[profile.child.organization]) {
                        model.chooseHomeChild(profile.id,sequence:card.sequence)
                    }.accessibilityAddTraits(active ? .isSelected : [])
                     .accessibilityHint(active ? "Άνοιγμα προγράμματος" : "Επιλογή παιδιού")
                }
                if family.profiles.count > 1 {
                    row("Χρεώσεις για όλα τα παιδιά","wallet.pass") { model.finances(nil) }
                }
            }
            if let target = card.goalTarget {
                row("Αθλητικοί στόχοι","target",detail:target.name) { model.openGoals(sequence:card.sequence) }
            }
            if card.pending > 0 {
                row("Χωρίς απάντηση · \(card.pending)","calendar.badge.clock") {
                    model.openAgenda(.pending,sequence:card.sequence)
                }
            }
            if coach {
                row("Οι παίκτες μου","person.2",detail:"Στόχοι, καθοδήγηση και αναφορές") {
                    model.openCoachRoster(sequence:card.sequence)
                }
            }
            if management {
                row("Αναφορές και εγκρίσεις","chart.bar",detail:"Ατομικές αναφορές και επιβεβαιωμένα σκορ") {
                    model.loadReports(ClubAgenda.current(),games:true)
                }
            }
            if player || (parent && card.family?.current != nil) {
                if !card.selected.isEmpty {
                    row("Διακρίσεις","trophy",detail:parent ? card.family?.current?.label : "Συλλογή και ιστορικό") {
                        model.openPlayerDetail(sequence:card.sequence,awards:true)
                    }
                    row(parent ? "Αναφορές προπονητή" : "Καθοδήγηση προπονητή","text.bubble",
                        detail:parent ? card.family?.current?.label : "Προσωπικά μηνύματα") {
                        model.openPlayerDetail(sequence:card.sequence,awards:false)
                    }
                }
            }
            if player { ClubRoster(model:model,card:card).id(card.sequence) }
            if coach || management {
                if let next = card.next, model.responseTarget(next) != nil {
                    row("Δηλώσεις ανά παίκτη","person.2",detail:next["title"]) {
                        model.openAgenda(.next,sequence:card.sequence,action:.players)
                    }
                }
            }
            monthly(card)
            if management { today(card) }
        } else { loadState }
        if management { office }
    }

    @ViewBuilder private var office: some View {
        Text("Γραφείο συλλόγου").font(display(25)).accessibilityAddTraits(.isHeader)
        Text("Ξεχωριστή σύνδεση διαχειριστή").font(.footnote).foregroundStyle(muted)
        row("Πλήρης διαχείριση","square.grid.2x2",detail:"Όλες οι διαθέσιμες ενότητες") { admin = "" }
        row("Παίκτες και χρήστες","person.2") { admin = "users" }
        row("Παρουσίες","checklist") { admin = "attendance" }
        row("Διαχείριση αγώνων","sportscourt",detail:"Γραφείο συλλόγου στον ιστό") { admin = "matches" }
        row("Προσωπικό","person.3") { admin = "staff" }
        row("Έγγραφα","doc") { admin = "documents" }
        row("Αξιολογήσεις","chart.bar") { admin = "evaluations" }
        if model.organization?.allows("lefteria_fc_academy") == true, model.organizationFilter != "lefteria_fc" {
            row("Γραφείο ακαδημίας","building.2") { admin = "academy-office" }
            row("Αναφορές οικογενειών","person.2") { admin = "family-reports" }
        }
    }
}

/// A player sees their own server-listed teams. A coach sees the assigned player directory only.
@MainActor
private struct ClubRoster: View {
    @ObservedObject var model: MemberSession
    let card: MemberSession.HomeAgenda
    @State private var teams: [Record]?
    @State private var members: [Record]?
    @State private var team: Record?
    @State private var query = ""


    private func reload() {
        members = nil
        model.roster(sequence:card.sequence,team:team) { result in
            if team != nil { members = result }
            else { teams = result }
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:10) {
            if let teams {
                ForEach(teams.indices,id:\.self) { index in
                    let entry = teams[index]
                    Button {
                        team = entry
                        query = ""
                        reload()
                    } label: {
                        HStack {
                            Image(systemName:"tshirt").foregroundStyle(gold)
                            Text(entry["name"]).font(labelFont())
                            Spacer()
                            Image(systemName:team?["id"] == entry["id"] ? "checkmark" : "chevron.right")
                        }.frame(minHeight:44).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
                if teams.isEmpty { Text("Δεν έχει συνδεθεί ομάδα.").foregroundStyle(muted) }
            }
            if let members {
                Text(team?["name"] ?? "Παίκτες").font(display(24))
                TextField("Αναζήτηση παίκτη",text:$query).autocorrectionDisabled()
                    .padding(12).background(surface,in:RoundedRectangle(cornerRadius:14))
                let matches = members.filter { MemberNavigationSearch.contains($0["name"],query) }
                if matches.isEmpty { Text("Δεν βρέθηκαν παίκτες.").foregroundStyle(muted) }
                LazyVStack(alignment:.leading,spacing:8) {
                    ForEach(matches.indices,id:\.self) { index in
                        let person = matches[index]
                        HStack {
                            Image(systemName:"person.crop.circle").foregroundStyle(gold)
                            Text(person["name"]).font(labelFont())
                            Spacer()
                            Text(person["number"])
                                .font(.footnote).foregroundStyle(muted)
                        }.frame(minHeight:44)
                        Divider()
                    }
                }
            } else if (teams == nil || team != nil) && !model.busy {
                Button("Ανανέωση λίστας") { reload() }.buttonStyle(MemberButton(primary:false))
            }
        }.onAppear { if teams == nil && members == nil { reload() } }
    }
}

private enum MemberNavigationSearch {
    static func contains(_ text: String,_ query: String) -> Bool {
        query.isEmpty || ClubAnnouncements.folded(text).contains(ClubAnnouncements.folded(query))
    }
}
#endif
