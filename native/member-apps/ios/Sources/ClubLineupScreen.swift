#if !PLAYER_X
import SwiftUI

private let lineGold = Color(red:246/255,green:187/255,blue:56/255)
private let linePanel = Color(white:0.11)
private func lineHeading(_ pt: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:pt,relativeTo:.title)
}
private func lineStrong(_ pt: CGFloat) -> Font {
    .custom("FiraSans-SemiBold",size:pt,relativeTo:.body)
}

/// The crest is on the wearer's left, with the roster number centred below it.
struct LineKit: View {
    let number: Int
    let starter: Bool
    var body: some View {
        Image(systemName:"tshirt.fill").resizable().scaledToFit().frame(width:39,height:32)
            .foregroundStyle(starter ? Color(red:1,green:232/255,blue:41/255) : Color(white:0.85))
            .overlay {
                Image("crest-512").resizable().scaledToFit().frame(width:6,height:6).offset(x:6,y:-8)
                if number > 0 {
                    Text(String(number)).font(.custom("FiraSans-SemiBold",fixedSize:14))
                        .foregroundStyle(.black).lineLimit(1).minimumScaleFactor(0.42).frame(width:20).offset(y:4)
                }
            }.accessibilityHidden(true)
    }
}

/// A schematic formation for the selected starters. Academy positions stay unset.
private struct LinePitch: View {
    let data: ClubLineup
    let squad: [ClubLineup.Slot]
    let change: ((ClubLineup.Slot) -> Void)?
    var showBench = true
    @Environment(\.dynamicTypeSize) private var size

    private var bands: [[ClubLineup.Slot]] {
        let players = squad.filter(\.starter)
        let shapes: [[Int]] = [[],[1],[1,1],[1,1,1],[1,2,1],[1,2,1,1],[1,2,2,1],
                      [1,2,2,2],[1,3,2,2],[1,3,3,2],[1,3,3,3],[1,4,3,3]]
        if size.isAccessibilitySize { return players.map { [$0] } }
        var start = 0
        return Array(shapes[players.count].map { n in
            defer { start += n }
            return Array(players[start..<(start+n)])
        }.reversed())
    }

    @ViewBuilder private func token(_ slot: ClubLineup.Slot) -> some View {
        if let player = data.members[slot.id] {
            let item = VStack(spacing:4) {
                LineKit(number:player.number,starter:slot.starter)
                Text(verbatim:player.name).font(lineStrong(13)).multilineTextAlignment(.center)
                    .lineLimit(size.isAccessibilitySize ? nil : 2).minimumScaleFactor(0.84)
                if let role = slot.position { Text(verbatim:role).font(.caption).foregroundStyle(lineGold) }
            }.frame(maxWidth:.infinity,minHeight:52).contentShape(Rectangle())
             .accessibilityElement(children:.combine).accessibilityLabel(player.label+" · "+(slot.position ?? (slot.starter ? "Αρχική ομάδα" : "Αναπληρωματικός")))
            if let change {
                Button { change(slot) } label: { item }.buttonStyle(.plain)
                    .accessibilityHint(slot.starter ? "Μεταφορά στις εναλλαγές" : "Προσθήκη στην αρχική ομάδα")
            } else {
                item
            }
        }
    }

    var body: some View {
        let groups = bands
        let bench = squad.filter { !$0.starter }
        VStack(spacing:12) {
            if groups.isEmpty { Text("Χωρίς βασικούς").foregroundStyle(.secondary).frame(minHeight:90) }
            ForEach(groups.indices,id:\.self) { i in
                HStack(alignment:.top,spacing:4) {
                    ForEach(groups[i]) { slot in token(slot) }
                }
            }
        }.frame(maxWidth:.infinity).padding(.vertical,15).padding(.horizontal,6)
            .background {
                Canvas { context, canvas in
                    let w = canvas.width, h = canvas.height, r = min(w,h) * 0.12
                    var marks = Path()
                    marks.addRoundedRect(in:CGRect(x:1,y:1,width:w-2,height:h-2),cornerSize:CGSize(width:14,height:14))
                    marks.move(to:CGPoint(x:1,y:h/2))
                    marks.addLine(to:CGPoint(x:w-1,y:h/2))
                    marks.addEllipse(in:CGRect(x:w/2-r,y:h/2-r,width:r*2,height:r*2))
                    for top in [CGFloat(1),h*0.84-1] {
                        marks.addRect(CGRect(x:w*0.24,y:top,width:w*0.52,height:h*0.16))
                    }
                    context.stroke(marks,with:.color(.white.opacity(0.21)),lineWidth:1)
                }.background(Color(red:0.115,green:0.12,blue:0.09),in:RoundedRectangle(cornerRadius:14))
            }
        if showBench { Text("Εναλλαγές · \(bench.count)").font(lineStrong(17)) }
        if showBench && !bench.isEmpty {
            LazyVGrid(columns:[GridItem(.adaptive(minimum:size.isAccessibilitySize ? 175 : 78))],spacing:14) {
                ForEach(bench) { slot in token(slot) }
            }
        }
    }
}

/// The clock supplies the actual opening group, including promoted reserves.
struct ClubRotationPitch: View {
    let data: ClubLineup
    let field: [String]
    var body: some View {
        if (1...11).contains(field.count), Set(field).count == field.count,
           data.sheet.present.isSuperset(of:field) {
            let rows = field.map { ClubLineup.Slot(id:$0,starter:true,position:nil) }
            LinePitch(data:data,squad:rows,change:nil,showBench:false)
        }
    }
}

private struct LineTable: View {
    let data: ClubLineup
    let rows: [ClubLineup.Stat]
    let edit: ((ClubLineup.Stat) -> Void)?
    @Environment(\.dynamicTypeSize) private var size

    @ViewBuilder private func item(_ row: ClubLineup.Stat) -> some View {
        if let player = data.members[row.id] {
            let present = !data.sheet.confirmed || data.sheet.present.contains(row.id)
            let label = "Λεπτά \(row.minutes) · Γκολ \(row.goals) · Ασίστ \(row.assists)"
            let content = VStack(alignment:.leading,spacing:4) {
                HStack(spacing:6) {
                    LineKit(number:player.number,starter:data.squad.first { $0.id == row.id }?.starter == true)
                    VStack(alignment:.leading,spacing:3) {
                        Text(verbatim:player.name).font(lineStrong(16))
                        if !present { Text("Απών").font(.caption).foregroundStyle(.secondary) }
                    }.frame(maxWidth:.infinity,alignment:.leading)
                    if !size.isAccessibilitySize {
                        Text(String(row.minutes)).frame(width:44)
                        Text(String(row.goals)).frame(width:34)
                        Text(String(row.assists)).frame(width:40)
                    }
                }
                if size.isAccessibilitySize { Text(label).font(.subheadline) }
            }.monospacedDigit().frame(minHeight:55).contentShape(Rectangle())
             .accessibilityElement(children:.combine)
             .accessibilityLabel(player.label+" · "+(present ? label : "Απών"))
            if let edit, present {
                Button { edit(row) } label: { content }.buttonStyle(.plain)
                    .accessibilityHint("Επεξεργασία στατιστικών")
            } else { content }
            Divider()
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:2) {
            if !size.isAccessibilitySize {
                HStack(spacing:6) {
                    Text("Παίκτης").frame(maxWidth:.infinity,alignment:.leading)
                    Text("Λεπτά").frame(width:44)
                    Text("Γκολ").frame(width:34)
                    Text("Ασίστ").frame(width:40)
                }.font(.caption).foregroundStyle(.secondary).padding(.vertical,6)
                Divider()
            }
            ForEach(rows) { row in item(row) }
        }
    }
}

private struct LineStatEditor: View {
    let member: ClubLineup.Member
    let limit: Int
    let save: (ClubLineup.Stat) -> Void
    @Environment(\.dismiss) private var dismiss
    @State private var minutes: String
    @State private var goals: String
    @State private var assists: String

    init(member: ClubLineup.Member,row: ClubLineup.Stat,limit: Int,save: @escaping (ClubLineup.Stat) -> Void) {
        self.member = member
        self.limit = limit
        self.save = save
        _minutes = State(initialValue:String(row.minutes))
        _goals = State(initialValue:String(row.goals))
        _assists = State(initialValue:String(row.assists))
    }

    private var value: ClubLineup.Stat? {
        func number(_ text: String,_ max: Int) -> Int? {
            guard text.utf8.count <= 3, text.utf8.allSatisfy({ (48...57).contains($0) }),
                  let n = Int(text), n <= max else { return nil }
            return n
        }
        guard let m = number(minutes,limit), let g = number(goals,50), let a = number(assists,50),
              m > 0 || g + a == 0 else { return nil }
        return ClubLineup.Stat(id:member.id,minutes:m,goals:g,assists:a)
    }

    private func field(_ label: String,_ text: Binding<String>) -> some View {
        HStack {
            Text(label).font(lineStrong(17))
            Spacer()
            TextField("0",text:text).multilineTextAlignment(.center).keyboardType(.numberPad)
                .frame(width:85).padding(10).background(linePanel,in:RoundedRectangle(cornerRadius:12))
                .accessibilityLabel(label)
        }
    }

    var body: some View {
        ScrollView {
            VStack(alignment:.leading,spacing:18) {
                Text(verbatim:member.label).font(lineHeading(30))
                field("Λεπτά", $minutes)
                field("Γκολ", $goals)
                field("Ασίστ", $assists)
                Text("Έως \(limit) λεπτά, 50 γκολ και 50 ασίστ. Χωρίς συμμετοχή, όλες οι τιμές μένουν στο μηδέν.")
                    .font(.subheadline).foregroundStyle(.secondary)
                Button("Καταχώριση") {
                    if let value { save(value); dismiss() }
                }.buttonStyle(MemberButton(primary:true)).disabled(value == nil).opacity(value == nil ? 0.45 : 1)
                Button("Ακύρωση") { dismiss() }.buttonStyle(MemberButton(primary:false))
            }.padding(20)
        }.scrollDismissesKeyboard(.interactively).preferredColorScheme(.dark).presentationDragIndicator(.visible)
    }
}

private extension ClubLineup.Edit {
    var caption: String {
        switch action {
        case "save_squad": return "Αποθήκευση προχείρου"
        case "select_squad": return "Επιβεβαίωση αποστολής"
        case "submit_statistics": return "Υποβολή για έλεγχο"
        case "approve": return "Έγκριση στατιστικών"
        default: return "Επιστροφή στον προπονητή"
        }
    }
}

private struct LineConfirmation: View {
    let data: ClubLineup
    let title: String
    let edit: ClubLineup.Edit
    let commit: (ClubLineup.Edit) -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        ScrollView {
            VStack(alignment:.leading,spacing:16) {
                Text(edit.caption).font(lineHeading(32)).accessibilityAddTraits(.isHeader)
                Text(verbatim:title).font(lineStrong(18))
                Text((ClubAgenda.owners[data.sheet.owner] ?? "")+" · "+ClubAgenda.label(data.sheet.date,day:true))
                    .foregroundStyle(.secondary)
                if edit.action == "select_squad" || edit.action == "save_squad" {
                    Text("Αποστολή · \(edit.squad.count)").font(lineStrong(17)).foregroundStyle(lineGold)
                    if edit.squad.isEmpty || (edit.action == "save_squad" && data.sheet.state == "selected") {
                        Text(edit.squad.isEmpty ? "Το πρόχειρο δεν περιέχει παίκτες." : "Η επιβεβαιωμένη αποστολή θα επιστρέψει σε πρόχειρο.")
                    }
                    ForEach(edit.squad) { row in
                        if let player = data.members[row.id] {
                            HStack {
                                LineKit(number:player.number,starter:row.starter)
                                Text(verbatim:player.label).frame(maxWidth:.infinity,alignment:.leading)
                                VStack(alignment:.trailing,spacing:3) {
                                    Text(row.starter ? "Βασικός" : "Εναλλαγή").font(.subheadline)
                                    if let position = row.position { Text(verbatim:position).font(.footnote) }
                                }
                            }
                        }
                    }
                } else {
                    LineTable(data:data,rows:edit.statistics,edit:nil)
                    if edit.action == "approve" { Text("Η έγκριση είναι εσωτερική. Δεν γίνεται δημόσια ανάρτηση.") }
                }
                if !edit.note.isEmpty { Text("Σημείωση εναλλαγών · "+edit.note) }
                if !edit.reason.isEmpty { Text("Αιτιολογία · "+edit.reason) }
                Button(edit.caption) { commit(edit); dismiss() }.buttonStyle(MemberButton(primary:true))
                Button("Ακύρωση") { dismiss() }.buttonStyle(MemberButton(primary:false))
            }.padding(20)
        }.preferredColorScheme(.dark).presentationDragIndicator(.visible)
    }
}

@MainActor
struct ClubLineupScreen: View {
    let data: ClubLineup
    let actor,title: String
    let statistics: Bool
    let openPitch: () -> Void
    let commit: (ClubLineup.Edit) -> Void
    @Environment(\.dynamicTypeSize) private var size
    @State private var choices: [ClubLineup.Slot]
    @State private var values: [ClubLineup.Stat]
    @State private var note: String
    private let pitch: Bool
    @State private var query = ""
    @State private var selectedOnly = false
    @State private var checked = false
    @State private var returning = false
    @State private var reason = ""
    @State private var editing: ClubLineup.Stat?
    @State private var proposal: ClubLineup.Edit?

    init(data: ClubLineup,actor: String,title: String,statistics: Bool,pitch: Bool,openPitch: @escaping () -> Void,
         commit: @escaping (ClubLineup.Edit) -> Void) {
        self.data = data
        self.actor = actor
        self.title = title
        self.statistics = statistics
        self.openPitch = openPitch
        self.commit = commit
        _choices = State(initialValue:data.squad)
        _values = State(initialValue:data.statLines)
        _note = State(initialValue:data.rotationNote)
        self.pitch = pitch
    }

    private var starters: Int { choices.filter(\.starter).count }
    private var heading: String {
        if statistics { return data.sheet.role == "management" ? "Έλεγχος στατιστικών" : "Στατιστικά αποστολής" }
        return pitch ? "Αρχική ομάδα" : "Επιλογή αποστολής"
    }
    private var status: String {
        switch data.sheet.state {
        case "approved": return "Εγκεκριμένα"
        case "submitted": return "Προς έγκριση"
        case "rejected": return "Για διόρθωση"
        case "selected": return "Επιβεβαιωμένη αποστολή"
        default: return "Πρόχειρο"
        }
    }

    private func action(_ label: String,primary: Bool = true,enabled: Bool = true,
                        perform: @escaping () -> Void) -> some View {
        Button(label,action:perform).buttonStyle(MemberButton(primary:primary))
            .disabled(!enabled).opacity(enabled ? 1 : 0.48)
    }

    private func toggle(_ player: ClubLineup.Member) {
        guard data.canSelect else { return }
        if let index = choices.firstIndex(where:{ $0.id == player.id }) {
            choices.remove(at:index)
        } else if choices.count < 60 && !data.ambiguous.contains(player.id) {
            let start = starters < data.starterLimit
            choices.append(ClubLineup.Slot(id:player.id,starter:start,position:start ? player.position : nil))
        }
    }

    private func switchRole(_ row: ClubLineup.Slot) {
        guard data.canSelect, let index = choices.firstIndex(where:{ $0.id == row.id }),
              row.starter || starters < 11 else { return }
        choices[index].starter.toggle()
        if !data.academy && choices[index].starter && choices[index].position == nil {
            choices[index].position = data.members[row.id]?.position
        }
    }

    @ViewBuilder private func rosterRow(_ player: ClubLineup.Member) -> some View {
        let slot = choices.first { $0.id == player.id }
        let visible = !data.ambiguous.contains(player.id)
        let active = slot != nil || (visible && choices.count < 60)
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:0))
                                              : AnyLayout(HStackLayout(spacing:4))
        layout {
            Button { toggle(player) } label: {
                HStack(spacing:10) {
                    LineKit(number:player.number,starter:slot?.starter == true)
                    VStack(alignment:.leading,spacing:2) {
                        Text(verbatim:player.name).font(lineStrong(16))
                        if !visible { Text("Χρειάζεται διακριτός αριθμός").font(.caption).foregroundStyle(.secondary) }
                    }.frame(maxWidth:.infinity,alignment:.leading)
                    Image(systemName:slot == nil ? "square" : "checkmark.square.fill").font(.title3)
                        .foregroundStyle(slot == nil ? Color.secondary : lineGold)
                }.frame(minHeight:56).contentShape(Rectangle()).multilineTextAlignment(.leading)
            }.buttonStyle(.plain).disabled(!active).accessibilityLabel(player.label)
             .accessibilityValue(slot == nil ? "Εκτός αποστολής" : "Στην αποστολή")
            if let slot {
                Button { switchRole(slot) } label: {
                    Text(slot.starter ? "Αρχική ομάδα" : "Εναλλαγή").font(.footnote)
                        .foregroundStyle(slot.starter ? lineGold : Color.secondary).frame(minWidth:90,minHeight:44)
                }.buttonStyle(.plain).disabled(!slot.starter && starters == 11)
                 .accessibilityHint("Αλλαγή ρόλου για "+player.label)
            }
        }
        Divider()
    }

    @ViewBuilder private var roster: some View {
        let selected = Set(choices.map(\.id))
        let rows = data.roster.filter { (!selectedOnly || selected.contains($0.id)) && $0.matches(query) }
        HStack {
            Image(systemName:"magnifyingglass").foregroundStyle(.secondary)
            TextField("Παίκτης ή αριθμός",text:$query).autocorrectionDisabled()
        }.padding(13).background(linePanel,in:RoundedRectangle(cornerRadius:14))
        Toggle("Μόνο αποστολή · \(choices.count)",isOn:$selectedOnly).font(lineStrong(16)).tint(lineGold)
        if rows.isEmpty { Text("Δεν βρέθηκαν παίκτες.").foregroundStyle(.secondary) }
        action("Προβολή στο γήπεδο",enabled:!choices.isEmpty) { openPitch() }
        LazyVStack(alignment:.leading,spacing:0) {
            ForEach(rows) { player in rosterRow(player) }
        }
        if choices.count == 60 { Text("Η αποστολή χωρά έως 60 παίκτες.").font(.subheadline) }
        if choices.isEmpty && !data.squad.isEmpty {
            action("Αποθήκευση κενού προχείρου",primary:false) {
                proposal = data.select(actor:actor,squad:choices,note:note,draft:true)
            }
        }
    }

    private func position(_ id: String) -> Binding<String> {
        Binding(get:{ choices.first { $0.id == id }?.position ?? "" },set:{ value in
            guard let index = choices.firstIndex(where:{ $0.id == id }) else { return }
            choices[index].position = value.isEmpty ? nil : value
        })
    }

    @ViewBuilder private var selection: some View {
        let final = data.select(actor:actor,squad:choices,note:note,draft:false)
        let draft = data.select(actor:actor,squad:choices,note:note,draft:true)
        if data.academy {
            let required = data.requiresNote(choices)
            if data.sheet.format > 0 || starters > 0 {
                action("Δίκαιη κατανομή",primary:false) { choices = data.fair(choices) }
                Text("Η πρόταση βασίζεται στη σειρά συμμετοχής των παικτών της αποστολής.")
                    .font(.footnote).foregroundStyle(.secondary)
            }
            if required {
                Text("Επαναλαμβάνεται βασικός και αναπληρωματικός. Χρειάζεται αιτιολογία για τις εναλλαγές.")
                    .font(.subheadline).foregroundStyle(lineGold)
            }
            TextField("Σημείωση εναλλαγών",text:$note,axis:.vertical).lineLimit(2...5)
                .padding(12).background(linePanel,in:RoundedRectangle(cornerRadius:12))
            if ClubLineup.clean(note) == nil {
                Text("Έως 500 χαρακτήρες σε μία γραμμή.").font(.footnote).foregroundStyle(lineGold)
            }
        } else {
            Text("Θέσεις βασικών").font(lineStrong(18))
            ForEach(choices.filter(\.starter)) { row in
                if let player = data.members[row.id] {
                    VStack(alignment:.leading,spacing:5) {
                        Text(verbatim:player.label).font(lineStrong(15))
                        TextField("Θέση στο γήπεδο",text:position(row.id))
                            .accessibilityLabel("Θέση για "+player.label)
                            .padding(11).background(linePanel,in:RoundedRectangle(cornerRadius:12))
                    }
                }
            }
            Text("Χρειάζονται 11 βασικοί με θέση έως 40 χαρακτήρες για κάθε παίκτη.")
                .font(.subheadline).foregroundStyle(.secondary)
        }
        action("Επιβεβαίωση αποστολής",enabled:final != nil) { proposal = final }
        action("Αποθήκευση προχείρου",primary:false,enabled:draft != nil) { proposal = draft }
    }

    @ViewBuilder private var formation: some View {
        let slots = data.sheet.format > 0 ? "\(data.sheet.format) × \(data.sheet.format) · \(data.sheet.duration) λεπτά" : "Αποστολή"
        Text(slots+" · \(choices.count) παίκτες").font(lineStrong(15)).foregroundStyle(lineGold)
        if data.canSelect {
            let limit = data.academy && data.sheet.format == 0 ? "1–11" :
                String(data.academy ? min(data.sheet.format,choices.count) : 11)
            Text("Βασικοί \(starters) / \(limit) · Πάτησε παίκτη για αλλαγή ρόλου.")
                .font(.subheadline).foregroundStyle(.secondary)
        }
        LinePitch(data:data,squad:choices,change:data.canSelect ? switchRole : nil)
        if data.canSelect { selection }
        else {
            Text(status).font(lineStrong(17))
            if !note.isEmpty { Text("Σημείωση εναλλαγών · "+note) }
        }
    }

    @ViewBuilder private var review: some View {
        Toggle("Έλεγξα την αποστολή και τα στατιστικά.",isOn:$checked)
            .toggleStyle(LineCheck()).font(lineStrong(16))
        if returning {
            Text("Επιστροφή για διόρθωση").font(lineHeading(26))
            TextField("Αιτιολογία",text:$reason,axis:.vertical).lineLimit(3...7)
                .padding(12).background(linePanel,in:RoundedRectangle(cornerRadius:12))
            let decision = data.review(actor:actor,approve:false,checked:checked,reason:reason)
            Text("Απαιτείται αιτιολογία έως 500 χαρακτήρες σε μία γραμμή.").font(.footnote).foregroundStyle(.secondary)
            action("Επιστροφή στον προπονητή",enabled:decision != nil) { proposal = decision }
            action("Ακύρωση",primary:false) { reason = ""; returning = false }
        } else {
            let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:10)) : AnyLayout(HStackLayout(spacing:10))
            let decision = data.review(actor:actor,approve:true,checked:checked,reason:"")
            layout {
                action("Για διόρθωση",primary:false,enabled:checked) { returning = true }
                action("Έγκριση",enabled:decision != nil) { proposal = decision }
            }
        }
    }

    @ViewBuilder private var teamTable: some View {
        Text(status).font(lineStrong(14)).foregroundStyle(lineGold).padding(.horizontal,12).padding(.vertical,7)
            .background(lineGold.opacity(0.13),in:Capsule())
        if !data.reviewReason.isEmpty { Text("Αιτιολογία · "+data.reviewReason) }
        if values.isEmpty { Text("Δεν υπάρχει αποστολή.").foregroundStyle(.secondary) }
        else if data.sheet.state == "draft" || (data.sheet.state == "selected" && !data.canSubmit) {
            Text("Δεν έχουν υποβληθεί στατιστικά.").foregroundStyle(.secondary)
        } else {
            if data.canSubmit {
                Text("Πάτησε έναν παίκτη για να καταχωρίσεις λεπτά, γκολ και ασίστ.")
                    .font(.subheadline).foregroundStyle(.secondary)
            }
            LineTable(data:data,rows:values,edit:data.canSubmit ? { editing = $0 } : nil)
            if data.canSubmit {
                let draft = data.submit(actor:actor,statistics:values)
                Text("Έλεγξε τα στοιχεία όλων των παικτών πριν από την υποβολή.")
                    .font(.subheadline).foregroundStyle(.secondary)
                action("Υποβολή για έλεγχο",enabled:draft != nil) { proposal = draft }
            } else if data.canReview { review }
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text(verbatim:title).font(lineStrong(16)).foregroundStyle(.secondary)
            Text(heading).font(lineHeading(35)).accessibilityAddTraits(.isHeader)
            if choices.contains(where:{ data.ambiguous.contains($0.id) }) {
                Text("Υπάρχουν παίκτες με ίδιο όνομα χωρίς διακριτό αριθμό. Χρειάζεται διόρθωση των στοιχείων τους.")
                    .font(.subheadline).foregroundStyle(lineGold)
            }
            if statistics { teamTable }
            else if pitch { formation }
            else { roster }
        }
        .sheet(item:$editing) { row in
            if let member = data.members[row.id] {
                LineStatEditor(member:member,row:row,limit:data.sheet.confirmed ? data.sheet.duration : 180) { changed in
                    if let i = values.firstIndex(where:{ $0.id == changed.id }) { values[i] = changed }
                }
            }
        }
        .sheet(item:$proposal) { edit in
            LineConfirmation(data:data,title:title,edit:edit,commit:commit)
        }
    }
}

private struct LineCheck: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View {
        Button { configuration.isOn.toggle() } label: {
            HStack(spacing:10) {
                Image(systemName:configuration.isOn ? "checkmark.square.fill" : "square").font(.title2).foregroundStyle(lineGold)
                configuration.label.multilineTextAlignment(.leading)
            }.frame(minHeight:44)
        }.buttonStyle(.plain).accessibilityValue(configuration.isOn ? "Ναι" : "Όχι")
    }
}
#endif
