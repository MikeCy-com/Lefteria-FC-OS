#if !PLAYER_X
import SwiftUI

struct ClubAwardsScreen: View {
    @ObservedObject var model: MemberSession
    @State private var history = false
    @State private var limit = 12
    private let gold = Color(red:246/255,green:187/255,blue:56/255)
    private let surface = Color(white:0.11)
    private let label = Font.custom("FiraSans-SemiBold",size:17,relativeTo:.headline)

    var body: some View {
        if let target = model.awardTarget {
            Text("Διακρίσεις").font(.custom("FiraSansExtraCondensed-Bold",size:34,relativeTo:.largeTitle))
                .accessibilityAddTraits(.isHeader)
            Text(target.name+" · "+(ClubAgenda.owners[target.owner] ?? "")).font(label).foregroundStyle(gold)
            if let page = model.clubAwards {
                if page.offset == 0 {
                    Picker("Προβολή",selection:$history) {
                        Text("Συλλογή").tag(false)
                        Text("Ιστορικό").tag(true)
                    }.pickerStyle(.segmented)
                }
                if history || page.offset > 0 { timeline(page) } else { collection(page) }
            }
            if !model.busy {
                Button("Ανανέωση") { model.loadAwards(model.awardOffset) }.buttonStyle(MemberButton(primary:false))
                if model.clubAwards == nil && model.awardOffset > 0 {
                    Button("Πίσω στη συλλογή") { history = false; model.loadAwards(0) }.buttonStyle(MemberButton(primary:false))
                }
            }
        }
    }

    @ViewBuilder private func collection(_ page: ClubAwards) -> some View {
        if !page.notices.isEmpty {
            VStack(alignment:.leading,spacing:10) {
                Label("Νέες διακρίσεις · \(page.notices.count)",systemImage:"trophy.fill").font(label).foregroundStyle(gold)
                ForEach(page.notices) { item in
                    VStack(alignment:.leading,spacing:4) {
                        Text(ClubAwards.labels[item.code] ?? "").font(label)
                        Text(item.context).font(.subheadline).foregroundStyle(.secondary)
                    }
                }
                Button("Τα είδα") { model.acknowledgeAwards(page) }.buttonStyle(MemberButton(primary:false))
            }.padding(16).background(surface,in:RoundedRectangle(cornerRadius:18))
        }
        if page.collection.isEmpty { Text("Δεν υπάρχουν ακόμη στοιχεία για τη συλλογή.").foregroundStyle(.secondary) }
        else {
            let count = page.collection.filter(\.earned).count
            Text("\(count) από \(page.collection.count) διακρίσεις").font(label).foregroundStyle(gold)
            ForEach(page.collection) { badge in
                VStack(alignment:.leading,spacing:8) {
                    Label(ClubAwards.labels[badge.id] ?? "",systemImage:badge.earned ? "checkmark.seal.fill" : "target")
                        .font(label)
                    Text((badge.earned ? "Κατακτήθηκε · " : "")+"\(badge.progress) / \(badge.target)")
                        .font(.subheadline).monospacedDigit().foregroundStyle(badge.earned ? gold : Color.secondary)
                    ProgressView(value:Double(min(badge.progress,badge.target)),total:Double(badge.target))
                        .tint(gold).accessibilityHidden(true)
                    if !badge.detail.isEmpty { Text(badge.detail).font(.footnote).foregroundStyle(.secondary) }
                }.accessibilityElement(children:.combine).padding(.vertical,8)
            }
        }
    }
    @ViewBuilder private func timeline(_ page: ClubAwards) -> some View {
        if page.offset > 0 {
            Button("Πίσω στη συλλογή") { history = false; limit = 12; model.loadAwards(0) }.buttonStyle(MemberButton(primary:false))
        }
        if page.history.isEmpty { Text("Δεν υπάρχουν διακρίσεις για τον παίκτη σε αυτή τη σελίδα.").foregroundStyle(.secondary) }
        ForEach(page.history.prefix(limit)) { row in
            VStack(alignment:.leading,spacing:6) {
                Text(row.day).font(.subheadline).foregroundStyle(gold)
                Text(row.title).font(label)
                Text(row.detail).font(.subheadline).foregroundStyle(.secondary)
            }.frame(maxWidth:.infinity,alignment:.leading).padding(14).background(surface,in:RoundedRectangle(cornerRadius:16))
        }
        if limit < page.history.count {
            Button("Περισσότερες διακρίσεις") { limit += 12 }.buttonStyle(MemberButton(primary:false))
        }
        if page.offset > 50 {
            Button("Νεότεροι αγώνες") { limit = 12; model.loadAwards(page.offset-50) }.buttonStyle(MemberButton(primary:false))
        }
        if page.more && page.offset < 100000 {
            Button("Παλαιότεροι αγώνες") { limit = 12; model.loadAwards(page.offset+50) }.buttonStyle(MemberButton(primary:false))
        }
    }
}
#endif
