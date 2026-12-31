#if !PLAYER_X
import SwiftUI

private let matchGold = Color(red:246/255,green:187/255,blue:56/255)
private let matchSurface = Color(white:0.105)
private func matchTitle(_ size: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title)
}
private func matchLabel(_ size: CGFloat) -> Font {
    .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
}

@MainActor
struct ClubMatchHub: View {
    @ObservedObject var model: MemberSession
    let game: ClubAgenda.ResponseTarget
    let sheet: ClubMatch

    private func row(_ title: String,_ detail: String,_ symbol: String,_ open: @escaping () -> Void) -> some View {
        Button(action:open) {
            HStack(spacing:14) {
                Image(systemName:symbol).foregroundStyle(matchGold).frame(width:42,height:42)
                    .background(matchSurface,in:RoundedRectangle(cornerRadius:13)).accessibilityHidden(true)
                VStack(alignment:.leading,spacing:4) {
                    Text(title).font(matchLabel(17))
                    if !detail.isEmpty { Text(detail).font(.subheadline).foregroundStyle(.secondary) }
                }
                Spacer(minLength:4)
                Image(systemName:"chevron.right").font(.footnote).foregroundStyle(.secondary)
            }.padding(.vertical,13).frame(maxWidth:.infinity,minHeight:65).contentShape(Rectangle())
        }.buttonStyle(.plain).multilineTextAlignment(.leading)
    }

    private var timing: String {
        if sheet.format > 0 { return "\(sheet.format) × \(sheet.format) · \(sheet.duration) λεπτά" }
        return sheet.owner == "lefteria_fc" ? "Πρώτη ομάδα" : "Ακαδημία"
    }
    private var state: String {
        switch sheet.state {
        case "approved": return "Εγκρίθηκαν"
        case "submitted": return "Προς έλεγχο"
        case "rejected": return "Για διόρθωση"
        case "draft": return "Προσχέδιο"
        default: return sheet.role == "coach" ? "Καταχώριση ανά παίκτη" : "Αναμένεται υποβολή"
        }
    }

    var body: some View {
        let rowData = model.visibleRows("items").first(where:{ model.responseTarget($0) == game })
        VStack(alignment:.leading,spacing:16) {
            Text(ClubAgenda.label(game.date,day:true)+" · "+(ClubAgenda.owners[game.owner] ?? ""))
                .font(.subheadline).foregroundStyle(.secondary)
            Text(verbatim:game.title).font(matchTitle(36)).accessibilityAddTraits(.isHeader)
            if let rowData, !sheet.completed, !rowData["start_time"].isEmpty {
                HStack {
                    if !rowData["arrival_time"].isEmpty {
                        time("Άφιξη",rowData["arrival_time"],false)
                        Spacer()
                        Image(systemName:"arrow.right").accessibilityHidden(true)
                        Spacer()
                    }
                    time("Έναρξη",rowData["start_time"],true)
                }
                if !rowData["location"].isEmpty { Label(rowData["location"],systemImage:"mappin.and.ellipse") }
            }
            if sheet.completed { Text("Μετά τον αγώνα").font(matchLabel(18)).foregroundStyle(matchGold) }
            if model.matchSaved { Label("Οι παρουσίες καταχωρίστηκαν.",systemImage:"checkmark.circle").foregroundStyle(matchGold) }
            if sheet.stale {
                Text("Η σύνθεση άλλαξε. Έλεγξε ξανά την αποστολή.").foregroundStyle(.secondary)
            } else {
                VStack(spacing:0) {
                    if sheet.completed {
                        if model.lineup != nil && !sheet.squad.isEmpty {
                            row(sheet.role == "management" ? "Έλεγχος στατιστικών" : "Στατιστικά αποστολής",state,"chart.bar") {
                                model.matchSection(.statistics)
                            }
                            Divider()
                        }
                        row("Ατομικές αναφορές","Από παίκτες και γονείς","person.text.rectangle") { model.individualReports() }
                        Divider()
                    }
                    if let data = model.lineup {
                        let suffix = data.sheet.state == "draft" ? " · Προσχέδιο" : ""
                        row("Αποστολή και αρχική ομάδα",timing+suffix,"tshirt") { model.matchSection(.squad) }
                        Divider()
                    } else { Text("Η πλήρης αποστολή δεν είναι διαθέσιμη.").foregroundStyle(.secondary) }
                    if !sheet.squad.isEmpty {
                        let count = sheet.confirmed ? "\(sheet.present.count) από \(sheet.squad.count) στο γήπεδο" :
                            sheet.canEdit() ? "Έλεγχος πριν από την έναρξη" : "\(sheet.squad.count) παίκτες στην αποστολή"
                        row(sheet.confirmed || sheet.canEdit() ? "Παρουσίες στο γήπεδο" : "Κατάσταση παικτών",count,"checklist") {
                            model.matchSection(.attendance)
                        }
                        Divider()
                    }
                    if sheet.ambiguousSquad {
                        Text("Υπάρχουν παίκτες με ίδιο όνομα χωρίς διακριτό αριθμό. Ζήτησε από τη Διοίκηση να ελέγξει τα στοιχεία τους.")
                            .foregroundStyle(matchGold).padding(.vertical,12)
                    } else if !sheet.completed && sheet.role == "coach" && sheet.owner == "lefteria_fc_academy" {
                        if ClubRotation.eligible(sheet) {
                            row("Χρονόμετρο αλλαγών",timing,"stopwatch") { model.matchSection(.clock) }
                        } else {
                            Label("Το χρονόμετρο ανοίγει μετά την επιβεβαίωση παρουσιών.",systemImage:"stopwatch")
                                .font(.footnote).foregroundStyle(.secondary).padding(.vertical,15)
                        }
                    }
                    if ClubRotation.eligible(sheet), sheet.date == ClubDay.today() ||
                        (sheet.completed && sheet.date == ClubDay.today(Date().addingTimeInterval(-86400))) {
                        Divider()
                        row("Ρολόι προπονητή","Σύνδεση για τον αγώνα","applewatch") { model.openMatchWatch() }
                    }
                }
            }
            Button("Ανανέωση αγώνα") { model.openMatch(game) }.buttonStyle(MemberButton(primary:false))
        }
    }

    private func time(_ title: String,_ value: String,_ bright: Bool) -> some View {
        VStack(alignment:.leading) {
            Text(title).font(.footnote).foregroundStyle(.secondary)
            Text(String(value.prefix(5))).font(matchTitle(36)).monospacedDigit().foregroundStyle(bright ? matchGold : Color.white)
        }
    }
}

@MainActor
struct ClubRotationScreen: View {
    @ObservedObject var model: MemberSession
    let clock: ClubRotation
    let title: String
    @State private var ending = false
    @Environment(\.dynamicTypeSize) private var size

    private func run(_ action: String) { model.changeClock(clock,action:action) }

    var body: some View {
        VStack(alignment:.leading,spacing:18) {
            Text(verbatim:title).font(.subheadline).foregroundStyle(.secondary)
            Text(clock.status == "ready" ? "Πριν από τη σέντρα" : "Χρονόμετρο αλλαγών")
                .font(matchTitle(36)).accessibilityAddTraits(.isHeader)
            if clock.status == "ready" {
                if let data = model.lineup {
                    ClubRotationPitch(data:data,field:clock.periods[0].field)
                } else {
                    Text(clock.names(clock.periods[0].field)).font(matchLabel(17))
                }
                Text("\(clock.sheet.format) × \(clock.sheet.format) · \(clock.duration/60) λεπτά · \(clock.players.count) παρόντες")
                    .font(.subheadline).foregroundStyle(matchGold)
                if clock.allows("start",at:0) {
                    Button("Έναρξη στη σέντρα") { run("start") }.buttonStyle(MemberButton(primary:true))
                } else { Text("Η έναρξη είναι διαθέσιμη την ημέρα του αγώνα στην Κύπρο.") }
            } else if clock.status == "finished" {
                Label("Ο αγώνας έληξε",systemImage:"flag.checkered").font(matchLabel(22)).foregroundStyle(matchGold)
            } else {
                TimelineView(.periodic(from:.now,by:1)) { _ in
                    live(clock.seconds())
                }
            }
            Button("Συγχρονισμός") { model.matchSection(.clock) }
                .font(matchLabel(15)).frame(maxWidth:.infinity,minHeight:44).foregroundStyle(matchGold)
        }
        .confirmationDialog("Λήξη αγώνα;",isPresented:$ending,titleVisibility:.visible) {
            Button("Οριστική λήξη",role:.destructive) { run("finish") }
            Button("Ακύρωση",role:.cancel) {}
        } message: {
            Text("Ο αγώνας «\(title)» θα σημειωθεί ως ολοκληρωμένος. Ανοίγει το ιδιωτικό παράθυρο αναφορών για 48 ώρες. Δεν γίνεται δημόσια ανάρτηση.")
        }
    }

    private func changeRow(_ ids: [String],entering: Bool) -> some View {
        HStack(spacing:8) {
            Image(systemName:entering ? "arrow.up.right" : "arrow.down.left")
                .foregroundStyle(matchGold).accessibilityHidden(true)
            VStack(alignment:.leading,spacing:4) {
                Text(clock.names(ids)).font(matchLabel(16))
                Text(entering ? "Μπαίνουν" : "Βγαίνουν").font(.footnote).foregroundStyle(.secondary)
            }
            Spacer(minLength:0)
            if !size.isAccessibilitySize && ids.count <= 2 {
                ForEach(ids,id:\.self) { key in
                    if let player = clock.players[key] { LineKit(number:player.number,starter:entering) }
                }
            }
        }.accessibilityElement(children:.combine)
    }

    private func live(_ seconds: Int) -> some View {
        let done = seconds >= clock.duration
        let paused = clock.status == "paused"
        let due = clock.allows("confirm",at:seconds)
        let state = done ? "Ο ΧΡΟΝΟΣ ΕΛΗΞΕ" : paused ? "ΠΑΥΣΗ" : "ΣΕ ΕΞΕΛΙΞΗ"
        let elapsed = ClubRotation.time(seconds), remaining = ClubRotation.time(clock.duration-seconds)
        return VStack(spacing:18) {
            ZStack {
                Circle().stroke(matchSurface,lineWidth:12)
                Circle().trim(from:0,to:CGFloat(seconds)/CGFloat(clock.duration))
                    .stroke(matchGold,style:StrokeStyle(lineWidth:11,lineCap:.round)).rotationEffect(.degrees(-90))
                ForEach(0..<60,id:\.self) { i in
                    Rectangle().fill(Color.white.opacity(i%5 == 0 ? 0.45 : 0.15))
                        .frame(width:1,height:i%5 == 0 ? 7 : 4).frame(maxHeight:.infinity,alignment:.top)
                        .padding(.vertical,14).rotationEffect(.degrees(Double(i)*6))
                }
                VStack(spacing:6) {
                    Text(state).font(matchLabel(13)).foregroundStyle(matchGold)
                    Text(elapsed).font(matchTitle(57)).monospacedDigit()
                    Text("Απομένουν "+remaining).font(.footnote).foregroundStyle(.secondary)
                }.padding(30).lineLimit(1).minimumScaleFactor(0.45)
            }.aspectRatio(1,contentMode:.fit).frame(maxWidth:245).padding(6)
             .accessibilityElement(children:.ignore).accessibilityLabel(state+" · "+elapsed+" · Απομένουν "+remaining)
            if let next = clock.next, !done {
                VStack(alignment:.leading,spacing:12) {
                    Text((due ? "Ώρα για αλλαγή" : "Επόμενη αλλαγή")+" · "+ClubRotation.time(next.start))
                        .font(matchLabel(19)).foregroundStyle(matchGold)
                    changeRow(next.enter,entering:true)
                    Divider()
                    changeRow(next.leave,entering:false)
                }.frame(maxWidth:.infinity,alignment:.leading).padding(16).background(matchSurface,in:RoundedRectangle(cornerRadius:18))
                if due {
                    Button("Έγινε η αλλαγή") { run("confirm") }.buttonStyle(MemberButton(primary:true))
                }
            }
            if !done {
                Text("Στο γήπεδο · "+clock.names(clock.periods[clock.step].field))
                    .font(.subheadline).foregroundStyle(.secondary).frame(maxWidth:.infinity,alignment:.leading)
            }
            let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(spacing:10)) : AnyLayout(HStackLayout(spacing:10))
            layout {
                if clock.allows(paused ? "resume" : "pause",at:seconds) {
                    Button(paused ? "Συνέχεια" : "Παύση") { run(paused ? "resume" : "pause") }
                        .buttonStyle(MemberButton(primary:false))
                }
                if clock.allows("finish",at:seconds) {
                    Button("Λήξη αγώνα") { ending = true }.buttonStyle(MemberButton(primary:false))
                }
            }
        }
    }
}
#endif
