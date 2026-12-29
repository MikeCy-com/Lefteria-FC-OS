import Foundation
import SwiftUI

// Null means the OS has no saved value. A missing field is a malformed response.
private struct ScoreField<T: Decodable & Equatable>: Decodable, Equatable {
    let value: T?
    init(from decoder: Decoder) throws {
        let field = try decoder.singleValueContainer()
        value = field.decodeNil() ? nil : try field.decode(T.self)
    }
}

private struct Guess: Decodable, Equatable {
    var home_score = 0, away_score = 0
    var valid: Bool { (0...20).contains(home_score) && (0...20).contains(away_score) }
    var score: String { "\(home_score) – \(away_score)" }
}

private struct ScoreFixture: Decodable, Identifiable, Equatable {
    let fixture_id, organization_id, home_team, away_team, match_date: String
    let match_time, competition, venue: ScoreField<String>
    let locked: Bool
    let my_prediction: ScoreField<Guess>
    var id: String { fixture_id }

    // Treat missing, ambiguous or skipped local kickoffs as closed. A valid
    // device clock can shorten the editing window but never opens a server lock.
    private func localTime(_ time: String) -> Date? {
        guard let zone = TimeZone(identifier: "Asia/Nicosia") else { return nil }
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.timeZone = zone
        format.dateFormat = time.count == 5 ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd HH:mm:ss"
        format.isLenient = false
        let stamp = match_date + " " + time
        guard let value = format.date(from: stamp), format.string(from: value) == stamp,
              format.string(from: value.addingTimeInterval(-3600)) != stamp,
              format.string(from: value.addingTimeInterval(3600)) != stamp else { return nil }
        return value
    }

    var kickoff: Date? { match_time.value.flatMap(localTime) }
    var open: Bool { !locked && (kickoff.map { $0 > Date() } ?? false) }
    var valid: Bool {
        organization_id == EnvironmentConfig.clubID && !id.isEmpty && id.utf16.count <= 128 &&
            id == id.trimmed && id.rangeOfCharacter(from: .controlCharacters) == nil &&
            [home_team, away_team].allSatisfy { !$0.trimmed.isEmpty && $0.count <= 256 } &&
            (venue.value?.count ?? 0) <= 512 && (competition.value?.count ?? 0) <= 512 &&
            localTime("12:00") != nil && (locked || kickoff != nil) &&
            (my_prediction.value?.valid ?? true)
    }

    static func upcoming(token: String) async throws -> [Self] {
        let rows: [Self] = try await API.request("/api/mobile/predictions/upcoming", token: token)
        guard rows.count <= 10, Set(rows.map(\.id)).count == rows.count,
              rows.allSatisfy(\.valid) else { throw ClientFailure.unavailable }
        return rows
    }
}

private struct ScoreBoard: Decodable {
    struct Row: Decodable {
        let rank, points, predictions, exacts: Int
        let name: String
    }
    let leaderboard: [Row]
    let my_rank: ScoreField<Int>

    var valid: Bool {
        leaderboard.count <= 50 && (my_rank.value ?? 1) > 0 &&
            leaderboard.enumerated().allSatisfy { index, row in
                row.rank == index + 1 && !row.name.trimmed.isEmpty && row.name.count <= 100 &&
                    row.points >= 0 && row.exacts >= 0 && row.predictions >= row.exacts
            }
    }
}

@MainActor
struct ScorePredictions: View {
    @ObservedObject var account: StreamModel
    let token: String
    @Environment(\.scenePhase) private var phase
    @Environment(\.dismiss) private var dismiss
    @State private var active = false
    @State private var job: Task<Void, Never>?
    @State private var ranking = false
    @State private var fixtures: [ScoreFixture]?
    @State private var board: ScoreBoard?
    @State private var editor: ScoreFixture?
    @State private var draft = Guess()
    @State private var notice: String?

    private var current: Bool {
        active && phase == .active && !Task.isCancelled && !token.isEmpty && account.token == token
    }

    private func clear() {
        fixtures = nil
        board = nil
        editor = nil
        draft = Guess()
        notice = nil
    }

    private func stop() {
        active = false
        job?.cancel()
        job = nil
        clear()
    }

    private func load(standings: Bool = false, saving fixture: ScoreFixture? = nil) {
        guard current, job == nil else { return }
        let guess = draft
        if let fixture {
            guard editor == fixture, !standings, guess.valid, fixture.my_prediction.value != guess else { return }
        }
        clear()
        ranking = standings
        job = Task { @MainActor in
            defer { if !Task.isCancelled { job = nil } }
            guard current else { return }
            var submitted = false
            do {
                if let fixture {
                    // Recheck the published matchup and existing pick before changing it.
                    let latest = try await ScoreFixture.upcoming(token: token)
                    guard current else { return }
                    guard latest.contains(fixture), fixture.open else { throw ClientFailure.conflict }
                    submitted = true
                    let receipt: [String: Bool] = try await API.request("/api/mobile/predictions", "POST",
                        token: token, body: ["fixture_id": fixture.id, "home_score": guess.home_score,
                                             "away_score": guess.away_score])
                    guard current else { return }
                    guard receipt == ["ok": true] else { throw ClientFailure.unavailable }
                    notice = "Η πρόβλεψη \(guess.score) αποθηκεύτηκε."
                    return
                }
                if standings {
                    let result: ScoreBoard = try await API.request("/api/mobile/predictions/leaderboard", token: token)
                    guard current else { return }
                    guard result.valid else { throw ClientFailure.unavailable }
                    board = result
                } else {
                    let result = try await ScoreFixture.upcoming(token: token)
                    guard current else { return }
                    fixtures = result
                }
            } catch {
                guard current else { return }
                switch error {
                case ClientFailure.invalidSession:
                    stop()
                    NotificationCenter.default.post(name: lostSession, object: nil)
                case ClientFailure.unauthorised:
                    stop(); account.failure(error); dismiss()
                case ClientFailure.conflict:
                    notice = "Οι προβλέψεις έκλεισαν ή τα στοιχεία άλλαξαν. Ανανέωσε τους αγώνες."
                default:
                    notice = submitted
                        ? "Η αποθήκευση δεν επιβεβαιώθηκε. Ανανέωσε τους αγώνες για να δεις την τρέχουσα πρόβλεψη."
                        : communityNotice(error)
                }
            }
        }
    }

    private func match(_ item: ScoreFixture) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("\(item.home_team) – \(item.away_team)").font(.headline)
            let day = item.match_date.split(separator: "-").reversed().joined(separator: "/")
            if item.kickoff != nil, let time = item.match_time.value {
                Text("\(day) · \(String(time.prefix(5))) ώρα Κύπρου")
            } else { Text(day) }
            if let competition = item.competition.value, !competition.trimmed.isEmpty {
                Text(competition).font(.caption)
            }
            if let venue = item.venue.value, !venue.trimmed.isEmpty { Text(venue).font(.caption) }
            if let saved = item.my_prediction.value {
                Text("Η πρόβλεψή σου \(saved.score)").foregroundStyle(gold)
            }
        }
    }

    @ViewBuilder private func editing(_ item: ScoreFixture) -> some View {
        Section {
            match(item)
            Stepper("\(item.home_team) · \(draft.home_score)", value: $draft.home_score, in: 0...20)
            Stepper("\(item.away_team) · \(draft.away_score)", value: $draft.away_score, in: 0...20)
            Button("Αποθήκευση \(draft.score)") { load(saving: item) }
                .disabled(item.my_prediction.value == draft || !item.open).frame(minHeight: 44)
            Button("Ακύρωση") { editor = nil; draft = Guess() }.frame(minHeight: 44)
        } footer: {
            Text("Μπορείς να αλλάξεις την πρόβλεψή σου μέχρι τη σέντρα.")
        }
        .task(id: item.id) {
            // End an idle editor at kickoff. Check periodically as well in
            // case the device clock changes. The OS is the final authority.
            guard let start = item.kickoff else { return }
            while start.timeIntervalSinceNow > 0 {
                do { try await Task.sleep(for: .seconds(min(60, max(0, start.timeIntervalSinceNow)))) }
                catch { return }
            }
            guard current, editor == item, job == nil else { return }
            clear()
            notice = "Οι προβλέψεις έκλεισαν. Ανανέωσε τους αγώνες."
        }
    }

    @ViewBuilder private func standings(_ result: ScoreBoard) -> some View {
        Section {
            if let rank = result.my_rank.value { Text("Η θέση σου \(rank)").foregroundStyle(gold) }
            Text("5 βαθμοί για ακριβές σκορ ή 2 για σωστό αποτέλεσμα.").font(.footnote)
            if result.leaderboard.isEmpty { Text("Δεν υπάρχει ακόμη κατάταξη.") }
            ForEach(result.leaderboard, id: \.rank) { row in
                VStack(alignment: .leading, spacing: 4) {
                    Text("\(row.rank). \(row.name) · \(row.points) βαθμοί").font(.headline)
                    Text("Προβλέψεις \(row.predictions) · Ακριβή σκορ \(row.exacts)").font(.caption)
                }.accessibilityElement(children: .combine)
            }
        }
    }

    var body: some View {
        List {
            if let editor { editing(editor) }
            else {
                Picker("Προβολή", selection: Binding(get: { ranking }, set: { load(standings: $0) })) {
                    Text("Αγώνες").tag(false)
                    Text("Κατάταξη").tag(true)
                }.pickerStyle(.segmented)
                if job != nil { ProgressView("Ενημέρωση…") }
                if let notice { Text(notice).foregroundStyle(gold) }
                Button(ranking ? "Ανανέωση κατάταξης" : "Ανανέωση αγώνων") {
                    load(standings: ranking)
                }.frame(minHeight: 44)
                if let board { standings(board) }
                if let fixtures {
                    if fixtures.isEmpty { Text("Δεν υπάρχουν προσεχείς αγώνες της πρώτης ομάδας.") }
                    ForEach(fixtures) { item in
                        VStack(alignment: .leading, spacing: 8) {
                            match(item)
                            if item.open {
                                Button(item.my_prediction.value == nil ? "Πρόβλεψη" : "Αλλαγή πρόβλεψης") {
                                    guard current, job == nil, self.fixtures?.contains(item) == true else { return }
                                    guard item.open else {
                                        clear()
                                        notice = "Οι προβλέψεις έκλεισαν. Ανανέωσε τους αγώνες."
                                        return
                                    }
                                    draft = item.my_prediction.value ?? Guess()
                                    editor = item
                                }.frame(minHeight: 44)
                            } else { Text("Οι προβλέψεις έκλεισαν.").font(.footnote) }
                        }
                    }
                }
            }
        }
        .disabled(!current || job != nil)
        .onAppear {
            guard !active, account.token == token, phase == .active else { return }
            active = true
            load()
        }
        .onChange(of: account.token) { _, _ in stop(); dismiss() }
        .onChange(of: phase) { _, next in
            if next != .active {
                stop()
                if next == .background { dismiss() }
            } else if account.token == token {
                // A temporary interruption can also hide a completed save.
                // Restore only the refresh control, never an old editor.
                active = true
                notice = "Ανανέωσε για να δεις τα τελευταία στοιχεία."
            }
        }
        .onDisappear { stop() }
    }
}
