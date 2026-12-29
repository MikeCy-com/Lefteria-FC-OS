import SwiftUI
import UIKit

struct AdChoiceRows: View {
    let choices: [AdChoice]
    @Binding var selected: [String]

    var body: some View {
        ForEach(choices) { option in
            let checked = selected.contains(option.id)
            Button {
                // Keep order stable regardless of how the user tapped the filters.
                selected = choices.map(\.id).filter { $0 == option.id ? !checked : selected.contains($0) }
            } label: {
                HStack(spacing: 10) {
                    Image(systemName: checked ? "checkmark.circle.fill" : "circle")
                        .foregroundStyle(checked ? gold : Color.secondary)
                        .accessibilityHidden(true)
                    Text(option.title).multilineTextAlignment(.leading).foregroundStyle(.primary)
                    Spacer(minLength: 0)
                }
                .frame(minHeight: 44).contentShape(Rectangle())
            }
            .buttonStyle(.borderless)
            .accessibilityLabel(option.title)
            .accessibilityValue(checked ? "Επιλεγμένο" : "Χωρίς επιλογή")
            .accessibilityAddTraits(checked ? .isSelected : [])
        }
    }
}

@MainActor
struct AdPreferenceScreen: View {
    let token: String
    @EnvironmentObject private var account: StreamModel
    @Environment(\.scenePhase) private var phase
    @StateObject private var data = PageResource<AdPreferences>()

    private func read() async throws -> PageSnapshot<AdPreferences> {
        try await AdPreferences.fetch(token: token)
    }

    private func save(_ change: AdPreferences) {
        Task { @MainActor in
            guard phase == .active, account.token == token, let original = data.value,
                  change.revision == original.revision, !change.enabled || original.eligible else { return }
            await data.run({
                try await AdPreferences.fetch(token: token, edit: change)
            }, success: change.enabled ? "Οι προτιμήσεις σου αποθηκεύτηκαν."
                                       : "Η εξατομίκευση απενεργοποιήθηκε και οι επιλογές σου διαγράφηκαν.")
        }
    }

    var body: some View {
        Form {
            Section {
                Label("Εσύ επιλέγεις", systemImage: "hand.raised").font(.headline).foregroundStyle(gold)
                Text("Αν το επιτρέψεις, το FootVers θα προσαρμόζει τις διαφημίσεις στην ηλικιακή ομάδα του λογαριασμού σου και στις επιλογές σου. Η επαρχία και τα ενδιαφέροντα είναι προαιρετικά. Δεν χρησιμοποιούμε GPS.")
                Text("Μπορείς να απενεργοποιήσεις την εξατομίκευση οποτεδήποτε. Μπορεί να συνεχίσεις να βλέπεις γενικές διαφημίσεις.")
                    .font(.callout).foregroundStyle(.secondary)
            }
            if data.busy { ProgressView("Ενημέρωση προτιμήσεων…") }
            if let notice = data.notice { Text(notice).foregroundStyle(gold) }
            if let preferences = data.value {
                AdPreferenceEditor(original: preferences, save: save).id(preferences)
            } else if !data.busy {
                Button("Ανανέωση προτιμήσεων") { Task { await data.run(read) } }.frame(minHeight: 44)
            }
        }
        .navigationTitle("Προτιμήσεις διαφημίσεων")
        .navigationBarTitleDisplayMode(.inline)
        .onChange(of: data.notice) { _, message in
            if let message, phase == .active, account.token == token {
                UIAccessibility.post(notification: .announcement, argument: message)
            }
        }
        .modifier(FreshPage(data: data, token: token, read: read))
    }
}

private struct AdPreferenceEditor: View {
    let original: AdPreferences
    let save: (AdPreferences) -> Void
    @State private var draft: AdPreferences

    init(original: AdPreferences, save: @escaping (AdPreferences) -> Void) {
        self.original = original
        self.save = save
        _draft = State(initialValue: original)
    }

    var body: some View {
        Section {
            if original.eligible {
                Toggle("Εξατομικευμένες διαφημίσεις", isOn: Binding(get: { draft.enabled }, set: { enabled in
                    if enabled { draft.enabled = true } else { draft.disable() }
                }))
                if original.enabled && !draft.enabled {
                    Text("Με την αποθήκευση θα διαγραφούν η επαρχία και τα ενδιαφέροντα που επέλεξες.")
                        .font(.callout)
                }
            } else {
                Text("Η εξατομίκευση είναι διαθέσιμη μόνο σε επιλέξιμους ενήλικους λογαριασμούς.")
                if original.enabled {
                    Button("Διαγραφή επιλογών και απενεργοποίηση", role: .destructive) {
                        var withdrawal = original
                        withdrawal.disable()
                        save(withdrawal)
                    }.frame(minHeight: 44)
                }
            }
        }
        if draft.enabled && original.eligible {
            Section("Περιοχή") {
                Picker("Επαρχία", selection: $draft.district) {
                    Text("Χωρίς επιλογή").tag(String?.none)
                    ForEach(AdChoice.districts) { district in
                        Text(district.title).tag(Optional(district.id))
                    }
                }
            }
            Section("Ποδοσφαιρικά ενδιαφέροντα") {
                AdChoiceRows(choices: AdChoice.interests, selected: $draft.interests)
                if !draft.interests.isEmpty {
                    Button("Καθαρισμός ενδιαφερόντων") { draft.interests = [] }.frame(minHeight: 44)
                }
            }
        }
        if original.eligible {
            Section {
                Button("Αποθήκευση προτιμήσεων") { save(draft) }
                    .frame(minHeight: 44).disabled(draft == original)
                if draft != original {
                    Button("Αναίρεση αλλαγών") { draft = original }.frame(minHeight: 44)
                }
            }
        }
    }
}
