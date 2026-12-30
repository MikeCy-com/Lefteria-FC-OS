package cy.lefteria.footvers;

import android.app.Activity;
import android.text.TextWatcher;
import android.text.Editable;
import android.view.View;
import android.content.Intent;
import android.view.Gravity;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.List;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.DiscoveryPolicy.Interests;

/** Explicit topic choices. The club ranks the timeline and enforces mutes. */
final class Discovery {
    private static final String PREFERENCES = ClubApi.SOCIAL + "/my-topics";
    private final CommunityActivity page;
    private final ProfilePages screen;
    private List<String> popular;
    private Interests interests;
    private String query = "";

    Discovery(CommunityActivity page) {
        this.page = page;
        screen = new ProfilePages(page);
    }

    private static Object[] values(JSONArray rows, int limit) throws Exception {
        if (rows.length() > limit) throw new ClubApi.Changed();
        Object[] values = new Object[rows.length()];
        for (int i = 0; i < values.length; i++) values[i] = rows.get(i);
        return values;
    }

    private static Interests preferences(JSONObject reply) throws Exception {
        return new Interests(reply.get("revision"), values(reply.getJSONArray("followed"), 50),
                values(reply.getJSONArray("muted"), 50));
    }

    void open() {
        screen.begin("Εξερεύνηση", null, this::open);
        screen.request(() -> preferences(ClubApi.json(PREFERENCES, "GET", null, page.token)), choices -> {
            interests = choices;
            screen.request(this::trending, tags -> {
                popular = tags;
                home();
            });
        });
    }

    private List<String> trending() throws Exception {
        // Suggestions are optional. A missing list never stands in for the actual preference receipt.
        try {
            JSONObject data = ClubApi.json(ClubApi.SOCIAL + "/topics", "GET", null, page.token);
            return DiscoveryPolicy.tags(values(data.getJSONArray("tags"), 8), 8);
        } catch (ClubApi.SessionExpired expired) {
            throw expired;
        } catch (Exception unavailable) {
            return null;
        }
    }

    private void home() {
        screen.begin("Εξερεύνηση", null, this::open);
        EditText search = page.input("Αναζήτηση θέματος", query, 128);
        search.setSingleLine(true);
        search.setHint("#ποδόσφαιρο");
        search.setSelection(search.length());
        Runnable find = () -> {
            String tag = DiscoveryPolicy.tag(search.getText().toString());
            if (tag == null) search.setError("Γράψε έως 64 ελληνικά ή λατινικά γράμματα, αριθμούς ή _.");
            else topic(tag);
        };
        search.setImeOptions(EditorInfo.IME_ACTION_SEARCH | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        search.setOnEditorActionListener((v, action, event) -> {
            if (action != EditorInfo.IME_ACTION_SEARCH) return false;
            find.run();
            return true;
        });
        Button findTag = page.primary(page.fields, "Αναζήτηση", R.drawable.feed_search, find);
        Button clear = page.action("Καθαρισμός αναζήτησης", () -> {
            search.setText("");
            search.requestFocus();
        });
        page.fields.addView(clear, -1, -2);
        LinearLayout mine = screen.panel(CommunityActivity.LIME);
        screen.heading(mine, "Τα θέματά μου", WHITE);
        mine.addView(page.label("Ακολουθείς " + interests.followed.size() + "  ·  Σε σίγαση "
                + interests.muted.size(), 15, CommunityActivity.LIME));
        if (interests.followed.isEmpty()) mine.addView(page.label(
                "Ακολούθησε ένα θέμα για να βλέπεις τις σχετικές αναρτήσεις εδώ.", 15, WHITE));
        else screen.primary(mine, "Δες τη ροή θεμάτων", () -> select(null));
        List<String> visible = interests.suggestions(popular);
        if (visible == null) {
            page.paragraph("Δεν φορτώθηκαν τα δημοφιλή θέματα.");
            page.button("Νέα προσπάθεια", this::open);
        } else if (visible.isEmpty()) page.paragraph("Δεν υπάρχουν δημοφιλή θέματα.");
        List<java.util.function.Predicate<String>> groups = new java.util.ArrayList<>();
        if (visible != null) section(groups, "Δημοφιλή θέματα", visible);
        section(groups, "Ακολουθείς", interests.followed);
        section(groups, "Σε σίγαση", interests.muted);
        TextView empty = page.label("Δεν βρέθηκε θέμα στις λίστες σου.", 15, WHITE);
        empty.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        page.fields.addView(empty);
        page.button("Ανανέωση", this::open);

        Runnable filter = () -> {
            query = search.getText().toString();
            boolean filtering = !query.trim().isEmpty();
            String tag = DiscoveryPolicy.tag(query);
            clear.setVisibility(filtering ? View.VISIBLE : View.GONE);
            mine.setVisibility(filtering ? View.GONE : View.VISIBLE);
            findTag.setEnabled(tag != null);
            findTag.setText(tag == null ? "Αναζήτηση" : "Άνοιγμα #" + tag);
            boolean found = false;
            for (var group : groups) found |= group.test(query);
            empty.setVisibility(filtering && !found ? View.VISIBLE : View.GONE);
        };
        search.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int added) {}
            @Override public void afterTextChanged(Editable value) { filter.run(); }
        });
        filter.run();
    }

    private void section(List<java.util.function.Predicate<String>> groups, String title, List<String> tags) {
        if (tags.isEmpty()) return;
        LinearLayout list = page.column();
        list.setPadding(0, 0, 0, 0);
        page.fields.addView(list, -1, -2);
        TextView heading = page.label(title, 17, CommunityActivity.LIME);
        heading.setAccessibilityHeading(true);
        list.addView(heading);
        for (String tag : tags) {
            Button row = page.action("#" + tag + "   ›", () -> topic(tag));
            row.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            row.setContentDescription("Θέμα " + tag);
            list.addView(row, -1, -2);
        }
        groups.add(query -> {
            int matches = 0;
            for (int i = 0; i < tags.size(); i++) {
                boolean show = DiscoveryPolicy.matchesTopic(tags.get(i), query);
                list.getChildAt(i + 1).setVisibility(show ? View.VISIBLE : View.GONE);
                if (show) matches++;
            }
            heading.setText(title + " · " + matches);
            list.setVisibility(matches == 0 ? View.GONE : View.VISIBLE);
            return matches > 0;
        });
    }

    private void select(String tag) {
        if (!page.sameAccount()) { page.finish(); return; }
        Intent result = new Intent().putExtra("channel", tag == null ? FeedPolicy.TOPICS : FeedPolicy.TAG);
        if (tag != null) result.putExtra("tag", tag);
        page.setResult(Activity.RESULT_OK, result);
        page.finish();
    }

    private void topic(String tag) {
        screen.begin("Θέμα", this::home, this::open);
        boolean followed = interests.followed.contains(tag), muted = interests.muted.contains(tag);
        LinearLayout panel = screen.panel(GOLD);
        screen.heading(panel, "#" + tag, WHITE);
        TextView state = page.label(muted ? "Σε σίγαση" : followed ? "Ακολουθείς αυτό το θέμα"
                : "Δεν ακολουθείς αυτό το θέμα", 15, GOLD);
        panel.addView(state);
        if (muted) panel.addView(page.label("Αφαίρεσε τη σίγαση για να βλέπεις σχετικές αναρτήσεις.", 15, WHITE));
        else screen.primary(panel, "Δες αναρτήσεις", () -> select(tag));
        if (!followed) choice(tag, "follow", "Ακολούθηση");
        if (!muted) choice(tag, "mute", "Σίγαση θέματος");
        if (followed || muted) choice(tag, "clear", muted ? "Άρση σίγασης" : "Διακοπή ακολούθησης");
        page.button("Όλα τα θέματα", this::home);
    }

    private void choice(String tag, String action, String label) {
        Interests before = interests;
        if (!before.allows(tag, action)) {
            page.paragraph("Έφτασες το όριο των 50 θεμάτων σε αυτή τη λίστα.");
            return;
        }
        page.button(label, () -> {
            screen.begin("Θέμα", null, this::open);
            screen.request(() -> {
                JSONObject body = new JSONObject().put("tag", tag).put("action", action)
                        .put("expected_revision", before.revision);
                return preferences(ClubApi.json(PREFERENCES, "PUT", body, page.token));
            }, after -> {
                if (interests != before || !before.confirms(tag, action, after)) throw new ClubApi.Changed();
                interests = after;
                topic(tag);
                page.message("Η επιλογή σου αποθηκεύτηκε.");
            });
        });
    }
}
