package cy.lefteria.footvers;

import android.os.SystemClock;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import org.json.JSONArray;
import org.json.JSONObject;

import java.time.Duration;
import java.time.OffsetDateTime;
import java.util.UUID;

/** Server-issued contacts, expiring references and explicit private sends. */
final class Conversations {
    private final CommunityActivity page;
    UUID post;
    Runnable backToPost;
    int revision;
    private String previous, filter = "";
    private UUID attempt;
    Conversations(CommunityActivity page) { this.page = page; }

    private UUID identify(String fingerprint) {
        if (!fingerprint.equals(previous)) {
            previous = fingerprint;
            attempt = UUID.randomUUID();
        }
        return attempt;
    }

    private void sendReference(String path, String key, UUID member, int version, String body,
                               long deadline, Runnable complete) {
        UUID client = identify(key + "|" + member + "|" + version + "|" + body);
        page.run(() -> {
            ClubApi.require("messages");
            if (deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Denied();
            JSONObject data = new JSONObject().put("client_id", client.toString())
                    .put("expected_revision", version).put("body", body);
            return ClubApi.json(ClubApi.SOCIAL + path, "POST", data, page.token);
        }, reply -> {
            if (reply.getLong("number") < 1 || !member.toString().equals(reply.getString("member_id"))
                    || !client.toString().equals(reply.getString("client_id"))) throw new ClubApi.Changed();
            previous = null;
            complete.run();
        });
    }

    void directory(Runnable profile) {
        page.page("Φίλαθλοι", profile);
        page.button("Αποκλεισμένοι χρήστες", () -> members("blocked", "", 0, profile));
        page.run(() -> ClubApi.json(ClubApi.NETWORK + "/preferences", "GET", null, page.token), data -> {
            if (!data.getBoolean("listed")) {
                page.paragraph("Χρειάζεται εγκεκριμένο προφίλ για να εμφανιστούν οι άλλοι φίλαθλοι.");
                return;
            }
            page.button("Βρες φιλάθλους", () -> members("discover", "", 0, profile));
            page.button("Αιτήματα ακολούθησης", () -> members("requests", "", 0, profile));
            page.button("Αιτήματα που έστειλα", () -> members("sent", "", 0, profile));
            page.button("Ακολουθώ", () -> members("following", "", 0, profile));
            page.button("Ακόλουθοι", () -> members("followers", "", 0, profile));
        });
    }

    private void relation(UUID id, String label, String action, String title, Runnable reload) {
        page.button(title, () -> page.confirm(title + " · " + label + ";", () ->
            page.run(() -> ClubApi.json(ClubApi.NETWORK + "/members/" + id + "/relationships",
                    "POST", new JSONObject().put("action", action), page.token), response -> {
                if (!response.getBoolean("updated")) throw new ClubApi.Changed();
                reload.run();
            })));
    }

    private void members(String view, String query, int offset, Runnable profile) {
        page.page("Φίλαθλοι", () -> directory(profile));
        if ("discover".equals(view)) {
            EditText field = page.input("Όνομα ή όνομα χρήστη", query, 64);
            page.button("Αναζήτηση", () -> members(view, field.getText().toString().trim(), 0, profile));
        }
        Runnable reload = () -> members(view, query, offset, profile);
        String url = ClubApi.NETWORK + "/members?view=" + view + "&offset=" + offset
                + "&query=" + android.net.Uri.encode(query);
        page.run(() -> ClubApi.json(url, "GET", null, page.token), data -> {
            JSONArray rows = data.getJSONArray("items");
            if (rows.length() == 0) page.paragraph("Δεν υπάρχουν αποτελέσματα.");
            for (int i = 0; i < rows.length(); i++) {
                JSONObject row = rows.getJSONObject(i);
                UUID member = UUID.fromString(row.getString("member_id"));
                String label = "@" + row.getString("handle");
                page.fields.addView(page.label(label, 18, CommunityActivity.GOLD));
                if ("blocked".equals(view)) {
                    relation(member, label, "unblock", "Άρση αποκλεισμού", reload);
                    continue;
                }
                page.paragraph(row.getString("display_name"));
                if (!row.getString("bio").isEmpty()) page.paragraph(row.getString("bio"));
                page.button("Ποδοσφαιρική κάρτα", () -> new ProfilePages(page).peer(member, label, reload));
                if (row.getBoolean("can_message") && page.settings.getBoolean("messages")) {
                    page.button("Μήνυμα", () -> thread(member, label, 0));
                }
                if ("pending".equals(row.getString("inbound"))) {
                    relation(member, label, "accept", "Αποδοχή", reload);
                    relation(member, label, "decline", "Απόρριψη", reload);
                }
                String status = row.getString("relationship");
                if ("none".equals(status) && row.getBoolean("allows_follows"))
                    relation(member, label, "follow", "Αίτημα ακολούθησης", reload);
                else if ("active".equals(status) || "pending".equals(status))
                    relation(member, label, "unfollow",
                            "active".equals(status) ? "Διακοπή ακολούθησης" : "Ακύρωση αιτήματος", reload);
                relation(member, label, "block", "Αποκλεισμός χρήστη", reload);
            }
            if (offset > 0) page.button("Προηγούμενοι", () -> members(view, query, offset - 20, profile));
            if (offset < 10_000 && data.optInt("next_offset", -1) == offset + 20)
                page.button("Επόμενοι", () -> members(view, query, offset + 20, profile));
        });
    }

    void friends(int offset) {
        page.page(post == null ? "Μηνύματα" : "Αποστολή σε φίλο", backToPost);
        EditText search = page.input("Όνομα ή όνομα χρήστη", filter, 60);
        page.button("Αναζήτηση", () -> {
            filter = search.getText().toString().trim();
            friends(0);
        });
        page.paragraph("Για ιδιωτικά μηνύματα χρειάζεται αμοιβαία ακολούθηση και συναίνεση.");
        String query = android.net.Uri.encode(filter);
        page.run(() -> {
            ClubApi.require("messages");
            return ClubApi.json(ClubApi.SOCIAL + "/share-friends?offset=" + offset + "&query=" + query,
                    "GET", null, page.token);
        }, reply -> {
            if (!reply.getBoolean("enabled")) { page.paragraph("Τα μηνύματα δεν είναι διαθέσιμα."); return; }
            JSONArray items = reply.getJSONArray("items");
            if (items.length() == 0) page.paragraph("Δεν βρέθηκαν διαθέσιμοι φίλοι.");
            for (int i = 0; i < items.length(); i++) {
                JSONObject friend = items.getJSONObject(i);
                UUID member = UUID.fromString(friend.getString("member_id"));
                String label = friend.getString("name") + " · @" + friend.getString("handle");
                page.button(label, () -> {
                    if (post == null) thread(member, label, 0);
                    else share(member, label);
                });
            }
            if (offset > 0) page.button("Προηγούμενοι", () -> friends(offset - 20));
            if (offset < 10_000 && reply.optInt("next_offset", -1) == offset + 20)
                page.button("Επόμενοι", () -> friends(offset + 20));
        });
    }

    private void share(UUID member, String label) {
        page.page("Αποστολή σε φίλο", () -> friends(0));
        page.paragraph(label);
        page.run(() -> ClubApi.json(ClubApi.SOCIAL + "/posts/" + post, "GET", null, page.token), source -> {
            if (!post.toString().equals(source.getString("id")) || source.getInt("revision") != revision
                    || !"published".equals(source.getString("state")) || source.optBoolean("is_story")
                    || !"public".equals(source.getString("audience")) || !source.getJSONObject("signals").getBoolean("can_share"))
                throw new ClubApi.Denied();
            page.paragraph(source.getJSONObject("author").getString("display_name"));
            page.paragraph(source.getString("body"));
            EditText note = page.input("Σχόλιο (προαιρετικό)", "", 1000);
            String path = "/posts/" + post + "/messages/" + member;
            page.button("Αποστολή στον χρήστη " + label, () ->
                sendReference(path, path, member, revision, note.getText().toString().trim(), Long.MAX_VALUE, () -> {
                    page.page("Αποστολή σε φίλο", () -> friends(0));
                    page.paragraph("Το μήνυμα στάλθηκε στον χρήστη " + label + ".");
                }));
        });
    }
    private void thread(UUID member, String label, long before) {
        page.page(label, () -> friends(0));
        String endpoint = ClubApi.NETWORK + "/members/" + member + "/messages";
        page.button("Ανανέωση", () -> thread(member, label, 0));
        page.run(() -> {
            ClubApi.require("messages");
            return ClubApi.json(endpoint + (before > 0 ? "?before=" + before : ""), "GET", null, page.token);
        }, result -> history(member, label, endpoint, result));
    }
    private void history(UUID member, String label, String path, JSONObject data) throws Exception {
        page.page(label, () -> friends(0));
        long before = data.optLong("next_before", 0);
        if (before > 0) page.button("Παλαιότερα μηνύματα", () -> thread(member, label, before));
        JSONArray notes = data.getJSONArray("items");
        if (notes.length() == 0) page.paragraph("Ξεκίνα τη συνομιλία.");
        for (int i = 0; i < notes.length(); i++) {
            JSONObject item = notes.getJSONObject(i);
            String body = item.getString("body");
            long number = item.getLong("number");
            page.fields.addView(page.label(item.getBoolean("outgoing") ? "Εσύ" : label, 14, CommunityActivity.GOLD));
            JSONObject attachment = item.optJSONObject("attachment");
            if (attachment != null) {
                String kind = attachment.getString("kind");
                if (attachment.getBoolean("available") && ("story".equals(kind) || "post".equals(kind)) && number > 0) {
                    page.button("story".equals(kind) ? "Ιστορία" : "Ανάρτηση", () ->
                            open("/messages/" + number + "/source?memberId=" + member,
                                  "story".equals(kind), null, () -> thread(member, label, 0)));
                } else page.paragraph("Μη διαθέσιμο συνημμένο");
            }
            if (!body.isEmpty()) page.paragraph(body);
        }
        EditText draft = page.input("Ιδιωτικό μήνυμα", "", 1000);
        page.button("Αποστολή", () -> {
            String text = draft.getText().toString().trim();
            if (text.isEmpty()) { draft.setError("Γράψε ένα μήνυμα."); return; }
            UUID client = identify("text|" + member + "|" + text);
            page.run(() -> {
                ClubApi.require("messages");
                return ClubApi.json(path, "POST", new JSONObject().put("client_id", client.toString())
                        .put("body", text), page.token);
            }, result -> {
                previous = null;
                history(member, label, path, result);
                page.message("Το μήνυμα στάλθηκε.");
            });
        });
        page.button("Ανανέωση", () -> thread(member, label, 0));
        page.scroll.post(() -> page.scroll.fullScroll(View.FOCUS_DOWN));
    }

    private long end(String server, String expires, long start) {
        long remaining = Duration.between(OffsetDateTime.parse(server), OffsetDateTime.parse(expires)).toMillis();
        return remaining <= 0 || remaining > 86_400_000 ? 0 : start + remaining;
    }
    void stories(int offset) {
        page.page("Ιστορίες", null);
        page.button("Ανανέωση", () -> stories(0));
        long start = SystemClock.elapsedRealtime();
        page.run(() -> {
            ClubApi.require("stories");
            return ClubApi.json(ClubApi.SOCIAL + "/stories?offset=" + offset, "GET", null, page.token);
        }, data -> {
            JSONArray rows = data.getJSONArray("items");
            int active = 0;
            for (int i = 0; i < rows.length(); i++) {
                JSONObject item = rows.getJSONObject(i);
                UUID id = UUID.fromString(item.getString("id"));
                int version = item.getInt("revision");
                long deadline = end(data.getString("server_time"), item.getString("expires_at"), start);
                if (deadline <= SystemClock.elapsedRealtime() || version < 1) continue;
                String name = item.getBoolean("own") ? "Η ιστορία μου" : item.getString("name");
                Button view = page.action(name, () -> open("/stories/" + id + "?revision=" + version,
                        true, item, () -> stories(0)));
                page.fields.addView(view);
                page.timer.postDelayed(() -> page.fields.removeView(view), deadline - SystemClock.elapsedRealtime());
                active++;
            }
            if (active == 0) page.paragraph("Δεν υπάρχουν ενεργές ιστορίες.");
            if (offset > 0) page.button("Προηγούμενες", () -> stories(offset - 20));
            if (offset < 10_000 && data.optInt("next_offset", -1) == offset + 20)
                page.button("Επόμενες", () -> stories(offset + 20));
        });
    }

    private void open(String path, boolean story, JSONObject original, Runnable back) {
        page.page(story ? "Ιστορία" : "Ανάρτηση", back);
        long start = SystemClock.elapsedRealtime();
        page.run(() -> {
            if (story) ClubApi.require("stories");
            if (original == null) ClubApi.require("messages");
            return ClubApi.json(ClubApi.SOCIAL + path, "GET", null, page.token);
        }, source -> {
            JSONObject row = source.getJSONObject("post");
            String id = UUID.fromString(row.getString("id")).toString();
            int version = row.getInt("revision");
            JSONObject author = row.getJSONObject("author");
            if (row.optBoolean("is_story", false) != story || !row.getString("state").equals("published") ||
                    "private".equals(row.getString("audience"))) throw new ClubApi.Denied();
            if (original != null && (!original.getString("id").equals(id) || original.getInt("revision") != version
                    || !original.getString("member_id").equals(author.getString("member_id"))
                    || original.getBoolean("own") != row.getBoolean("own"))) throw new ClubApi.Changed();
            if (story) {
                if (!row.getBoolean("story_active") || !row.getString("story_expires_at").equals(source.getString("expires_at")))
                    throw new ClubApi.Denied();
                long deadline = end(source.getString("server_time"), source.getString("expires_at"), start);
                if (deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Denied();
                page.timer.postDelayed(() -> {
                    page.page("Ιστορία", back);
                    page.paragraph("Η ιστορία έληξε.");
                }, deadline - SystemClock.elapsedRealtime());
                page.paragraph(author.getString("display_name"));
                page.media(row);
                page.paragraph(row.getString("body"));
                if (page.settings.getBoolean("messages") && source.getBoolean("can_reply") && !row.getBoolean("own")) {
                    UUID member = UUID.fromString(author.getString("member_id"));
                    EditText answer = page.input("Ιδιωτική απάντηση", "", 1000);
                    String route = "/stories/" + id + "/replies";
                    page.button("Αποστολή", () -> {
                        String body = answer.getText().toString().trim();
                        if (body.isEmpty()) { answer.setError("Γράψε μια απάντηση."); return; }
                        sendReference(route, route, member, version, body, deadline, () -> {
                            answer.setText(""); page.message("Η ιδιωτική απάντηση στάλθηκε.");
                        });
                    });
                }
            } else {
                if (!"public".equals(row.getString("audience")) || !source.isNull("expires_at")
                        || !row.getJSONObject("signals").getBoolean("can_share") || source.getBoolean("can_reply"))
                    throw new ClubApi.Denied();
                page.paragraph(author.getString("display_name"));
                page.media(row);
                page.paragraph(row.getString("body"));
            }
        });
    }
}
