#if !PLAYER_X
import SwiftUI

private let matchdayGold = Color(red:246/255,green:187/255,blue:56/255)
private let matchdayPanel = Color(white:0.11)
private func matchdayHeading(_ size: CGFloat) -> Font {
    .custom("FiraSansExtraCondensed-Bold",size:size,relativeTo:.title)
}
private func matchdayStrong(_ size: CGFloat) -> Font {
    .custom("FiraSans-SemiBold",size:size,relativeTo:.body)
}

private struct MatchdayMetrics: View {
    let values: ClubParticipation.Metrics
    @Environment(\.dynamicTypeSize) private var size

    var body: some View {
        let layout = size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:10)) :
                                               AnyLayout(HStackLayout(spacing:8))
        let labels = ["Λεπτά","Γκολ","Ασίστ"]
        let counts = [values.minutes,values.goals,values.assists]
        layout {
            ForEach(labels.indices,id:\.self) { i in
                VStack(spacing:3) {
                    Text(labels[i]).font(.subheadline).foregroundStyle(.secondary)
                    Text(String(counts[i])).font(matchdayHeading(30)).monospacedDigit()
                        .foregroundStyle(i == 0 ? matchdayGold : Color.white)
                }.frame(maxWidth:.infinity).accessibilityElement(children:.combine)
            }
        }
        if let pair = values.score { Text("Δηλωμένο σκορ · "+pair.label).font(matchdayStrong(16)) }
    }
}

private struct MatchdayMember: View {
    let candidate: ClubParticipation.Candidate
    let subtitle: String

    var body: some View {
        HStack(spacing:12) {
            LineKit(number:candidate.number,starter:true)
            VStack(alignment:.leading,spacing:3) {
                Text(verbatim:candidate.name).font(matchdayStrong(18))
                if !subtitle.isEmpty { Text(subtitle).font(.subheadline).foregroundStyle(.secondary) }
            }
        }.frame(maxWidth:.infinity,minHeight:52,alignment:.leading)
            .accessibilityElement(children:.combine)
            .accessibilityLabel(candidate.label+(subtitle.isEmpty ? "" : " · "+subtitle))
    }
}

@MainActor
struct ClubParticipationScreen: View {
    let data: ClubParticipation
    let title: String
    let refresh: () -> Void
    let commit: (ClubParticipation.Edit) -> Void
    @Environment(\.dynamicTypeSize) private var size
    @State private var ballot = false
    @State private var minutes = ""
    @State private var goals = ""
    @State private var assists = ""
    @State private var home = ""
    @State private var away = ""
    @State private var proposal: ClubParticipation.Edit?
    @State private var closedDuringReview = false

    init(data: ClubParticipation,title: String,refresh: @escaping () -> Void,
         commit: @escaping (ClubParticipation.Edit) -> Void) {
        self.data = data
        self.title = title
        self.refresh = refresh
        self.commit = commit
    }

    private var stack: AnyLayout {
        size.isAccessibilitySize ? AnyLayout(VStackLayout(alignment:.leading,spacing:10)) :
                                   AnyLayout(HStackLayout(alignment:.top,spacing:10))
    }
    private var deadline: String {
        let format = DateFormatter()
        format.locale = Locale(identifier:"el_CY")
        format.timeZone = TimeZone(identifier:"Asia/Nicosia")
        format.dateFormat = "d MMM · HH:mm"
        return format.string(from:data.closes)
    }

    private var hero: some View {
        VStack(alignment:.leading,spacing:5) {
            Spacer(minLength:58)
            Text((ClubAgenda.owners[data.owner] ?? "")+" · "+ClubAgenda.label(data.date,day:true))
                .font(matchdayStrong(14)).foregroundStyle(matchdayGold)
            Text(verbatim:title).font(matchdayHeading(30))
            if let approved = data.approved {
                Text("Εγκεκριμένο σκορ · "+approved.label).font(matchdayStrong(17)).foregroundStyle(matchdayGold)
            }
        }.padding(16).frame(maxWidth:.infinity,minHeight:144,alignment:.bottomLeading)
            .background {
                ZStack {
                    Image(data.role == "parent" ? "club_home_family" : "club_home_player")
                        .resizable().scaledToFill().accessibilityHidden(true)
                    LinearGradient(colors:[.black.opacity(0.1),.black.opacity(0.92)],startPoint:.top,endPoint:.bottom)
                }
            }.clipShape(RoundedRectangle(cornerRadius:18))
    }

    @ViewBuilder private var controls: some View {
        stack {
            Text(data.available ? "Ανοιχτό για 48 ώρες" : data.open ? "Χρειάζεται ανανέωση" : "Έκλεισε")
                .font(matchdayStrong(14)).foregroundStyle(matchdayGold)
                .padding(.horizontal,10).padding(.vertical,7).background(matchdayGold.opacity(0.12),in:Capsule())
            Text("Έως "+deadline).font(.footnote).foregroundStyle(.secondary)
                .padding(.vertical,6).frame(maxWidth:.infinity,alignment:size.isAccessibilitySize ? .leading : .trailing)
        }
        stack {
            ForEach([false,true],id:\.self) { isVote in
                let current = ballot == isVote
                Button { ballot = isVote } label: {
                    Text(isVote ? "Ψήφος MVP" : "Στατιστικά")
                        .font(matchdayStrong(16)).frame(maxWidth:.infinity,minHeight:44)
                        .foregroundStyle(current ? Color.black : Color.white)
                        .background(current ? matchdayGold : Color.clear,in:RoundedRectangle(cornerRadius:12))
                }.buttonStyle(.plain).accessibilityAddTraits(current ? .isSelected : [])
            }
        }.padding(4).background(matchdayPanel,in:RoundedRectangle(cornerRadius:16))
    }

    private func field(_ label: String,_ value: Binding<String>,optional: Bool = false) -> some View {
        VStack(alignment:.leading,spacing:7) {
            Text(label).font(matchdayStrong(15))
            TextField(optional ? "–" : "0",text:value)
                .keyboardType(.numberPad).font(matchdayStrong(19)).monospacedDigit()
                .multilineTextAlignment(.center).accessibilityLabel(label)
                .frame(maxWidth:.infinity,minHeight:52).background(matchdayPanel,in:RoundedRectangle(cornerRadius:13))
        }.frame(maxWidth:.infinity,alignment:.leading)
    }

    private func number(_ text: String) -> Int? {
        guard (1...3).contains(text.utf8.count), text.utf8.allSatisfy({ (48...57).contains($0) }) else { return nil }
        return Int(text)
    }
    private var draft: ClubParticipation.Edit? {
        guard let minutes = number(minutes), let goals = number(goals), let assists = number(assists) else { return nil }
        if home.isEmpty && away.isEmpty { return data.submit(minutes,goals,assists,nil,nil) }
        guard let h = number(home), let a = number(away) else { return nil }
        return data.submit(minutes,goals,assists,h,a)
    }

    @ViewBuilder private var form: some View {
        let edit = draft
        stack {
            field("Λεπτά",$minutes)
            field("Γκολ",$goals)
            field("Ασίστ",$assists)
        }
        Text("Έως \(data.duration) λεπτά, 50 γκολ και 50 ασίστ. Χωρίς συμμετοχή, όλες οι τιμές μένουν στο μηδέν.")
            .font(.footnote).foregroundStyle(.secondary)
        if data.approved == nil {
            stack {
                Text("Τελικό σκορ").font(matchdayStrong(19))
                Text("Προαιρετικό").font(.subheadline).foregroundStyle(.secondary)
                    .frame(maxWidth:.infinity,alignment:size.isAccessibilitySize ? .leading : .trailing)
            }
            stack {
                field("Γηπεδούχος",$home,optional:true)
                field("Φιλοξενούμενος",$away,optional:true)
            }
            if (!home.isEmpty || !away.isEmpty) && ((number(home) ?? 100) > 99 || (number(away) ?? 100) > 99) {
                Text("Συμπλήρωσε και τις δύο τιμές από 0 έως 99 ή άφησέ τες κενές.")
                    .font(.footnote).foregroundStyle(matchdayGold)
            }
        }
        Button("Υποβολή για έλεγχο") {
            if data.available { proposal = edit } else { closedDuringReview = true }
        }
            .buttonStyle(MemberButton(primary:true)).disabled(edit == nil).opacity(edit == nil ? 0.5 : 1)
    }

    @ViewBuilder private var reports: some View {
        MatchdayMember(candidate:data.selected,subtitle:data.role == "parent" ? "Αναφορά γονέα" : "Η αναφορά μου")
        if data.ambiguous.contains(data.player) {
            Text("Υπάρχουν παίκτες με ίδιο όνομα και αριθμό. Χρειάζεται διόρθωση των στοιχείων.")
                .font(.subheadline).foregroundStyle(matchdayGold)
        }
        if data.canSubmit { form }
        else if data.reports.isEmpty { Text("Δεν υπάρχουν ακόμη εγκεκριμένα ατομικά στοιχεία.").foregroundStyle(.secondary) }
        ForEach(data.reports) { report in
            VStack(alignment:.leading,spacing:12) {
                Text(report.label).font(matchdayStrong(16)).foregroundStyle(matchdayGold)
                MatchdayMetrics(values:report.values)
            }.padding(16).frame(maxWidth:.infinity,alignment:.leading)
                .background(matchdayPanel,in:RoundedRectangle(cornerRadius:16))
        }
    }

    @ViewBuilder private var voting: some View {
        if data.open {
            if data.available {
                Text("Μία ψήφος ανά λογαριασμό για τον αγώνα. Μπορείς να την αλλάξεις έως τη λήξη.")
                    .font(.subheadline).foregroundStyle(.secondary)
            }
            if !data.ambiguous.isEmpty {
                Text("Δεν μπορείς να επιλέξεις παίκτες με ίδιο όνομα και αριθμό.").foregroundStyle(matchdayGold)
            }
            LazyVStack(alignment:.leading,spacing:3) {
                ForEach(data.candidates) { member in
                    let current = member == data.vote
                    let eligible = !data.ambiguous.contains(member.id) && data.available
                    Button {
                        if data.available { proposal = data.vote(member.id) } else { closedDuringReview = true }
                    } label: {
                        HStack(spacing:8) {
                            MatchdayMember(candidate:member,subtitle:current ? "Η ψήφος σου" : "")
                            Image(systemName:current ? "checkmark.circle.fill" : "circle")
                                .font(.title2).foregroundStyle(current ? matchdayGold : Color.secondary)
                                .accessibilityHidden(true)
                        }.padding(.vertical,5).contentShape(Rectangle())
                    }.buttonStyle(.plain).multilineTextAlignment(.leading)
                        .disabled(current || !eligible).opacity(eligible || current ? 1 : 0.55)
                        .accessibilityAddTraits(current ? .isSelected : [])
                    Divider()
                }
            }
        } else {
            if let vote = data.vote { Text("Η ψήφος σου · "+vote.label).foregroundStyle(.secondary) }
            if data.winners.isEmpty { Text("Δεν υπάρχουν αποτελέσματα ψηφοφορίας.").foregroundStyle(.secondary) }
            ForEach(data.winners) { winner in
                MatchdayMember(candidate:winner.member,subtitle:winner.votes == 1 ? "1 ψήφος" : "\(winner.votes) ψήφοι")
                    .padding(14).background(matchdayPanel,in:RoundedRectangle(cornerRadius:16))
            }
        }
    }

    @ViewBuilder private func confirmation(_ edit: ClubParticipation.Edit) -> some View {
        ScrollView {
            VStack(alignment:.leading,spacing:18) {
                Text(edit.values != nil ? "Υποβολή για έλεγχο" : data.vote == nil ? "Ψήφος MVP" : "Αλλαγή ψήφου MVP")
                    .font(matchdayHeading(31)).accessibilityAddTraits(.isHeader)
                Text(verbatim:title).font(matchdayStrong(18))
                Text((ClubAgenda.owners[data.owner] ?? "")+" · "+ClubAgenda.label(data.date,day:true))
                    .foregroundStyle(.secondary)
                MatchdayMember(candidate:edit.target,subtitle:"")
                if let values = edit.values {
                    MatchdayMetrics(values:values)
                    Text("Η αναφορά θα σταλεί στη Διοίκηση για έλεγχο.")
                } else if let previous = data.vote {
                    Text("Αντικαθιστάς την ψήφο σου για "+previous.label+".")
                } else {
                    Text("Η ψήφος αφορά ολόκληρο τον λογαριασμό σου.")
                }
                Button("Επιβεβαίωση") {
                    proposal = nil
                    if data.available { commit(edit) } else { closedDuringReview = true }
                }.buttonStyle(MemberButton(primary:true))
                Button("Ακύρωση") { proposal = nil }.buttonStyle(MemberButton(primary:false))
            }.padding(20)
        }.preferredColorScheme(.dark).presentationDragIndicator(.visible)
    }

    var body: some View {
        VStack(alignment:.leading,spacing:16) {
            Text(ballot ? "Παίκτης του αγώνα" : "Μετά τον αγώνα")
                .font(matchdayHeading(35)).accessibilityAddTraits(.isHeader)
            hero
            controls
            if closedDuringReview || (data.open && !data.available) {
                Text("Η προθεσμία άλλαξε ή έληξε. Ανανέωσε τη σελίδα για να δεις τα τελευταία στοιχεία.")
                    .foregroundStyle(matchdayGold)
            }
            if ballot { voting } else { reports }
            Button("Ανανέωση",action:refresh).buttonStyle(MemberButton(primary:false))
        }
        .sheet(item:$proposal) { edit in confirmation(edit) }
    }
}
#endif
