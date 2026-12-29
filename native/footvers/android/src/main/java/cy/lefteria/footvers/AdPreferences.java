package cy.lefteria.footvers;

import android.view.View;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.util.Collections;
import java.util.List;
import java.util.Objects;

import static cy.lefteria.footvers.AdAudience.DISTRICTS;
import static cy.lefteria.footvers.AdAudience.INTERESTS;
import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** Voluntary personalization. Neither device location nor a client-supplied age is collected. */
final class AdPreferences {
    static final String TITLE = "Προτιμήσεις διαφημίσεων";
    private final CommunityActivity page;
    private final ProfilePages screen;

    AdPreferences(CommunityActivity page) {
        this.page = page;
        screen = new ProfilePages(page);
    }

    private static final class State {
        final int revision;
        final boolean eligible, enabled;
        final String district;
        final List<String> interests;

        State(JSONObject data) throws Exception {
            if (!(data.get("revision") instanceof Integer version) || version < 0
                    || !(data.get("eligible") instanceof Boolean allowed)
                    || !(data.get("enabled") instanceof Boolean on)) throw new IOException();
            revision = version;
            eligible = allowed;
            enabled = on;
            district = data.isNull("district") ? null : data.getString("district");
            if (district != null && !DISTRICTS.keys.contains(district)) throw new IOException();
            interests = INTERESTS.read(data.getJSONArray("interests"));
            if (!enabled && (district != null || !interests.isEmpty())) throw new IOException();
        }
    }

    void open() {
        screen.begin(TITLE, page::profile, this::open);
        screen.request(() -> new State(ClubApi.json(WorldCatalog.PATH + "/ad-preferences", "POST",
                new JSONObject(), page.token)), this::display);
    }

    private void display(State state) {
        LinearLayout panel = screen.panel(GOLD);
        screen.heading(panel, state.enabled && state.eligible ? "Εξατομίκευση ενεργή" :
                state.enabled ? "Εξατομίκευση σε παύση" : "Εξατομίκευση ανενεργή", WHITE);
        panel.addView(page.label("Αν το επιτρέψεις, οι διαφημίσεις θα μπορούν να ταιριάζουν στην ηλικιακή " +
                "ομάδα του λογαριασμού σου και στις επιλογές σου. Δεν χρησιμοποιούμε GPS.", 16, WHITE));
        panel.addView(page.label("Μπορείς να ανακαλέσεις τη συγκατάθεσή σου και να διαγράψεις τις επιλογές σου. " +
                "Ενδέχεται να βλέπεις διαφημίσεις χωρίς εξατομίκευση.", 15, WHITE));

        if (!state.eligible) {
            page.paragraph("Η εξατομίκευση είναι διαθέσιμη μόνο για επιλέξιμους ενήλικες.");
            if (state.enabled) screen.primary(page.fields, "Απενεργοποίηση και διαγραφή επιλογών",
                    () -> save(state, false, null, Collections.emptyList()));
            page.button("Ανανέωση", this::open);
            return;
        }

        CheckBox optIn = page.option("Επιτρέπω την εξατομίκευση διαφημίσεων", state.enabled);
        optIn.setTextColor(WHITE);
        optIn.setSaveEnabled(false);
        TextView caption = page.label("Επαρχία · Προαιρετικά", 15, GOLD);
        page.fields.addView(caption);
        String[] districts = new String[DISTRICTS.labels.length + 1];
        districts[0] = "Χωρίς επιλογή";
        System.arraycopy(DISTRICTS.labels, 0, districts, 1, DISTRICTS.labels.length);
        Spinner district = page.choice(caption, districts);
        district.setSelection(DISTRICTS.keys.indexOf(state.district) + 1);
        LinearLayout interests = screen.panel(WHITE);
        screen.heading(interests, INTERESTS.title, WHITE);
        interests.addView(page.label("Προαιρετικά · Διάλεξε όσα θέλεις.", 15, GOLD));
        AdAudience.Options choices = new AdAudience.Options(page, INTERESTS, state.interests, null);
        interests.addView(choices.rows);

        Button save = page.action("Αποθήκευση", () -> {
            boolean on = optIn.isChecked();
            int index = district.getSelectedItemPosition() - 1;
            save(state, on, on && index >= 0 ? DISTRICTS.keys.get(index) : null,
                    on ? choices.selected() : Collections.emptyList());
        });
        page.fields.addView(save);
        Runnable visibility = () -> {
            boolean on = optIn.isChecked();
            int display = on ? View.VISIBLE : View.GONE;
            caption.setVisibility(display);
            district.setVisibility(display);
            interests.setVisibility(display);
            save.setVisibility(on || state.enabled ? View.VISIBLE : View.GONE);
            save.setText(on ? "Αποθήκευση επιλογών" : "Απενεργοποίηση και διαγραφή επιλογών");
        };
        optIn.setOnCheckedChangeListener((view, on) -> {
            if (!on) { district.setSelection(0); choices.clear(); }
            visibility.run();
        });
        visibility.run();
        page.button("Επιστροφή χωρίς αλλαγές", page::profile);
    }

    private void save(State previous, boolean on, String district, List<String> interests) {
        if (on && !previous.eligible) return;
        screen.begin(TITLE, page::profile, this::open);
        screen.request(() -> {
            JSONObject request = new JSONObject().put("revision", previous.revision).put("enabled", on)
                    .put("district", district == null ? JSONObject.NULL : district)
                    .put("interests", new JSONArray(interests));
            return new State(ClubApi.json(WorldCatalog.PATH + "/ad-preferences/update", "POST", request, page.token));
        }, result -> {
            if (result.revision <= previous.revision || on && !result.eligible
                    || result.enabled != on || !Objects.equals(result.district, district)
                    || !result.interests.equals(interests)) throw new ClubApi.Changed();
            display(result);
            page.message(on ? "Οι επιλογές αποθηκεύτηκαν." : "Η εξατομίκευση απενεργοποιήθηκε και οι επιλογές διαγράφηκαν.");
        });
    }
}
