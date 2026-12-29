package cy.lefteria.footvers;

import android.view.View;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** Closed, ordered choices shared by fan preferences, campaign drafts and owner receipts. */
final class AdAudience {
    static final Group DISTRICTS = new Group("Επαρχίες", "Όλες οι επαρχίες",
            new String[]{"nicosia", "limassol", "larnaca", "paphos", "famagusta", "kyrenia"},
            new String[]{"Λευκωσία", "Λεμεσός", "Λάρνακα", "Πάφος", "Αμμόχωστος", "Κερύνεια"});
    private static final Group AGES = new Group("Ηλικίες", "Όλοι οι ενήλικες",
            new String[]{"18_24", "25_34", "35_44", "45_54", "55_plus"},
            new String[]{"18–24", "25–34", "35–44", "45–54", "55+"});
    static final Group INTERESTS = new Group("Ποδοσφαιρικά ενδιαφέροντα", "Όλα τα ενδιαφέροντα",
            new String[]{"matches", "local", "international", "transfers", "training", "tactics", "goalkeeping", "equipment"},
            new String[]{"Αγώνες", "Κυπριακό ποδόσφαιρο", "Διεθνές ποδόσφαιρο", "Μεταγραφές",
                    "Προπόνηση", "Τακτική", "Τερματοφύλακες", "Εξοπλισμός"});

    static final class Group {
        final String title, any;
        final List<String> keys;
        final String[] labels;

        Group(String title, String any, String[] keys, String[] labels) {
            this.title = title;
            this.any = any;
            this.keys = Arrays.asList(keys);
            this.labels = labels;
        }

        List<String> read(JSONArray values) throws Exception {
            if (values.length() > keys.size()) throw new IOException();
            List<String> result = new ArrayList<>();
            for (int i = 0; i < values.length(); i++) {
                if (!(values.get(i) instanceof String key) || !keys.contains(key) || result.contains(key))
                    throw new IOException();
                result.add(key);
            }
            result.sort((a, b) -> Integer.compare(keys.indexOf(a), keys.indexOf(b)));
            return result;
        }

        String describe(List<String> selection) {
            if (selection.isEmpty()) return any;
            List<String> selected = new ArrayList<>();
            for (String key : selection) selected.add(labels[keys.indexOf(key)]);
            return String.join(", ", selected);
        }
    }

    private final List<String> districts, ages, interests;

    private AdAudience(List<String> districts, List<String> ages, List<String> interests) {
        this.districts = districts;
        this.ages = ages;
        this.interests = interests;
    }

    static AdAudience read(JSONObject value) throws Exception {
        return new AdAudience(DISTRICTS.read(value.getJSONArray("districts")),
                AGES.read(value.getJSONArray("age_bands")), INTERESTS.read(value.getJSONArray("interests")));
    }

    boolean broad() { return districts.isEmpty() && ages.isEmpty() && interests.isEmpty(); }

    JSONObject json() throws Exception {
        return new JSONObject().put("districts", new JSONArray(districts)).put("age_bands", new JSONArray(ages))
                .put("interests", new JSONArray(interests));
    }

    String describe() {
        if (broad()) return "Όλοι οι ενήλικες · Χωρίς φίλτρα";
        return DISTRICTS.describe(districts) + " · " + AGES.describe(ages) + " · " + INTERESTS.describe(interests);
    }

    static final class Options {
        final LinearLayout rows;
        private final Group group;
        private final List<CheckBox> boxes = new ArrayList<>();
        private Button disclosure;

        Options(CommunityActivity page, Group group, List<String> initial, Consumer<List<String>> changed) {
            this.group = group;
            rows = page.column();
            for (int i = 0; i < group.keys.size(); i++) {
                CheckBox box = new CheckBox(page);
                box.setText(group.labels[i]);
                box.setTextSize(16);
                box.setTextColor(WHITE);
                box.setMinHeight(page.dp(48));
                box.setSaveEnabled(false);
                box.setChecked(initial.contains(group.keys.get(i)));
                if (changed != null) box.setOnCheckedChangeListener((v, checked) -> changed.accept(selected()));
                boxes.add(box);
                rows.addView(box, -1, -2);
            }
        }

        void collapsible(CommunityActivity page, LinearLayout panel, TextView summary) {
            disclosure = page.action(group.title, () -> expand(rows.getVisibility() == View.GONE));
            expand(false);
            panel.addView(disclosure);
            panel.addView(summary);
            panel.addView(rows);
        }

        private void expand(boolean expanded) {
            rows.setVisibility(expanded ? View.VISIBLE : View.GONE);
            disclosure.setText((expanded ? "−  " : "+  ") + group.title);
            disclosure.setContentDescription(group.title + (expanded ? " · Σύμπτυξη" : " · Εμφάνιση επιλογών"));
        }

        List<String> selected() {
            List<String> result = new ArrayList<>();
            for (int i = 0; i < boxes.size(); i++)
                if (boxes.get(i).isChecked()) result.add(group.keys.get(i));
            return result;
        }

        void clear() { for (CheckBox box : boxes) box.setChecked(false); }
        void enable(boolean enabled) { for (CheckBox box : boxes) box.setEnabled(enabled); }
    }

    static final class Picker {
        private final Options districts, ages, interests;

        Picker(CommunityActivity page, ProfilePages screen, Runnable changed) {
            LinearLayout panel = screen.panel(WHITE);
            screen.heading(panel, "Κοινό διαφήμισης", WHITE);
            panel.addView(page.label("Άφησε κενές τις κατηγορίες που δεν θέλεις να περιορίσεις. " +
                    "Κάθε άτομο πρέπει να ταιριάζει με τουλάχιστον μία επιλογή σε κάθε κατηγορία που συμπληρώνεις. " +
                    "Τα φίλτρα αφορούν μόνο ενήλικες που έχουν συναινέσει.", 15, WHITE));
            districts = section(page, panel, DISTRICTS, changed);
            ages = section(page, panel, AGES, changed);
            interests = section(page, panel, INTERESTS, changed);
            panel.addView(page.action("Καθαρισμός όλων των φίλτρων", () -> {
                districts.clear();
                ages.clear();
                interests.clear();
            }));
        }

        private Options section(CommunityActivity page, LinearLayout panel, Group group, Runnable changed) {
            TextView current = page.label(group.any, 15, WHITE);
            Options options = new Options(page, group, Collections.emptyList(), values -> {
                current.setText(group.describe(values));
                changed.run();
            });
            options.collapsible(page, panel, current);
            return options;
        }

        void enable(boolean enabled) {
            districts.enable(enabled);
            ages.enable(enabled);
            interests.enable(enabled);
        }

        AdAudience selected() { return new AdAudience(districts.selected(), ages.selected(), interests.selected()); }
    }
}
