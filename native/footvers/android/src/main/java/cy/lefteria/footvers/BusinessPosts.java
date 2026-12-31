package cy.lefteria.footvers;

import android.text.TextUtils;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.UUID;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** Links to existing moderated public post revisions, never a business-only publishing shortcut. */
final class BusinessPosts {
    private final CommunityActivity page;
    private final ProfilePages screen;
    private final UUID business;
    private final Runnable parent;
    private final LinkedHashMap<UUID, BusinessSignals> observed = new LinkedHashMap<>();
    private boolean fromPromotion;

    BusinessPosts(CommunityActivity page, UUID business, Runnable parent) {
        this.page = page;
        this.business = business;
        this.parent = parent;
        screen = new ProfilePages(page);
    }

    static int next(JSONObject reply, int offset) throws Exception {
        if (reply.isNull("next_offset")) return -1;
        if (!(reply.get("next_offset") instanceof Integer value)
                || value != offset + 20 || value > 1_000_000_000) throw new IOException();
        return value;
    }

    private static final class Entry {
        final ClubApi.Card card;
        final JSONObject post;
        final UUID id;

        Entry(JSONObject item, boolean owned) throws Exception {
            post = item;
            card = ClubApi.businessPost(item, owned);
            id = PostComments.uuid(item.get("id"));
        }
    }

    private final class Slice {
        final String name;
        final boolean owner, eligible, listed;
        final List<Entry> items = new ArrayList<>();
        final int offset, more;
        final boolean available;

        Slice(int start, boolean picker) throws Exception {
            offset = start;
            available = picker;
            JSONObject request = new JSONObject().put("business_id", business.toString())
                    .put("offset", offset).put("available", available);
            JSONObject result = ClubApi.json(WorldCatalog.PATH + "/page-posts", "POST", request, page.token);
            if (!business.equals(PostComments.uuid(result.get("business_id")))
                    || !(result.get("owned") instanceof Boolean mine)
                    || !(result.get("eligible") instanceof Boolean allowed)
                    || !(result.get("listed") instanceof Boolean published)
                    || !(result.get("name") instanceof String label) || label.trim().isEmpty()) throw new IOException();
            name = label;
            owner = mine;
            eligible = owner && allowed;
            listed = published;
            if (picker && !eligible) throw new ClubApi.Denied();
            more = next(result, offset);
            JSONArray rows = result.getJSONArray("items");
            if (rows.length() > 20) throw new IOException();
            HashSet<UUID> seen = new HashSet<>();
            for (int i = 0; i < rows.length(); i++) {
                Entry entry = new Entry(rows.getJSONObject(i), owner);
                if (!seen.add(entry.id)) throw new IOException();
                items.add(entry);
            }
        }

        Entry find(UUID id, int revision) throws ClubApi.Changed {
            for (Entry entry : items) if (entry.id.equals(id) && entry.card.revision == revision) return entry;
            throw new ClubApi.Changed();
        }

        boolean matches(Slice fresh) {
            if (owner != fresh.owner || eligible != fresh.eligible || listed != fresh.listed
                    || !name.equals(fresh.name) || more != fresh.more || items.size() != fresh.items.size()) return false;
            for (int i = 0; i < items.size(); i++) {
                Entry item = items.get(i), other = fresh.items.get(i);
                if (!item.id.equals(other.id) || item.card.revision != other.card.revision
                        || !java.util.Objects.equals(item.card.videoPath, other.card.videoPath)) return false;
            }
            return true;
        }
    }

    void open(boolean visiting) {
        fromPromotion = visiting;
        browse(0, false, true, "");
    }

    private Slice currentReel(int offset, Entry expected) throws Exception {
        Slice current = new Slice(offset, false);
        Entry checked = current.find(expected.id, expected.card.revision);
        if (expected.card.videoPath == null || !expected.card.videoPath.equals(checked.card.videoPath))
            throw new ClubApi.Changed();
        return current;
    }

    // The reel collection is only an alternate view of approved, already attached
    // public posts. It cannot confer access or create paid impression/click events.
    void reels(int offset) {
        Runnable retry = () -> reels(offset);
        screen.begin("Reels σελίδας", parent, retry);
        screen.request(() -> new Slice(offset, false), slice -> {
            screen.heading(page.fields, slice.name, GOLD);
            int count = 0;
            for (Entry entry : slice.items) {
                if (entry.card.videoPath == null) continue;
                count++;
                LinearLayout panel = screen.panel(WHITE);
                screen.heading(panel, entry.card.headline, WHITE);
                if (!entry.card.body.isEmpty()) {
                    TextView text = page.label(entry.card.body, 16, WHITE);
                    text.setMaxLines(4);
                    text.setEllipsize(TextUtils.TruncateAt.END);
                    panel.addView(text);
                }
                panel.addView(page.action("Αναπαραγωγή Reel", () -> {
                    screen.begin("Reel", retry, retry);
                    screen.request(() -> currentReel(offset, entry), fresh -> {
                        screen.heading(page.fields, fresh.name, GOLD);
                        page.button("Πίσω στα Reels", retry);
                        // The download can outlive a page edit, removal or moderation change.
                        page.movie(entry.card.videoPath, () -> currentReel(offset, entry));
                        monitor(fresh, retry);
                    });
                }));
                panel.addView(page.action("Άνοιγμα ανάρτησης", () ->
                        detail(offset, false, entry.id, entry.card.revision, retry)));
            }
            if (count == 0) page.paragraph("Δεν υπάρχουν έτοιμα βίντεο σε αυτές τις αναρτήσεις.");
            if (offset > 0) page.button("Προηγούμενες αναρτήσεις", () -> reels(offset - 20));
            if (slice.more >= 0) page.button("Επόμενες αναρτήσεις", () -> reels(slice.more));
            page.button("Όλες οι αναρτήσεις", () -> open(false));
            monitor(slice, retry);
        });
    }

    private void browse(int offset, boolean available, boolean visiting, String notice) {
        Runnable reload = () -> browse(offset, available, false, "");
        screen.begin(available ? "Επιλογή ανάρτησης" : "Αναρτήσεις σελίδας",
                available ? () -> open(false) : parent, reload);
        screen.request(() -> new Slice(offset, available), slice -> {
            LinearLayout header = screen.panel(slice.owner ? CommunityActivity.LIME : GOLD);
            screen.heading(header, slice.name, WHITE);
            if (!slice.owner && visiting && offset == 0 && !available) BusinessSignals.visit(header, business, page.token);
            if (available) {
                header.addView(page.label("Διάλεξε εγκεκριμένη δημόσια ανάρτησή σου.", 16, WHITE));
                if (Boolean.TRUE.equals(page.settings.opt("posts"))) {
                    page.primary(header, "Νέα ανάρτηση", R.drawable.feed_compose, () -> page.compose(reload));
                    header.addView(page.label("Κατά την υποβολή επίλεξε «Κοινότητα».", 14, WHITE));
                }
            } else {
                if (slice.owner) {
                    if (slice.eligible) page.primary(header, "Προσθήκη ανάρτησης", R.drawable.feed_add,
                            () -> browse(0, true, false, ""));
                    else header.addView(page.label(WorldOwners.REQUIREMENTS, 15, WHITE));
                    page.pair(header, page.task(AdWallet.LINK, android.R.drawable.ic_menu_agenda,
                                    () -> new AdWallet(page, business, slice.name, reload).open()),
                            page.task("Στατιστικά σελίδας", android.R.drawable.ic_menu_sort_by_size,
                                    () -> new BusinessInsights(page, business, reload).open()));
                }
                if (fromPromotion && slice.listed)
                    header.addView(page.action("Στοιχεία σελίδας", () -> new ProfilePages(page).business(business, reload)));
            }
            if (slice.items.isEmpty()) page.paragraph(available ? "Δεν υπάρχουν άλλες διαθέσιμες αναρτήσεις."
                    : "Δεν υπάρχουν αναρτήσεις σε αυτή τη σελίδα.");
            if (offset > 0) page.button("Προηγούμενες", () -> browse(offset - 20, available, false, ""));
            for (Entry entry : slice.items) row(slice, entry, reload);
            if (slice.more >= 0) page.button("Επόμενες", () -> browse(slice.more, available, false, ""));
            page.button("Ανανέωση", reload);
            page.message(notice);
            monitor(slice, reload);
        });
    }

    private void monitor(Slice slice, Runnable reload) {
        page.whenIdle(25_000L, () -> screen.request(() -> new Slice(slice.offset, slice.available), latest -> {
            if (!slice.matches(latest)) reload.run();
            else monitor(latest, reload);
        }));
    }

    private void row(Slice slice, Entry entry, Runnable reload) {
        ClubApi.Card card = entry.card;
        LinearLayout panel = screen.panel(WHITE);
        String media = card.videoPath != null ? "Βίντεο" : card.cover != null ? "Φωτογραφία" : "Ανάρτηση";
        panel.addView(page.label(media + " · " + card.headline, 15, GOLD));
        TextView body = page.label(card.body, 16, WHITE);
        body.setMaxLines(5);
        body.setEllipsize(TextUtils.TruncateAt.END);
        if (!card.body.isEmpty()) panel.addView(body);
        panel.addView(page.label("Μου αρέσει · " + card.likes, 14, WHITE));
        BusinessSignals signals = null;
        if (!slice.owner) {
            if (observed.size() >= 128 && !observed.containsKey(entry.id))
                observed.remove(observed.keySet().iterator().next());
            signals = observed.computeIfAbsent(entry.id, key -> BusinessSignals.post(business, key, page.token));
            signals.impression(panel);
        }
        BusinessSignals destination = signals;
        panel.addView(page.action("Άνοιγμα ανάρτησης", () -> {
            if (destination != null) destination.click(panel);
            detail(slice.offset, slice.available, entry.id, card.revision, reload);
        }));
        if (slice.owner) management(slice, entry, panel, reload);
    }

    private void management(Slice slice, Entry entry, LinearLayout panel, Runnable reload) {
        World world = new World(page);
        boolean attach = slice.available;
        if (!attach && slice.eligible && Boolean.TRUE.equals(page.settings.opt("ads"))) {
            screen.primary(panel, "Προώθηση ανάρτησης", () ->
                    world.boost(business, slice.name, entry.card, reload));
        }
        String label = attach ? "Προσθήκη στη σελίδα" : "Αφαίρεση από τη σελίδα";
        String prompt = attach ? "Να εμφανίζεται η δημόσια ανάρτησή σου στη σελίδα «" + slice.name + "»;"
                : "Να αφαιρεθεί από τη σελίδα; Η αρχική ανάρτηση θα παραμείνει στο προφίλ σου.";
        panel.addView(page.action(label, () -> world.confirm(prompt, () -> {
            screen.begin(label, reload, reload);
            screen.request(() -> {
                WorldCatalog.submit("/page-post", new JSONObject().put("business_id", business.toString())
                        .put("post_id", entry.id.toString()).put("revision", entry.card.revision)
                        .put("attach", attach), page.token);
                return true;
            }, ignored -> browse(0, false, false, attach ? "Η ανάρτηση προστέθηκε." : "Η ανάρτηση αφαιρέθηκε."));
        })));
    }

    private void detail(int offset, boolean available, UUID post, int revision, Runnable back) {
        Runnable refresh = () -> detail(offset, available, post, revision, back);
        screen.begin("Ανάρτηση", back, back);
        // Re-read the same business scope before showing media or allowing actions.
        screen.request(() -> new Slice(offset, available), slice -> {
            Entry entry = slice.find(post, revision);
            ClubApi.Card card = entry.card;
            screen.heading(page.fields, slice.name, GOLD);
            page.paragraph(card.headline);
            if (!card.body.isEmpty()) page.paragraph(card.body);
            page.media(entry.post);
            if (Boolean.TRUE.equals(page.settings.opt("posts"))) {
                page.button((card.liked ? "Αφαίρεση «Μου αρέσει»" : "Μου αρέσει") + " · " + card.likes,
                        () -> screen.request(() -> ClubApi.like(card, page.token), result -> refresh.run()));
            }
            page.button("Σχόλια", () -> {
                PostComments comments = new PostComments(page, post);
                comments.backToPost = refresh;
                comments.open();
            });
            if (card.shareable && Boolean.TRUE.equals(page.settings.opt("messages"))) {
                page.button("Αποστολή σε φίλο", () -> {
                    Conversations friends = new Conversations(page);
                    friends.post = post;
                    friends.revision = revision;
                    friends.backToPost = refresh;
                    friends.friends(0);
                });
            }
            if (slice.owner) management(slice, entry, page.fields, back);
            else {
                if (card.reportable()) page.button("Αναφορά ανάρτησης", () -> report(card, refresh, back));
                if (card.authorId != null) page.button("Αποκλεισμός χρήστη", () -> new World(page).confirm(
                        "Αποκλεισμός χρήστη · " + card.headline + ";", () ->
                                screen.request(() -> ClubApi.block(card, page.token), updated -> {
                                    if (!updated) throw new ClubApi.Changed();
                                    screen.begin("Αποκλεισμός χρήστη", parent, parent == null ? page::finish : parent);
                                    page.paragraph("Ο χρήστης αποκλείστηκε.");
                                })));
            }
            page.button("Πίσω στις αναρτήσεις", back);
            monitor(slice, back);
        });
    }

    private void report(ClubApi.Card card, Runnable back, Runnable browse) {
        screen.begin("Αναφορά ανάρτησης", back, back);
        ClubApi.ReportReason[] reasons = ClubApi.ReportReason.values();
        String[] labels = new String[reasons.length];
        for (int i = 0; i < labels.length; i++) labels[i] = reasons[i].label;
        Spinner selector = page.choice("Λόγος αναφοράς", labels);
        page.button("Αποστολή αναφοράς", () -> new World(page).confirm("Να σταλεί η αναφορά στην ομάδα ελέγχου;", () -> {
            ClubApi.ReportReason reason = reasons[selector.getSelectedItemPosition()];
            screen.request(() -> ClubApi.report(card, card.revision, reason, page.token), reply -> {
                if (reply == ClubApi.ReportResult.STALE) throw new ClubApi.Changed();
                if (reply != ClubApi.ReportResult.ACCEPTED) throw new IOException();
                screen.begin("Αναφορά ανάρτησης", browse, browse);
                page.paragraph("Η αναφορά υποβλήθηκε.");
                page.button("Επιστροφή στη σελίδα", browse);
            });
        }));
    }
}
