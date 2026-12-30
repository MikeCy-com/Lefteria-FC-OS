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
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:8))
                                              : AnyLayout(HStackLayout(spacing:6))
        layout {
            ForEach(labels.indices,id:\.self) { i in
                if size.isAccessibilitySize {
                    Text(labels[i]+" · "+String(values[i])).font(reportLabel(16))
                } else {
                    VStack(spacing:3) {
                        Text(String(values[i])).font(reportDisplay(28)).monospacedDigit()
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
            Text(office ? "Αναφορές αγώνων" : games ? "Αναφορές" : "Παρουσίες προπόνησης")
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
                if let review = model.staffReview { ReportLines(review:review).id(game.id) }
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

private struct ReportLines: View {
    let review: ClubReports.Review
    @State private var waiting = false

    var body: some View {
        if !review.approved.isEmpty {
            Text("Επιβεβαιωμένο σκορ · "+review.approved).font(reportLabel(18)).foregroundStyle(reportGold)
        }
        if review.lines.isEmpty {
            Text("Δεν έχουν υποβληθεί αναφορές.").foregroundStyle(.secondary)
        } else {
            ReportTabs(labels:["Όλες · \(review.lines.count)","Σε αναμονή · \(review.pending)"],selected:waiting ? 1 : 0) {
                waiting = $0 == 1
            }
            let rows = waiting ? review.lines.filter(\.pending) : review.lines
            if rows.isEmpty { Text("Καμία αναφορά σε αναμονή.").foregroundStyle(.secondary) }
            LazyVStack(alignment:.leading,spacing:16) {
                ForEach(rows) { line in
                    VStack(alignment:.leading,spacing:12) {
                        Label(line.name,systemImage:"tshirt.fill").font(reportLabel(18)).accessibilityAddTraits(.isHeader)
                        Text(line.label).font(reportLabel(14)).foregroundStyle(line.pending ? reportGold : Color.secondary)
                        ReportMetrics(labels:["Λεπτά","Γκολ","Ασίστ"],values:[line.minutes,line.goals,line.assists])
                        if !line.proposed.isEmpty { Text("Δηλωμένο σκορ · "+line.proposed).foregroundStyle(.secondary) }
                        if !line.reason.isEmpty { Text("Αιτιολογία · "+line.reason).foregroundStyle(.secondary) }
                    }.frame(maxWidth:.infinity,alignment:.leading).padding(16)
                     .background(reportPanel,in:RoundedRectangle(cornerRadius:18))
                }
            }
        }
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
