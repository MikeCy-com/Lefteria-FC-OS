#if !PLAYER_X
import SwiftUI

private let reportGold = Color(red:246/255,green:187/255,blue:56/255)
private let reportPanel = Color(white:28/255)
private func reportDisplay(_ size: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title)
}
private func reportLabel(_ size: CGFloat) -> Font {
    .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
}

private struct ReportTabs: View {
    let labels: [String]
    let selected: Int
    let choose: (Int) -> Void
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:4)) : AnyLayout(HStackLayout(spacing:4))
        layout {
            ForEach(labels.indices,id:\.self) { i in
                let current = selected == i
                Button { if !current { choose(i) } } label: {
                    Text(labels[i]).font(reportLabel(15)).frame(maxWidth:.infinity,minHeight:44)
                        .foregroundStyle(current ? Color.black : Color.white)
                        .background(current ? reportGold : Color.clear,in:RoundedRectangle(cornerRadius:13))
                }.buttonStyle(.plain).accessibilityAddTraits(current ? .isSelected : [])
            }
        }.padding(4).background(reportPanel,in:RoundedRectangle(cornerRadius:17))
    }
}

private struct ReportMetrics: View {
    let labels: [String]
    let values: [Int]
    var emphasizeMinutes = false
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:8))
                                              : AnyLayout(HStackLayout(spacing:6))
        layout {
            ForEach(labels.indices,id:\.self) { i in
                if size.isAccessibilitySize {
                    Text(labels[i]+" · "+String(values[i])).font(reportLabel(16))
                        .foregroundStyle(emphasizeMinutes && i == 0 ? reportGold : Color.primary)
                } else {
                    VStack(spacing:3) {
                        Text(String(values[i])).font(reportDisplay(28)).monospacedDigit()
                            .foregroundStyle(emphasizeMinutes && i == 0 ? reportGold : Color.primary)
                        Text(labels[i]).font(.footnote).foregroundStyle(.secondary).multilineTextAlignment(.center)
                    }.frame(maxWidth:.infinity).accessibilityElement(children:.combine)
                }
            }
        }
    }
}

@MainActor
struct ClubReportScreen: View {
    @ObservedObject var model: MemberSession
    private var games: Bool { model.gamesMode }
    private var office: Bool { model.role == "management" }
    private var month: String { model.reportMonth }

    private func move(_ step: Int) -> some View {
        let other = ClubAgenda.month(month,shift:step)
        let active = other.map { $0 <= ClubAgenda.current() } ?? false
        return Button {
            if let other, active { model.loadReports(other,games:games) }
        } label: {
            Image(systemName:step < 0 ? "chevron.left" : "chevron.right")
                .frame(width:44,height:44).background(reportPanel,in:Circle())
        }.buttonStyle(.plain)
         .accessibilityLabel(step < 0 ? "Προηγούμενος μήνας" : "Επόμενος μήνας")
         .disabled(!active).accessibilityHidden(!active).opacity(active ? 1 : 0)
    }

    private var heading: some View {
        VStack(alignment:.leading,spacing:16) {
            Text(office ? "Αναφορές και εγκρίσεις" : games ? "Αναφορές" : "Παρουσίες προπόνησης")
                .font(reportDisplay(36)).accessibilityAddTraits(.isHeader)
            if office {
                let owner = model.organizationFilter ?? model.organization?.owner
                Text(owner.flatMap { ClubAgenda.owners[$0] } ?? "Όλος ο σύλλογος")
                    .font(reportLabel(15)).foregroundStyle(reportGold)
            } else {
                ReportTabs(labels:["Αγώνες","Προπονήσεις"],selected:games ? 0 : 1) {
                    model.loadReports(month,games:$0 == 0)
                }
            }
            HStack(spacing:8) {
                move(-1)
                Text(ClubAgenda.label(month)).font(reportLabel(18)).multilineTextAlignment(.center)
                    .frame(maxWidth:.infinity).accessibilityAddTraits(.isHeader)
                move(1)
            }
        }
    }

    @ViewBuilder private func training(_ report: ClubDay.Report) -> some View {
        if report.sessions > 0 {
            VStack(alignment:.leading,spacing:16) {
                Text("ΣΥΜΜΕΤΟΧΗ ΑΚΑΔΗΜΙΑΣ").tracking(1).font(reportLabel(14)).foregroundStyle(reportGold)
                let fraction = Double(report.present)/Double(report.present+report.absent)
                Text(String(Int((100*fraction).rounded()))+"%").font(reportDisplay(56))
                    .accessibilityLabel(report.rate)
                ProgressView(value:fraction).tint(reportGold).accessibilityHidden(true)
                Divider()
                ReportMetrics(labels:["Προπονήσεις","Παρουσίες","Απουσίες"],
                              values:[report.sessions,report.present,report.absent])
            }.padding(18).background(reportPanel,in:RoundedRectangle(cornerRadius:20))
        } else {
            Text(report.rate).font(reportLabel(18))
        }
        Text("Υπολογίζονται μόνο οι προπονήσεις της Ακαδημίας με καταχωρισμένες παρουσίες.")
            .font(.subheadline).foregroundStyle(.secondary)
    }

    @ViewBuilder private func matches(_ rows: [ClubReports.Game]) -> some View {
        if rows.isEmpty { Text("Δεν υπάρχουν ολοκληρωμένοι αγώνες σε αυτή τη σελίδα.").foregroundStyle(.secondary) }
        LazyVStack(alignment:.leading,spacing:0) {
            ForEach(rows) { game in
                Button { model.inspectGame(game) } label: {
                    HStack(spacing:12) {
                        Image("crest-512").resizable().scaledToFit().frame(width:38,height:38).accessibilityHidden(true)
                        VStack(alignment:.leading,spacing:4) {
                            Text(verbatim:game.title).font(reportLabel(17))
                            Text((ClubAgenda.owners[game.owner] ?? "")+" · "+ClubAgenda.label(game.day,day:true))
                                .font(.subheadline).foregroundStyle(.secondary)
                        }
                        Spacer(minLength:4)
                        Image(systemName:"chevron.right").foregroundStyle(.secondary)
                    }.frame(minHeight:74).contentShape(Rectangle()).multilineTextAlignment(.leading)
                }.buttonStyle(.plain)
                Divider()
            }
        }
        if model.gamesOffset > 0 {
            Button("Προηγούμενη σελίδα") { model.loadReports(month,games:true,offset:model.gamesOffset-200) }
                .buttonStyle(MemberButton(primary:false))
        }
        if let more = model.gamesNext {
            Button("Επόμενη σελίδα") { model.loadReports(month,games:true,offset:more) }
                .buttonStyle(MemberButton(primary:false))
        }
    }

    var body: some View {
        VStack(alignment:.leading,spacing:18) {
            if let game = model.reportGame {
                Text("Ατομικές αναφορές").font(reportDisplay(36)).accessibilityAddTraits(.isHeader)
                Text(verbatim:game.title).font(reportLabel(19))
                Text((ClubAgenda.owners[game.owner] ?? "")+" · "+ClubAgenda.label(game.day,day:true))
                    .foregroundStyle(.secondary)
                Button("Στατιστικά αποστολής") { model.openTeamStatistics(game) }
                    .buttonStyle(MemberButton(primary:false))
                if let review = model.staffReview, review.game == game {
                    ClubWindowEditor(model:model,review:review).id(review.snapshot)
                    ReportLines(model:model,review:review).id(review.snapshot)
                }
                Button("Ανανέωση") { model.inspectGame(game) }.buttonStyle(MemberButton(primary:false))
            } else {
                heading
                if games, let rows = model.reportGames { matches(rows) }
                if !games, let report = model.report { training(report) }
                if model.fromCalendar {
                    Button("Πίσω στην επιλογή μου") { model.back() }.buttonStyle(MemberButton(primary:false))
                }
                Button("Πρόγραμμα μήνα") { model.calendar(month) }.buttonStyle(MemberButton(primary:false))
                Button("Ανανέωση") { model.loadReports(month,games:games,offset:model.gamesOffset) }
                    .frame(maxWidth:.infinity,minHeight:44).foregroundStyle(reportGold)
            }
        }
    }
}

@MainActor
private struct ClubWindowEditor: View {
    @ObservedObject var model: MemberSession
    let review: ClubReports.Review
    @State private var time = ""
    @State private var confirming = false
    @State private var proposed: ClubReports.Window?

    private func stamp(_ date: Date) -> String {
        let f = DateFormatter()
        f.timeZone = TimeZone(identifier:"Asia/Nicosia")
        f.locale = Locale(identifier:"el_GR")
        f.dateFormat = "dd/MM HH:mm"
        return f.string(from:date)
    }
    var body: some View {
        if let end = review.window?.closes {
            Text((Date() < end ? "Υποβολή έως " : "Οι αναφορές έκλεισαν στις ")+stamp(end)+" · ώρα Κύπρου")
                .font(reportLabel(15)).foregroundStyle(reportGold)
        } else if review.unopened() {
            let current = ClubReports.Window.propose(day:review.game.day,time:time)
            VStack(alignment:.leading,spacing:10) {
                Text("Έναρξη υποβολής αναφορών").font(reportLabel(17))
                Text("Συμπλήρωσε την πραγματική ώρα λήξης του αγώνα στην Κύπρο. Οι αναφορές κλείνουν 48 ώρες μετά τη λήξη.")
                    .font(.subheadline).foregroundStyle(.secondary)
                TextField("Ώρα λήξης · ΩΩ:ΛΛ",text:$time).keyboardType(.numbersAndPunctuation)
                    .padding(12).background(Color.black,in:RoundedRectangle(cornerRadius:12))
                if !time.isEmpty && current == nil {
                    Text("Βάλε ώρα όπως 18:30. Η λήξη πρέπει να είναι εντός του τελευταίου 48ώρου.")
                        .font(.footnote).foregroundStyle(reportGold)
                }
                Button("Έλεγχος ώρας λήξης") { proposed = current; confirming = current != nil }
                    .buttonStyle(MemberButton(primary:false)).disabled(current == nil || model.busy)
                    .alert("Άνοιγμα αναφορών;",isPresented:$confirming) {
                        Button("Ακύρωση",role:.cancel) {}
                        Button("Άνοιγμα") {
                            if let proposed { model.openWindow(review,time:time,proposal:proposed) }
                        }
                    } message: {
                        if let first = proposed?.finished, let last = proposed?.closes {
                            Text(review.game.title+"\nΛήξη αγώνα · "+stamp(first)+"\nΥποβολή έως "+stamp(last) +
                                 " · ώρα Κύπρου\n\nΗ ώρα οριστικοποιείται και δεν αλλάζει.")
                        }
                    }
            }.padding(16).background(reportPanel,in:RoundedRectangle(cornerRadius:18))
        }
    }
}

private struct ReportLines: View {
    @ObservedObject var model: MemberSession
    let review: ClubReports.Review
    @State private var waiting: Bool

    init(model: MemberSession,review: ClubReports.Review) {
        self.model = model
        self.review = review
        _waiting = State(initialValue:model.role == "management" && review.pending > 0)
    }

    var body: some View {
        if !review.approved.isEmpty {
            Text("Επιβεβαιωμένο σκορ · "+review.approved).font(reportLabel(18)).foregroundStyle(reportGold)
        }
        if review.lines.isEmpty {
            Text("Δεν έχουν υποβληθεί αναφορές.").foregroundStyle(.secondary)
        } else {
            ReportTabs(labels:["Όλες · \(review.lines.count)","Σε εκκρεμότητα · \(review.pending)"],selected:waiting ? 1 : 0) {
                waiting = $0 == 1
            }
            let rows = waiting ? review.lines.filter(\.pending) : review.lines
            if rows.isEmpty { Text("Καμία αναφορά σε εκκρεμότητα.").foregroundStyle(.secondary) }
            LazyVStack(alignment:.leading,spacing:16) {
                ForEach(rows) { line in
                    VStack(alignment:.leading,spacing:14) {
                        ReportDetail(game:review.game,line:line)
                        if line.status == "rejected", !line.reason.isEmpty {
                            Text("Αιτιολογία · "+line.reason).foregroundStyle(.secondary)
                        }
                        if line.pending, model.role == "management", model.reportActor != nil {
                            Divider()
                            if review.canReview(line) {
                                ReportActions(model:model,review:review,line:line)
                            } else {
                                Text(review.ambiguous.contains(line.player)
                                     ? "Υπάρχουν παίκτες με το ίδιο όνομα. Η αναφορά είναι μόνο για ανάγνωση."
                                     : "Λείπουν στοιχεία για την επιβεβαίωση. Ανανέωσε τις αναφορές.")
                                    .font(.subheadline).foregroundStyle(.secondary)
                            }
                        }
                    }.frame(maxWidth:.infinity,alignment:.leading).padding(16)
                     .background(reportPanel,in:RoundedRectangle(cornerRadius:18))
                }
            }
        }
    }
}

private struct ReportDetail: View {
    let game: ClubReports.Game
    let line: ClubReports.Line
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:8))
                                              : AnyLayout(HStackLayout(spacing:8))
        let color = line.pending ? reportGold : Color.secondary
        layout {
            Label(line.name,systemImage:"tshirt.fill").font(reportLabel(18))
                .frame(maxWidth:.infinity,alignment:.leading).accessibilityAddTraits(.isHeader)
            Text(line.label).font(reportLabel(14)).foregroundStyle(color)
                .padding(.horizontal,10).padding(.vertical,6).background(color.opacity(0.12),in:Capsule())
        }
        ReportMetrics(labels:["Λεπτά","Γκολ","Ασίστ"],values:[line.minutes,line.goals,line.assists],emphasizeMinutes:true)
            .padding(.vertical,10).background(Color.black.opacity(0.3),in:RoundedRectangle(cornerRadius:14))
        if !line.proposed.isEmpty {
            layout {
                HStack(spacing:10) {
                    Image(systemName:"soccerball").accessibilityHidden(true)
                    VStack(alignment:.leading,spacing:3) {
                        Text("Δηλωμένο σκορ").font(reportLabel(16))
                        Text(verbatim:game.title).font(.footnote).foregroundStyle(.secondary)
                    }
                }.frame(maxWidth:.infinity,alignment:.leading)
                Text(line.proposed).font(reportDisplay(28)).monospacedDigit().fixedSize()
            }.accessibilityElement(children:.combine)
        }
    }
}

@MainActor
private struct ReportActions: View {
    @ObservedObject var model: MemberSession
    let review: ClubReports.Review
    let line: ClubReports.Line
    @State private var reason = ""
    @State private var decision: ClubReports.Decision?
    @Environment(\.dynamicTypeSize) private var size

    private func preview(_ approve: Bool) {
        guard model.staffReview?.snapshot == review.snapshot, !model.busy else { return }
        decision = ClubReports.Decision(actor:model.reportActor,filter:model.organizationFilter,
                                       review:review,line:line,approve:approve,reason:reason)
    }

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:10)) : AnyLayout(HStackLayout(spacing:10))
        let canReject = ClubReports.Decision.rejectionReason(reason) != nil
        let canApprove = review.canApprove(line) && reason.isEmpty
        Text("Αιτιολογία απόρριψης").font(reportLabel(16))
        TextField("Απαιτείται μόνο για απόρριψη",text:$reason,axis:.vertical)
            .lineLimit(3...6).font(.subheadline).padding(12)
            .background(Color.black.opacity(0.35),in:RoundedRectangle(cornerRadius:12))
            .accessibilityLabel("Αιτιολογία απόρριψης για "+line.name)
        if !reason.isEmpty && !canReject {
            Text("Γράψε αιτιολογία έως 500 χαρακτήρες σε μία γραμμή.")
                .font(.footnote).foregroundStyle(reportGold)
        }
        if !review.canApprove(line) {
            Text(review.approvedPlayers.contains(line.player)
                 ? "Έχει ήδη εγκριθεί αναφορά για τον παίκτη."
                 : "Το δηλωμένο σκορ διαφέρει από το επιβεβαιωμένο.")
                .font(.footnote).foregroundStyle(.secondary)
        } else if !reason.isEmpty {
            Text("Για έγκριση, άφησε την αιτιολογία κενή.").font(.footnote).foregroundStyle(.secondary)
        }
        layout {
            Button("Απόρριψη") { preview(false) }
                .buttonStyle(MemberButton(primary:false)).disabled(!canReject).opacity(canReject ? 1 : 0.55)
                .accessibilityHint("Έλεγχος πριν από την απόρριψη για "+line.name)
            Button { preview(true) } label: { Label("Έγκριση",systemImage:"checkmark") }
                .buttonStyle(MemberButton(primary:true)).disabled(!canApprove).opacity(canApprove ? 1 : 0.55)
                .accessibilityHint("Έλεγχος πριν από την έγκριση για "+line.name)
        }.sheet(item:$decision) { current in
            ReportConfirmation(decision:current) { submit in
                decision = nil
                if submit, model.staffReview?.snapshot == review.snapshot, !model.busy {
                    model.decideReport(current)
                }
            }
        }
    }
}

@MainActor
private struct ReportConfirmation: View {
    let decision: ClubReports.Decision
    let finish: (Bool) -> Void

    var body: some View {
        let game = decision.game, line = decision.line
        ScrollView {
            VStack(alignment:.leading,spacing:18) {
                Text(decision.approve ? "Έγκριση αναφοράς" : "Απόρριψη αναφοράς")
                    .font(reportDisplay(34)).accessibilityAddTraits(.isHeader)
                Text(verbatim:game.title).font(reportLabel(19))
                Text((ClubAgenda.owners[game.owner] ?? "")+" · "+ClubAgenda.label(game.day,day:true))
                    .foregroundStyle(.secondary)
                VStack(alignment:.leading,spacing:14) {
                    ReportDetail(game:game,line:line)
                    if line.proposed.isEmpty { Text("Χωρίς δηλωμένο σκορ").foregroundStyle(.secondary) }
                }.padding(16).background(reportPanel,in:RoundedRectangle(cornerRadius:18))
                if !decision.approved.isEmpty {
                    Text("Επιβεβαιωμένο σκορ · "+decision.approved).font(reportLabel(17))
                }
                if decision.approve && !line.proposed.isEmpty {
                    Text("Με την έγκριση επιβεβαιώνεις το σκορ \(line.proposed) για εσωτερική χρήση στον σύλλογο. Το αποτέλεσμα δεν δημοσιεύεται.")
                } else {
                    Text("Το εσωτερικό αποτέλεσμα του αγώνα δεν αλλάζει.")
                }
                if !decision.approve {
                    Text("Αιτιολογία απόρριψης").font(reportLabel(17))
                    Text(verbatim:decision.reason).fixedSize(horizontal:false,vertical:true)
                }
                Button(decision.approve ? "Επιβεβαίωση έγκρισης" : "Επιβεβαίωση απόρριψης") { finish(true) }
                    .buttonStyle(MemberButton(primary:true))
                Button("Ακύρωση") { finish(false) }.buttonStyle(MemberButton(primary:false))
            }.padding(20)
        }.preferredColorScheme(.dark).presentationDragIndicator(.visible)
    }
}

@MainActor
struct ClubNotesScreen: View {
    @ObservedObject var model: MemberSession
    @State private var query = ""
    private var family: Bool { model.role == "parent" }

    private func move(_ offset: Int) {
        query = ""
        model.loadCoachingNotes(offset)
    }

    var body: some View {
        if let target = model.notesTarget {
            VStack(alignment:.leading,spacing:16) {
                Text(family ? "Αναφορές προπονητή" : "Μηνύματα προπονητή")
                    .font(reportDisplay(36)).accessibilityAddTraits(.isHeader)
                Text(target.name+" · "+(ClubAgenda.owners[target.owner] ?? "")).font(reportLabel(16)).foregroundStyle(reportGold)
                if let notes = model.coachNotes {
                    if notes.isEmpty {
                        Text(model.notesOffset > 0 ? "Δεν υπάρχουν παλαιότερα μηνύματα." :
                                family ? "Δεν έχουν δημοσιευτεί αναφορές." : "Δεν υπάρχουν μηνύματα προπονητή.")
                            .foregroundStyle(.secondary)
                    } else {
                        HStack(spacing:10) {
                            Image(systemName:"magnifyingglass").foregroundStyle(.secondary)
                            TextField(family ? "Αναζήτηση στις αναφορές" : "Προπονητής ή λέξη",text:$query)
                                .autocorrectionDisabled()
                            if !query.isEmpty {
                                Button { query = "" } label: {
                                    Image(systemName:"xmark.circle.fill").frame(width:44,height:44)
                                }.accessibilityLabel("Καθαρισμός αναζήτησης")
                            }
                        }.padding(.horizontal,14).frame(minHeight:52).background(reportPanel,in:RoundedRectangle(cornerRadius:16))
                        let term = ClubAnnouncements.folded(query.trimmingCharacters(in:.whitespacesAndNewlines))
                        let visible = notes.filter { term.isEmpty || ClubAnnouncements.folded($0.author+" "+$0.body).contains(term) }
                        if visible.isEmpty { Text("Δεν βρέθηκαν αποτελέσματα.").foregroundStyle(.secondary) }
                        LazyVStack(alignment:.leading,spacing:16) {
                            ForEach(visible) { note in
                                VStack(alignment:.leading,spacing:10) {
                                    Text(verbatim:note.author).font(reportLabel(18)).accessibilityAddTraits(.isHeader)
                                    Text(ClubAgenda.label(ClubDay.today(note.sent),day:true))
                                        .font(.subheadline).foregroundStyle(reportGold)
                                    Text(verbatim:note.body).fixedSize(horizontal:false,vertical:true)
                                }.padding(16).frame(maxWidth:.infinity,alignment:.leading)
                                 .background(reportPanel,in:RoundedRectangle(cornerRadius:18))
                            }
                        }
                    }
                    if model.notesOffset > 0 {
                        Button("Νεότερα μηνύματα") { move(model.notesOffset-20) }.buttonStyle(MemberButton(primary:false))
                    }
                    if !family && notes.count == 20 && model.notesOffset < 10000 {
                        Button("Παλαιότερα μηνύματα") { move(model.notesOffset+20) }.buttonStyle(MemberButton(primary:false))
                    }
                }
                Button("Ανανέωση") { model.loadCoachingNotes(model.notesOffset) }.buttonStyle(MemberButton(primary:false))
            }
        }
    }
}
#endif
