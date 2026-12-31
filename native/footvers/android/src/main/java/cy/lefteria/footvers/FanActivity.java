package cy.lefteria.footvers;

import android.text.Editable;
import android.text.TextWatcher;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.text.Normalizer;
import java.time.OffsetDateTime;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.UUID;
import java.util.concurrent.Callable;

/** A private, foreground-only view of the OS activity projection. No notification registration. */
final class FanActivity {
    private static final String PATH = ClubApi.SOCIAL + "/activity";
    private final CommunityActivity page;
    private final String session;

    FanActivity(CommunityActivity page) {
        this.page = page;
        this.session = page.token;
    }

    private enum Filter {
        ALL("all", "Όλα"), CONVERSATION("conversation", "Συζητήσεις"),
        MENTIONS("mentions", "Αναφορές"), REPOSTS("reposts", "Αναδημοσιεύσεις");
        final String key, title;
        Filter(String key, String title) { this.key = key; this.title = title; }
    }

    private static String text(JSONObject data, String field, int limit) throws Exception {
        if (!(data.get(field) instanceof String value) || value.codePointCount(0, value.length()) > limit)
            throw new IOException();
        return value;
    }

    private static final class Event {
        final UUID post, comment;
        final int revision;
        final String kind, date, label, excerpt;

        Event(JSONObject item, Filter selected) throws Exception {
            post = PostComments.uuid(item.get("post_id"));
            if (!(item.get("revision") instanceof Integer number) || number < 1 || !item.has("comment_id"))
                throw new IOException();
            revision = number;
            comment = item.isNull("comment_id") ? null : PostComments.uuid(item.get("comment_id"));
            kind = text(item, "kind", 16);
            String name = text(item, "name", 100);
            if (name.trim().isEmpty()) throw new IOException();
            label = name + " " + switch (kind) {
                case "comment" -> "σχολίασε την ανάρτησή σου";
                case "reply" -> "απάντησε στο σχόλιό σου";
                case "tagged" -> "σε ανέφερε σε σχόλιο";
                case "mention" -> "σε ανέφερε σε ανάρτηση";
                case "repost" -> "αναδημοσίευσε την ανάρτησή σου";
                default -> throw new IOException();
            };
            Filter group = switch (kind) {
                case "comment", "reply" -> Filter.CONVERSATION;
                case "mention", "tagged" -> Filter.MENTIONS;
                default -> Filter.REPOSTS;
            };
            if ((selected != Filter.ALL && group != selected) ||
                    (comment == null) != ("mention".equals(kind) || "repost".equals(kind)))
                throw new IOException();
            date = PostComments.DATE.format(OffsetDateTime.parse(text(item, "created_at", 64)));
            excerpt = text(item, "excerpt", 160);
        }
    }

    private void checkSession() throws ClubApi.Denied {
        try {
            if (!page.isFinishing() && !page.isDestroyed() && session.equals(new SessionVault(page).restore())) return;
        } catch (Exception unavailable) { /* Never clear a replacement account. */ }
        throw new ClubApi.Denied();
    }

    private <T> void request(Callable<T> read, CommunityActivity.Accepted<T> display) {
        page.run(() -> {
            checkSession();
            try { return read.call(); }
            finally { checkSession(); }
        }, display);
    }

    void open() { load(Filter.ALL, 0); }

    private void load(Filter filter, int offset) {
        load(filter, offset, "");
    }

    private void load(Filter filter, int offset, String search) {
        if (offset < 0 || offset > 10_000 || offset % 20 != 0) return;
        page.page("Δραστηριότητα", null);
        page.button("Ανανέωση δραστηριότητας", () -> load(filter, offset, search));
        request(() -> ClubApi.json(PATH + "?filter=" + filter.key + "&offset=" + offset, "GET", null, session), data -> {
            JSONArray items = data.getJSONArray("items");
            if (items.length() > 20 || !data.has("next_offset")) throw new IOException();
            boolean more = !data.isNull("next_offset");
            if (more && (items.length() != 20 || offset >= 10_000 ||
                    !Integer.valueOf(offset + 20).equals(data.get("next_offset")))) throw new IOException();
            List<Event> rows = new ArrayList<>();
            HashSet<String> seen = new HashSet<>();
            for (int i = 0; i < items.length(); i++) {
                Event event = new Event(items.getJSONObject(i), filter);
                if (!seen.add(event.post + ":" + (event.comment == null ? event.kind : event.comment)))
                    throw new IOException();
                rows.add(event);
            }
            render(filter, offset, rows, more, search);
        });
    }

    private static String folded(String value) {
        return Normalizer.normalize(value, Normalizer.Form.NFD).replaceAll("\\p{M}+", "")
            .toLowerCase(Locale.ROOT).replace('ς', 'σ');
    }

    private Runnable backToPage(Filter filter, int offset, String search) {
        return () -> load(filter, offset, search);
    }

    private void render(Filter filter, int offset, List<Event> rows, boolean more, String search) {
        page.page("Δραστηριότητα", null);
        page.paragraph("Τελευταίες 30 ημέρες");
        LinearLayout row = null;
        for (Filter tab : Filter.values()) {
            if (tab.ordinal() % 2 == 0) {
                row = new LinearLayout(page);
                page.fields.addView(row);
            }
            Button button = page.action(tab.title, () -> load(tab, 0));
            button.setSelected(tab == filter);
            button.setTextColor(tab == filter ? CommunityActivity.GOLD : CommunityActivity.WHITE);
            row.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
        }
        EditText field = page.input("Αναζήτηση στη σελίδα", search, 80);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.setImeOptions(EditorInfo.IME_ACTION_DONE | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        page.button("Ανανέωση", () -> load(filter, offset, field.getText().toString()));
        Button reset = page.action("Καθαρισμός αναζήτησης", () -> field.setText(""));
        page.fields.addView(reset);
        TextView summary = page.label("", 15, CommunityActivity.GOLD);
        summary.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        page.fields.addView(summary);
        List<String> indexed = new ArrayList<>();
        List<List<View>> groups = new ArrayList<>();
        for (Event event : rows) {
            indexed.add(folded(event.label + " " + event.excerpt));
            int first = page.fields.getChildCount();
            page.fields.addView(page.label(event.date, 14, CommunityActivity.GOLD));
            page.paragraph(event.label);
            if (!event.excerpt.isEmpty()) page.paragraph(event.excerpt);
            page.button(event.comment == null ? "Άνοιγμα ανάρτησης" : "Άνοιγμα συζήτησης",
                () -> focus(event, backToPage(filter, offset, field.getText().toString())));
            List<View> group = new ArrayList<>();
            for (int i = first; i < page.fields.getChildCount(); i++) group.add(page.fields.getChildAt(i));
            groups.add(group);
        }
        TextWatcher watcher = new TextWatcher() {
            public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            public void onTextChanged(CharSequence value, int start, int before, int count) {}
            public void afterTextChanged(Editable value) {
                String term = folded(value.toString().trim());
                reset.setVisibility(value.length() == 0 ? View.GONE : View.VISIBLE);
                int shown = 0;
                for (int i = 0; i < indexed.size(); i++) {
                    boolean match = indexed.get(i).contains(term);
                    if (match) shown++;
                    for (View part : groups.get(i)) part.setVisibility(match ? View.VISIBLE : View.GONE);
                }
                String status = "Σελίδα " + (offset / 20 + 1) + " · " + shown + " από " + indexed.size();
                if (indexed.isEmpty()) status += "\nΔεν υπάρχουν άλλες ενημερώσεις σε αυτή την προβολή.";
                else if (shown == 0) status += "\nΔεν βρέθηκαν αποτελέσματα σε αυτή τη σελίδα.";
                summary.setText(status);
            }
        };
        field.addTextChangedListener(watcher);
        watcher.afterTextChanged(field.getText());
        if (offset > 0) page.button("Νεότερες ενημερώσεις", () -> load(filter, offset - 20, field.getText().toString()));
        if (more) page.button("Παλαιότερες ενημερώσεις", () -> load(filter, offset + 20, field.getText().toString()));
    }

    private void focus(Event event, Runnable back) {
        String title = event.comment == null ? "Ανάρτηση" : "Συζήτηση";
        page.page(title, back);
        page.button("Νέα προσπάθεια", () -> focus(event, back));
        request(() -> new Detail(event), detail -> {
            page.page(title, back);
            // Plain text only. Never render HTML, resolve a link or fetch member media here.
            page.fields.addView(page.label(detail.author, 16, CommunityActivity.GOLD));
            page.paragraph(detail.text.isEmpty() ? "Ανάρτηση χωρίς κείμενο" : detail.text);
            for (PostComments.Comment comment : detail.thread) {
                page.fields.addView(page.label(comment.author + " · " + comment.date, 14, CommunityActivity.GOLD));
                page.paragraph(comment.body);
            }
            if (detail.canReply) new Reply(event, detail.thread.get(0).id, back).compose();
            else if (event.comment != null) page.paragraph("Οι απαντήσεις δεν είναι διαθέσιμες αυτή τη στιγμή.");
        });
    }

    private final class Detail {
        final String author, text;
        final List<PostComments.Comment> thread = new ArrayList<>();
        final boolean canReply;

        Detail(Event event) throws Exception {
            JSONObject post = ClubApi.json(ClubApi.SOCIAL + "/posts/" + event.post, "GET", null, session);
            if (!event.post.equals(PostComments.uuid(post.get("id"))) ||
                    !Integer.valueOf(event.revision).equals(post.get("revision")) ||
                    !Boolean.FALSE.equals(post.opt("is_story")) || !"published".equals(post.opt("state")) ||
                    !(post.opt("own") instanceof Boolean own) ||
                    ("repost".equals(event.kind) && !own) || ("mention".equals(event.kind) && own) ||
                    !("public".equals(post.opt("audience")) || "friends".equals(post.opt("audience")) ||
                            "followers".equals(post.opt("audience")))) throw new ClubApi.Denied();
            author = text(post.getJSONObject("author"), "display_name", 100);
            text = text(post, "body", 2000);
            if (event.comment == null) { canReply = false; return; }
            checkSession();
            JSONObject data = ClubApi.json(PATH + "/thread?postId=" + event.post + "&revision=" + event.revision +
                    "&commentId=" + event.comment, "GET", null, session);
            JSONArray items = data.getJSONArray("items");
            if (items.length() < 1 || items.length() > 2 || !data.has("next_offset") || !data.isNull("next_offset"))
                throw new ClubApi.Denied();
            for (int i = 0; i < items.length(); i++) {
                JSONObject raw = items.getJSONObject(i);
                PostComments.Comment comment = new PostComments.Comment(raw, event.post);
                if (raw.isNull("post_id") || !comment.approved ||
                        (i == 0 ? comment.parent != null : !thread.get(0).id.equals(comment.parent)))
                    throw new ClubApi.Denied();
                thread.add(comment);
            }
            PostComments.Comment target = thread.get(thread.size() - 1);
            if (!event.comment.equals(target.id) || target.own) throw new ClubApi.Denied();
            checkSession();
            canReply = Boolean.TRUE.equals(ClubApi.settings().opt("posts"));
        }
    }

    private enum Receipt { APPROVED, PENDING, UNCONFIRMED, LIMITED }

    private final class Reply {
        final Event event;
        final UUID root;
        final Runnable back;

        Reply(Event event, UUID root, Runnable back) {
            this.event = event;
            this.root = root;
            this.back = back;
        }

        void compose() {
            EditText editor = page.input("Απάντηση στη συζήτηση", "", 1000);
            editor.setImeOptions(editor.getImeOptions() | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
            page.paragraph("Έως 1.000 χαρακτήρες. Η απάντηση περνά από έλεγχο.");
            page.button("Στείλε απάντηση", () -> {
                if (!editor.isAttachedToWindow()) return;
                String body = editor.getText().toString().trim();
                if (body.isEmpty() || body.length() > 1000) { page.message("Γράψε έως 1.000 χαρακτήρες."); return; }
                send(body, UUID.randomUUID(), false);
            });
        }

        private void send(String body, UUID replyId, boolean retry) {
            request(() -> submit(body, replyId, retry), result -> {
                if (result == Receipt.UNCONFIRMED || result == Receipt.LIMITED) {
                    // Replace the editor outright. Only this immutable attempt can be retried.
                    Runnable cancel = () -> page.confirm("Η απάντηση ίσως έχει ήδη σταλεί. Η ακύρωση δεν την αποσύρει. " +
                            "Θέλεις να σταματήσεις την προσπάθεια και να ανανεώσεις τη συζήτηση;", () -> focus(event, back));
                    page.page("Απάντηση", cancel);
                    page.message("Η αποστολή δεν επιβεβαιώθηκε.");
                    if (result == Receipt.LIMITED) page.paragraph("Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.");
                    page.paragraph("Η απάντηση μπορεί να έχει σταλεί, ακόμη κι αν δεν εμφανίζεται εδώ.");
                    page.paragraph(body);
                    page.button("Επανάληψη της ίδιας απάντησης", () -> send(body, replyId, true));
                    page.button("Ακύρωση προσπάθειας", cancel);
                    return;
                }
                page.page("Απάντηση", back);
                page.paragraph(result == Receipt.APPROVED ? "Η απάντηση δημοσιεύτηκε." : "Η απάντηση στάλθηκε για έλεγχο.");
                page.button("Άνοιγμα συζήτησης", () -> focus(event, back));
            });
        }

        private Receipt submit(String body, UUID replyId, boolean retry) throws Exception {
            // A rejected retry or failed refresh cannot disprove the first write.
            boolean mayHaveSent = retry;
            JSONObject receipt;
            try {
                if (retry) {
                    Detail current = new Detail(event);
                    if (!current.canReply || !root.equals(current.thread.get(0).id)) throw new ClubApi.Denied();
                } else if (!Boolean.TRUE.equals(ClubApi.settings().opt("posts"))) throw new ClubApi.Denied();
                JSONObject input = new JSONObject().put("post_id", event.post.toString())
                        .put("expected_revision", event.revision).put("body", body);
                checkSession();
                mayHaveSent = true;
                receipt = ClubApi.json(PATH + "/thread/" + event.comment + "/replies/" + replyId,
                        "PUT", input, session);
            } catch (ClubApi.SessionExpired | ClubApi.Changed | ClubApi.Denied terminal) {
                throw terminal;
            } catch (ClubApi.Limited | ClubApi.InputError rejected) {
                if (!retry) throw rejected;
                return rejected instanceof ClubApi.Limited ? Receipt.LIMITED : Receipt.UNCONFIRMED;
            } catch (Exception unavailable) {
                if (!mayHaveSent) throw unavailable;
                return Receipt.UNCONFIRMED;
            }
            // A malformed success payload is not evidence that the server rejected the write.
            try {
                PostComments.Comment saved = new PostComments.Comment(receipt, event.post);
                if (!saved.own || !saved.id.equals(replyId) || !root.equals(saved.parent) || !body.equals(saved.body))
                    return Receipt.UNCONFIRMED;
                return saved.approved ? Receipt.APPROVED : Receipt.PENDING;
            } catch (Exception invalidReceipt) {
                return Receipt.UNCONFIRMED;
            }
        }
    }
}
