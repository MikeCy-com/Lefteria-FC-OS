package cy.lefteria.footvers;

import android.app.Activity;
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
        EditText search = page.input("Αναζήτηση θέματος", "", 128);
        search.setHint("#ποδόσφαιρο");
        Runnable find = () -> {
            String tag = DiscoveryPolicy.tag(search.getText().toString());
            if (tag == null) search.setError("Γράψε έως 64 ελληνικά ή λατινικά γράμματα, αριθμούς ή _.");
            else topic(tag);
        };
        search.setImeOptions(EditorInfo.IME_ACTION_SEARCH);
        search.setOnEditorActionListener((v, action, event) -> {
            if (action != EditorInfo.IME_ACTION_SEARCH) return false;
            find.run();
            return true;
        });
        page.button("Αναζήτηση", find);
        LinearLayout mine = screen.panel(GOLD);
        screen.heading(mine, "Τα θέματά μου", WHITE);
        mine.addView(page.label("Ακολουθείς " + interests.followed.size() + "  ·  Σε σίγαση "
                + interests.muted.size(), 15, GOLD));
        if (interests.followed.isEmpty()) mine.addView(page.label(
                "Ακολούθησε ένα θέμα για να βλέπεις τις σχετικές αναρτήσεις εδώ.", 15, WHITE));
        else screen.primary(mine, "Δες τη ροή θεμάτων", () -> select(null));
        List<String> visible = interests.suggestions(popular);
        if (visible == null) {
            page.paragraph("Δεν φορτώθηκαν τα δημοφιλή θέματα. Μπορείς να αναζητήσεις θέματα και να αλλάξεις τις επιλογές σου.");
            page.button("Νέα προσπάθεια για δημοφιλή θέματα", this::open);
        } else section("Δημοφιλή θέματα", visible);
        section("Ακολουθείς", interests.followed);
        section("Σε σίγαση", interests.muted);
        page.button("Ανανέωση", this::open);
    }

    private void section(String title, List<String> tags) {
        if (tags.isEmpty()) return;
        screen.heading(page.fields, title, WHITE);
        for (String tag : tags) {
            Button row = page.action("#" + tag + "   ›", () -> topic(tag));
            row.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            row.setContentDescription("Θέμα " + tag);
            page.fields.addView(row, -1, -2);
        }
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
