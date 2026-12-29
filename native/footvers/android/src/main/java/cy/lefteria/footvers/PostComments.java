package cy.lefteria.footvers;

import android.view.inputmethod.EditorInfo;
import android.widget.EditText;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Objects;
import java.util.UUID;
import java.util.concurrent.Callable;

/** A single page of the signed-in member's discussion. No disk cache or saved draft. */
final class PostComments {
    static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("d MMM, HH:mm",
            Locale.forLanguageTag("el-CY")).withZone(ZoneId.of("Asia/Nicosia"));
    private final CommunityActivity screen;
    private final UUID post;
    private final String path;
    Runnable backToPost;
    private final String session;
    private final boolean canWrite;
    private boolean mentions;
    private int offset, next = -1;
    private List<Comment> rows = new ArrayList<>();
    private EditText editor;
    private Comment reply;
    private UUID writeId, lastParent;
    private String lastBody;

    PostComments(CommunityActivity screen, UUID post) {
        this.screen = screen;
        this.post = post;
        this.path = ClubApi.SOCIAL + "/posts/" + post + "/comments";
        session = screen.token;
        canWrite = Boolean.TRUE.equals(screen.settings.opt("posts"));
    }

    static UUID uuid(Object value) throws IOException {
        if (!(value instanceof String text)) throw new IOException();
        UUID id = UUID.fromString(text);
        if (!id.toString().equalsIgnoreCase(text) || id.equals(new UUID(0, 0))) throw new IOException();
        return id;
    }

    static final class Comment {
        final UUID id, parent;
        final boolean own, approved;
        final String body, author, date;

        Comment(JSONObject data, UUID post) throws Exception {
            id = uuid(data.get("id"));
            parent = data.isNull("parent_id") ? null : uuid(data.get("parent_id"));
            if (!data.has("parent_id") || id.equals(parent) ||
                    (!data.isNull("post_id") && !post.equals(uuid(data.get("post_id")))) ||
                    !(data.get("own") instanceof Boolean) || !(data.get("body") instanceof String) ||
                    !(data.get("author_name") instanceof String)) throw new IOException();
            own = data.getBoolean("own");
            approved = "approved".equals(data.get("state"));
            if (!approved && !(own && "pending".equals(data.get("state")))) throw new ClubApi.Denied();
            body = data.getString("body");
            author = data.getString("author_name");
            date = DATE.format(OffsetDateTime.parse(data.getString("created_at")));
            if (body.trim().isEmpty() || body.codePointCount(0, body.length()) > 1000 ||
                    author.trim().isEmpty() || author.codePointCount(0, author.length()) > 100)
                throw new IOException();
        }
    }

    private void checkSession() throws ClubApi.Denied {
        try {
            if (!screen.isFinishing() && !screen.isDestroyed() &&
                    session.equals(new SessionVault(screen).restore())) return;
        } catch (Exception unavailable) { /* Fail closed without logging or clearing a new session. */ }
        throw new ClubApi.Denied();
    }

    private <T> void request(Callable<T> read, CommunityActivity.Accepted<T> display) {
        screen.run(() -> {
            checkSession();
            try { return read.call(); }
            finally { checkSession(); }
        }, display);
    }

    void open() { load(false, 0); }

    private void load(boolean filter, int start) {
        screen.page("Σχόλια", backToPost);
        screen.button("Ανανέωση σχολίων", () -> load(filter, start));
        request(() -> ClubApi.json(path + "?offset=" + start + "&mentions=" + filter, "GET", null, session), data -> {
            JSONArray items = data.getJSONArray("items");
            if (items.length() > 20 || !data.has("next_offset")) throw new IOException();
            int more = -1;
            if (!data.isNull("next_offset")) {
                if (items.length() != 20 || start >= 10_000 ||
                        !Integer.valueOf(start + 20).equals(data.get("next_offset"))) throw new IOException();
                more = start + 20;
            }
            List<Comment> page = new ArrayList<>();
            HashSet<UUID> seen = new HashSet<>();
            for (int i = 0; i < items.length(); i++) {
                Comment row = new Comment(items.getJSONObject(i), post);
                if (!seen.add(row.id)) throw new IOException();
                page.add(row);
            }
            mentions = filter;
            offset = start;
            next = more;
            rows = page;
            render();
        });
    }

    private void clearDraft() {
        editor = null;
        reply = null;
        writeId = lastParent = null;
        lastBody = null;
    }

    // Changing page or reply target cannot silently convert a failed reply into a new comment.
    private void leaveDraft(Runnable action) {
        if (reply == null && writeId == null && (editor == null || editor.length() == 0)) action.run();
        else screen.confirm("Να απορριφθεί το πρόχειρο μαζί με την επιλογή απάντησης;", () -> {
            clearDraft();
            action.run();
        });
    }

    private void render() {
        screen.page(mentions ? "Αναφορές σε εμένα" : "Σχόλια", backToPost);
        screen.button(mentions ? "Όλα τα σχόλια" : "Αναφορές σε εμένα", () -> leaveDraft(() -> load(!mentions, 0)));
        screen.button("Ανανέωση σχολίων", () -> leaveDraft(() -> load(mentions, 0)));
        if (canWrite) {
            if (reply != null) {
                screen.paragraph("Απάντηση σε " + reply.author + "\n" + reply.body);
                screen.button("Ακύρωση απάντησης", () -> leaveDraft(this::render));
            }
            editor = screen.input(reply == null ? "Νέο σχόλιο" : "Απάντηση", "", 1000);
            editor.setImeOptions(editor.getImeOptions() | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
            screen.paragraph("Έως 1.000 χαρακτήρες. Τα νέα σχόλια ελέγχονται πριν δημοσιευτούν.");
            screen.button(reply == null ? "Στείλε σχόλιο" : "Στείλε απάντηση", this::send);
        }
        if (rows.isEmpty()) screen.paragraph(offset > 0 ? "Δεν υπάρχουν άλλα σχόλια." :
                mentions ? "Δεν υπάρχει σχόλιο που να σε αναφέρει." : "Δεν υπάρχουν ακόμη σχόλια.");
        for (Comment row : rows) {
            screen.fields.addView(screen.label((row.parent == null ? "" : "Απάντηση · ") + row.author +
                    " · " + row.date, 14, CommunityActivity.GOLD));
            screen.paragraph(row.body);
            if (!row.approved) screen.paragraph("Σε έλεγχο · ορατό μόνο σε εσένα");
            if (canWrite && row.approved && row.parent == null)
                screen.button("Απάντηση", () -> leaveDraft(() -> { reply = row; render(); editor.requestFocus(); }));
            if (row.own) screen.button("Διαγραφή", () -> remove(row));
        }
        if (offset > 0) screen.button("Προηγούμενα σχόλια", () -> leaveDraft(() -> load(mentions, offset - 20)));
        if (next >= 0) screen.button("Επόμενα σχόλια", () -> leaveDraft(() -> load(mentions, next)));
    }

    private void send() {
        if (!canWrite || editor == null) return;
        String body = editor.getText().toString().trim();
        if (body.isEmpty() || body.length() > 1000) { screen.message("Γράψε έως 1.000 χαρακτήρες."); return; }
        if (reply != null && (!rows.contains(reply) || reply.parent != null || !reply.approved)) return;
        UUID parent = reply == null ? null : reply.id;
        if (!body.equals(lastBody) || !Objects.equals(parent, lastParent)) {
            writeId = UUID.randomUUID();
            lastParent = parent;
            lastBody = body;
        }
        UUID id = writeId;
        request(() -> {
            JSONObject input = new JSONObject().put("body", body).put("parent_id", parent == null ? JSONObject.NULL : parent.toString());
            return new Comment(ClubApi.json(path + "/" + id, "PUT", input, session), post);
        }, saved -> {
            if (!saved.own || !id.equals(saved.id) || !Objects.equals(parent, saved.parent) || !body.equals(saved.body))
                throw new IOException();
            clearDraft();
            if (mentions) { load(false, 0); return; }
            rows.removeIf(item -> item.id.equals(id));
            rows.add(0, saved);
            render();
            screen.message(saved.approved ? "Το σχόλιο δημοσιεύτηκε." : "Το σχόλιο στάλθηκε για έλεγχο.");
        });
    }

    private void remove(Comment row) {
        if (!row.own || !rows.contains(row)) return;
        if (reply != null || writeId != null || (editor != null && editor.length() != 0)) {
            screen.message("Στείλε ή απόρριψε πρώτα το πρόχειρο με την ανανέωση.");
            return;
        }
        screen.confirm(row.parent == null ? "Να διαγραφεί το σχόλιό σου; Θα κρυφτούν και οι απαντήσεις του."
                : "Να διαγραφεί η απάντησή σου;", () -> request(
                () -> ClubApi.transfer(path + "/" + row.id, "DELETE", null, session, false, false, null),
                ignored -> { clearDraft(); load(mentions, 0); }));
    }
}
