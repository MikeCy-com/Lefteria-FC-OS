package cy.lefteria.footvers;

import android.graphics.drawable.GradientDrawable;
import android.os.SystemClock;
import android.text.Editable;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.TextView;
import org.json.JSONArray;
import org.json.JSONObject;

import java.time.Duration;
import java.time.OffsetDateTime;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.DiscoveryPolicy.ContactQuery;

/** Server-issued contacts, expiring references and explicit private sends. */
final class Conversations {
    private final CommunityActivity page;
    UUID post;
    Runnable backToPost;
    int revision;
    private String threadDraft = "", referenceDraft = "";
    private String recipientHandle;
    private ContactQuery selection;
    private final DiscoveryPolicy.Delivery textDelivery = new DiscoveryPolicy.Delivery();
    private final DiscoveryPolicy.Delivery referenceDelivery = new DiscoveryPolicy.Delivery();
    private Runnable backToMember;
    Conversations(CommunityActivity page) { this.page = page; }

    private void sendReference(int origin, String path, UUID member, int version, String body,
                               long deadline, Runnable complete) {
        if (!page.live(origin)) return;
        DiscoveryPolicy.Attempt sent = referenceDelivery.reference(member, body, path, version);
        UUID client = sent.id;
        page.run(() -> {
            if (post != null) verifyRecipient(member, origin);
            else ClubApi.require("messages");
            JSONObject data = new JSONObject().put("client_id", client.toString())
                    .put("expected_revision", version).put("body", body);
            if (!page.live(origin) || deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Denied();
            return referenceDelivery.dispatch(sent, () -> ClubApi.json(ClubApi.SOCIAL + path, "POST", data, page.token));
        }, reply -> {
            if (!page.live(origin)) { page.finish(); return; }
            DiscoveryPolicy.sequence(reply.get("number"), 0, 0);
            if (!referenceDelivery.owns(sent) || !member.toString().equals(reply.opt("member_id"))
                    || !client.toString().equals(reply.opt("client_id")))
                throw new ClubApi.Changed();
            referenceDelivery.clear();
            referenceDraft = "";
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
                if (Boolean.TRUE.equals(row.opt("can_message")) && Boolean.TRUE.equals(page.settings.opt("messages"))) {
                    String handle = row.getString("handle");
                    page.button("Μήνυμα", () -> new Conversations(page).contact(member, handle, reload));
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

    private static final class Contact {
        final UUID id;
        final String label, handle, preview;

        Contact(JSONObject row) throws Exception {
            id = PostComments.uuid(row.get("member_id"));
            if (!(row.get("name") instanceof String name) || name.trim().isEmpty()
                    || !(row.get("handle") instanceof String alias) || alias.trim().isEmpty() || alias.length() > 60)
                throw new ClubApi.Changed();
            handle = alias;
            label = name + " · @" + handle;
            if (!row.isNull("last_message_at") && row.opt("outgoing") instanceof Boolean outgoing) {
                String kind = switch (row.optString("last_kind", "")) {
                    case "story" -> "Απάντηση σε ιστορία";
                    case "post" -> "Κοινοποίηση";
                    default -> "Μήνυμα";
                };
                preview = "\n" + (outgoing ? "Εσύ · " : "") + kind + " · "
                        + PostComments.DATE.format(OffsetDateTime.parse(row.getString("last_message_at")));
            } else preview = "";
        }
    }

    private static final class Contacts {
        final List<Contact> items = new ArrayList<>();
        final HashMap<UUID, String> handles = new HashMap<>();
        final boolean more;
        Contacts(JSONObject reply, ContactQuery applied) throws Exception {
            if (!Boolean.TRUE.equals(reply.opt("enabled"))) throw new ClubApi.Denied();
            JSONArray rows = reply.getJSONArray("items");
            if (rows.length() > 20) throw new ClubApi.Changed();
            List<UUID> members = new ArrayList<>();
            for (int i = 0; i < rows.length(); i++) {
                Contact contact = new Contact(rows.getJSONObject(i));
                members.add(contact.id);
                handles.put(contact.id, contact.handle);
                items.add(contact);
            }
            more = !reply.isNull("next_offset");
            if (!applied.accepts(members, more ? reply.get("next_offset") : null)) throw new ClubApi.Changed();
        }

        Contact require(UUID member, String handle) throws ClubApi.Denied {
            for (Contact contact : items)
                if (contact.id.equals(member) && contact.handle.equals(handle)) return contact;
            throw new ClubApi.Denied();
        }
    }

    private Contacts eligible(ContactQuery query) throws Exception {
        ClubApi.require("messages");
        return readContacts(query);
    }

    private Contacts readContacts(ContactQuery query) throws Exception {
        if (!page.sameAccount()) throw new ClubApi.Denied();
        JSONObject reply = ClubApi.json(ClubApi.SOCIAL + "/share-friends?offset=" + query.offset + "&query="
                + android.net.Uri.encode(query.text), "GET", null, page.token);
        return new Contacts(reply, query);
    }

    private void verifyRecipient(UUID member, int origin) throws Exception {
        if (!page.live(origin)) throw new ClubApi.Denied();
        String handle = recipientHandle;
        ContactQuery applied = selection;
        ClubApi.require("messages");
        if (!page.live(origin)) throw new ClubApi.Denied();
        Contacts first = readContacts(new ContactQuery(handle, 0));
        if (!page.live(origin)) throw new ClubApi.Denied();
        switch (DiscoveryPolicy.recipientCheck(first.handles, first.more, member, handle, applied)) {
            case VERIFIED -> { return; }
            case DENIED -> throw new ClubApi.Denied();
            case CHECK_SELECTION -> readContacts(applied).require(member, handle);
        }
        if (!page.live(origin)) throw new ClubApi.Denied();
    }

    // A profile link is only a search hint. Only an enabled picker row can open a conversation.
    void contact(UUID member, String handle, Runnable back) {
        ProfilePages screen = new ProfilePages(page);
        screen.begin("Μηνύματα", back, () -> contact(member, handle, back));
        screen.request(() -> eligible(new ContactQuery(handle, 0)).require(member, handle),
                friend -> select(friend, null, back));
    }

    private void select(Contact friend, ContactQuery applied, Runnable back) {
        backToMember = back;
        selection = applied;
        recipientHandle = friend.handle;
        if (post == null) thread(friend.id, friend.label, 0);
        else share(friend.id, friend.label);
    }

    void friends(int offset) { friends(new ContactQuery("", offset)); }

    private void friends(ContactQuery applied) {
        ProfilePages screen = new ProfilePages(page);
        Runnable reload = () -> friends(applied);
        screen.begin(post == null ? "Μηνύματα" : "Αποστολή σε φίλο", backToPost, reload);
        int origin = page.screenId();
        EditText search = page.input("Όνομα ή όνομα χρήστη", applied.text, 60);
        search.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        search.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
                | android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH);
        Button submit = screen.primary(page.fields, "Αναζήτηση", () -> {
            if (page.live(origin)) friends(new ContactQuery(search.getText().toString(), 0));
        });
        search.setOnEditorActionListener((v, action, event) ->
                action == android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH && submit.performClick());
        Button reset = page.action("Όλοι οι φίλοι", () -> { if (page.live(origin)) friends(0); });
        page.fields.addView(reset);
        Button undo = page.action("Επιστροφή στα αποτελέσματα", () -> {
            search.setText(applied.text);
            search.setSelection(applied.text.length());
        });
        page.fields.addView(undo);
        TextView hint = page.label("", 14, CommunityActivity.GOLD);
        hint.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        page.fields.addView(hint);
        LinearLayout results = page.column();
        page.fields.addView(results, -1, -2);
        Runnable edited = () -> {
            String text = search.getText().toString();
            boolean current = applied.matches(text);
            undo.setVisibility(current ? View.GONE : View.VISIBLE);
            reset.setVisibility(applied.text.isEmpty() && text.isEmpty() && applied.offset == 0 ? View.GONE : View.VISIBLE);
            results.setVisibility(current ? View.VISIBLE : View.GONE);
            hint.setText(current ? "Απαιτείται αμοιβαία ακολούθηση και συναίνεση για μηνύματα."
                    : "Πάτησε «Αναζήτηση» για τα νέα αποτελέσματα.");
        };
        search.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void afterTextChanged(Editable value) { edited.run(); }
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) {}
        });
        edited.run();
        screen.request(() -> eligible(applied), contacts -> {
            String scope = applied.text.isEmpty() ? "Όλοι οι φίλοι" : "«" + applied.text + "»";
            screen.heading(results, scope + " · Σελίδα " + applied.number(), CommunityActivity.WHITE);
            java.util.function.BooleanSupplier valid = () -> page.live(origin) && results.isShown()
                    && applied.matches(search.getText().toString());
            results.addView(page.action("Ανανέωση", () -> { if (valid.getAsBoolean()) reload.run(); }));
            if (applied.previous() != null)
                results.addView(page.action("Προηγούμενη σελίδα", () -> {
                    if (valid.getAsBoolean()) friends(applied.previous());
                }));
            if (contacts.items.isEmpty()) results.addView(page.label("Δεν βρέθηκαν διαθέσιμοι φίλοι.",
                    16, CommunityActivity.WHITE));
            for (Contact friend : contacts.items) {
                Button row = page.action(friend.label + (post == null ? friend.preview : ""), () -> {
                    if (valid.getAsBoolean()) select(friend, applied, reload);
                });
                row.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
                results.addView(row, -1, -2);
            }
            if (contacts.more)
                results.addView(page.action("Επόμενη σελίδα", () -> {
                    if (valid.getAsBoolean()) friends(applied.next());
                }));
        });
    }

    private Runnable guardDraft(boolean reference, Runnable parent) {
        DiscoveryPolicy.Delivery delivery = reference ? referenceDelivery : textDelivery;
        return () -> page.leaveMessage(DiscoveryPolicy.exit(reference ? referenceDraft : threadDraft,
                delivery.uncertain()), () -> {
            delivery.clear();
            if (reference) referenceDraft = ""; else threadDraft = "";
            parent.run();
        });
    }

    private void guideMessage(EditText field, Button send, boolean optional, boolean reference) {
        field.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        field.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.setMaxLines(5);
        // Reject a long paste as a whole instead of silently sending a truncated draft.
        field.setFilters(new android.text.InputFilter[]{(source,start,end,dest,from,to) -> {
            if (dest.length() - (to - from) + end - start <= DiscoveryPolicy.MESSAGE_LIMIT) return null;
            field.setError("Το κείμενο ξεπερνά το όριο. Δοκίμασε μικρότερο κείμενο.");
            return dest.subSequence(from,to);
        }});
        TextView budget = page.label("", 14, CommunityActivity.GOLD);
        page.fields.addView(budget, page.fields.indexOfChild(field) + 1);
        Runnable update = () -> {
            String draft = field.getText().toString();
            if (reference) referenceDraft = draft; else threadDraft = draft;
            boolean ready = DiscoveryPolicy.messageReady(draft, optional);
            send.setEnabled(ready);
            send.setAlpha(ready ? 1f : .55f);
            String prefix = !ready ? "Γράψε ένα μήνυμα · " : "";
            budget.setText(prefix + draft.length() + " / " + DiscoveryPolicy.MESSAGE_LIMIT);
        };
        field.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void afterTextChanged(Editable value) { update.run(); }
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) {}
        });
        update.run();
    }

    private void share(UUID member, String label) {
        ProfilePages screen = new ProfilePages(page);
        screen.begin("Αποστολή σε φίλο", guardDraft(true, backToMember), () -> share(member, label));
        screen.request(() -> ClubApi.current(post.toString(), revision, page.token), source -> {
            if (!source.shareable) throw new ClubApi.Denied();
            page.paragraph(label);
            page.paragraph(source.headline);
            page.paragraph(source.body);
            EditText note = page.input("Σχόλιο (προαιρετικό)", referenceDraft, DiscoveryPolicy.MESSAGE_LIMIT);
            if (referenceDelivery.uncertain()) {
                note.setEnabled(false);
                page.paragraph("Η αποστολή δεν επιβεβαιώθηκε. Νέα προσπάθεια με το ίδιο μήνυμα.");
            }
            int origin = page.screenId();
            String path = "/posts/" + post + "/messages/" + member;
            Button send = page.action((referenceDelivery.uncertain() ? "Νέα προσπάθεια · " : "Αποστολή στον χρήστη ") + label, () ->
                sendReference(origin, path, member, revision, note.getText().toString().trim(), Long.MAX_VALUE, () -> {
                    page.page("Αποστολή σε φίλο", backToMember);
                    page.paragraph("Το μήνυμα στάλθηκε στον χρήστη " + label + ".");
                }));
            page.fields.addView(send);
            guideMessage(note, send, true, true);
        });
    }
    private static final class Note {
        final long number;
        final String text, date, kind;
        final boolean outgoing, available;

        Note(JSONObject row, long previous, long before) throws Exception {
            number = DiscoveryPolicy.sequence(row.get("number"), previous, before);
            if (!(row.get("outgoing") instanceof Boolean sent) || !(row.get("body") instanceof String body)
                    || !row.has("attachment")) throw new ClubApi.Changed();
            text = body;
            outgoing = sent;
            date = PostComments.DATE.format(OffsetDateTime.parse(row.getString("created_at")));
            JSONObject attachment = row.isNull("attachment") ? null : row.getJSONObject("attachment");
            kind = attachment == null ? null : attachment.getString("kind");
            available = attachment != null && Boolean.TRUE.equals(attachment.opt("available"))
                    && ("post".equals(kind) || "story".equals(kind));
        }
    }

    private static final class History {
        final List<Note> notes = new ArrayList<>();
        long latest, older;

        History(JSONObject data, long before) throws Exception {
            JSONArray rows = data.getJSONArray("items");
            if (rows.length() > 30) throw new ClubApi.Changed();
            for (int i = 0; i < rows.length(); i++) {
                Note note = new Note(rows.getJSONObject(i), latest, before);
                notes.add(note);
                latest = note.number;
            }
            if (!data.isNull("next_before")) {
                older = DiscoveryPolicy.sequence(data.get("next_before"), 0, before);
                if (notes.size() != 30 || older != notes.get(0).number) throw new ClubApi.Changed();
            }
        }

        boolean confirms(DiscoveryPolicy.Attempt sent) {
            for (Note note : notes) {
                if (DiscoveryPolicy.sent(sent.watermark, note.number, note.outgoing, note.kind != null,
                        note.text, sent.body)) return true;
            }
            return false;
        }
    }

    private void thread(UUID member, String label, long before) {
        Runnable parent = guardDraft(false, backToMember);
        ProfilePages screen = new ProfilePages(page);
        screen.begin("Συνομιλία", parent, () -> thread(member, label, 0));
        String endpoint = ClubApi.NETWORK + "/members/" + member + "/messages";
        screen.request(() -> {
            ClubApi.require("messages");
            JSONObject data = ClubApi.json(endpoint + (before > 0 ? "?before=" + before : ""), "GET", null, page.token);
            return new History(data, before);
        }, result -> history(member, label, endpoint, result, before, parent));
    }

    private void history(UUID member, String label, String path, History data, long before,
                         Runnable parent) {
        ProfilePages screen = new ProfilePages(page);
        screen.begin("Συνομιλία", parent, () -> thread(member, label, 0));
        screen.heading(page.fields, label, CommunityActivity.WHITE);
        EditText search = page.input("Αναζήτηση σε αυτή τη σελίδα", "", 80);
        search.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        search.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING |
                android.view.inputmethod.EditorInfo.IME_ACTION_SEARCH);
        Button clearSearch = page.action("Καθαρισμός αναζήτησης", () -> search.setText(""));
        clearSearch.setVisibility(View.GONE);
        page.fields.addView(clearSearch);
        TextView matches = page.label("", 14, CommunityActivity.GOLD);
        matches.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        matches.setVisibility(View.GONE);
        page.fields.addView(matches);
        LinearLayout messages = new LinearLayout(page);
        messages.setOrientation(LinearLayout.VERTICAL);
        page.fields.addView(messages, -1, -2);
        if (data.notes.isEmpty()) page.paragraph("Ξεκίνα τη συνομιλία.");
        EditText composer = page.input("Ιδιωτικό μήνυμα", threadDraft, DiscoveryPolicy.MESSAGE_LIMIT);
        composer.setMaxLines(5);
        composer.setSelection(threadDraft.length());
        composer.setImeOptions(android.view.inputmethod.EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING);
        Runnable latest = () -> thread(member, label, 0);
        if (data.older > 0) {
            page.fields.addView(page.action("Παλαιότερα μηνύματα",
                    () -> thread(member, label, data.older)), page.fields.indexOfChild(messages));
        }
        for (Note note : data.notes) bubble(messages, note, member, label, latest);
        search.addTextChangedListener(new TextWatcher() {
            @Override public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            @Override public void afterTextChanged(Editable value) {}
            @Override public void onTextChanged(CharSequence value, int start, int before, int count) {
                String query = value.toString().trim();
                clearSearch.setVisibility(value.length() == 0 ? View.GONE : View.VISIBLE);
                int found = 0;
                for (int i = 0; i < data.notes.size(); i++) {
                    boolean show = DiscoveryPolicy.messageMatches(data.notes.get(i).text, query);
                    messages.getChildAt(i).setVisibility(show ? View.VISIBLE : View.GONE);
                    if (show) found++;
                }
                matches.setText(found == 0 ? "Κανένα αποτέλεσμα σε αυτή τη σελίδα." : "Αποτελέσματα · " + found + " από " + data.notes.size());
                matches.setVisibility(query.isEmpty() ? View.GONE : View.VISIBLE);
            }
        });
        if (before == 0) {
            int origin = page.screenId();
            if (textDelivery.uncertain()) {
                composer.setEnabled(false);
                page.paragraph("Η αποστολή δεν επιβεβαιώθηκε. Έλεγξε τα νεότερα μηνύματα πριν δοκιμάσεις ξανά.");
            }
            Button send = screen.primary(page.fields, textDelivery.uncertain() ? "Νέα προσπάθεια" : "Αποστολή", () -> {
                if (!page.live(origin)) return;
                String text = composer.getText().toString().trim();
                if (text.isEmpty()) { composer.setError("Γράψε ένα μήνυμα."); return; }
                DiscoveryPolicy.Attempt sent = textDelivery.prepare(member, text, data.latest);
                screen.request(() -> {
                    verifyRecipient(member, origin);
                    JSONObject payload = new JSONObject().put("client_id", sent.id.toString()).put("body", text);
                    if (!page.live(origin)) throw new ClubApi.Denied();
                    JSONObject response = textDelivery.dispatch(sent, () -> ClubApi.json(path, "POST", payload, page.token));
                    return new History(response, 0);
                }, result -> {
                    if (!textDelivery.owns(sent) || !result.confirms(sent)) throw new ClubApi.Changed();
                    textDelivery.clear();
                    threadDraft = "";
                    history(member, label, path, result, 0, parent);
                    page.message("Το μήνυμα στάλθηκε.");
                });
            });
            guideMessage(composer, send, false, false);
        } else composer.setEnabled(false);
        page.button(before == 0 ? "Ανανέωση" : "Νεότερα μηνύματα", latest);
        if (before == 0) page.scroll.post(() -> {
            if (messages.isAttachedToWindow()) page.scroll.fullScroll(View.FOCUS_DOWN);
        });
    }

    private void bubble(LinearLayout messages, Note note, UUID member, String label, Runnable latest) {
        LinearLayout bubble = page.column();
        GradientDrawable background = new GradientDrawable();
        background.setColor(note.outgoing ? 0xff402f10 : 0xff202024);
        background.setCornerRadius(page.dp(18));
        bubble.setBackground(background);
        TextView header = page.label((note.outgoing ? "Εσύ" : label) + " · " + note.date, 13,
                note.outgoing ? CommunityActivity.GOLD : 0xffc7c7ce);
        bubble.addView(header);
        if (note.kind != null) {
            boolean story = "story".equals(note.kind);
            if (note.available) bubble.addView(page.action(story ? "Ιστορία" : "Ανάρτηση", () ->
                    open("/messages/" + note.number + "/source?memberId=" + member, story, null, latest)));
            else bubble.addView(page.label("Μη διαθέσιμο συνημμένο", 14, 0xffc7c7ce));
        }
        if (!note.text.isEmpty()) bubble.addView(page.label(note.text, 16, CommunityActivity.WHITE));
        LinearLayout.LayoutParams space = new LinearLayout.LayoutParams(-2, -2);
        space.topMargin = page.dp(8);
        space.gravity = note.outgoing ? Gravity.END : Gravity.START;
        if (note.outgoing) space.setMarginStart(page.dp(34));
        else space.setMarginEnd(page.dp(34));
        messages.addView(bubble, space);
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
        Runnable parent = story ? guardDraft(true, back) : back;
        ProfilePages screen = new ProfilePages(page);
        screen.begin(story ? "Ιστορία" : "Ανάρτηση", parent, () -> open(path, story, original, back));
        long start = SystemClock.elapsedRealtime();
        screen.request(() -> {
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
                if (!page.sameAccount() || deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Denied();
                page.timer.postDelayed(() -> {
                    page.page("Ιστορία", parent);
                    page.paragraph("Η ιστορία έληξε.");
                }, deadline - SystemClock.elapsedRealtime());
                page.paragraph(author.getString("display_name"));
                page.media(row);
                page.paragraph(row.getString("body"));
                if (page.settings.getBoolean("messages") && source.getBoolean("can_reply") && !row.getBoolean("own")) {
                    UUID member = UUID.fromString(author.getString("member_id"));
                    EditText answer = page.input("Ιδιωτική απάντηση", referenceDraft, DiscoveryPolicy.MESSAGE_LIMIT);
                    answer.setEnabled(!referenceDelivery.uncertain());
                    int origin = page.screenId();
                    String route = "/stories/" + id + "/replies";
                    if (referenceDelivery.uncertain()) page.message("Η αποστολή δεν επιβεβαιώθηκε. Νέα προσπάθεια με την ίδια απάντηση.");
                    Button send = page.action("Αποστολή", () -> {
                        String body = answer.getText().toString().trim();
                        if (body.isEmpty()) { answer.setError("Γράψε μια απάντηση."); return; }
                        sendReference(origin, route, member, version, body, deadline, () -> {
                            answer.setEnabled(true);
                            answer.setText(""); page.message("Η ιδιωτική απάντηση στάλθηκε.");
                        });
                    });
                    page.fields.addView(send);
                    guideMessage(answer, send, false, true);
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
