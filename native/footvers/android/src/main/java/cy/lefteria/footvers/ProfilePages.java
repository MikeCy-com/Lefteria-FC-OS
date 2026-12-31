package cy.lefteria.footvers;

import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.SystemClock;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.time.Instant;
import java.time.LocalDate;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.Callable;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.GREEK;

/** Only the server resolves a plan. Viewing a card never requests the other member's private profile. */
final class ProfilePages {
    private static final String[] POSITIONS = {"fan", "keeper", "defence", "midfield", "attack"};
    private static final String[] POSITION_LABELS = {"Φίλαθλος", "Τερματοφύλακας", "Άμυνα", "Κέντρο", "Επίθεση"};
    private static final String[] FEET = {"none", "left", "right", "both"};
    private static final String[] FOOT_LABELS = {"Χωρίς επιλογή", "Αριστερό", "Δεξί", "Και τα δύο"};
    private static final String[] THEMES = {"gold", "mint", "violet"};
    private static final String[] THEME_LABELS = {"Χρυσό", "Μέντα", "Βιολετί"};
    private static final int[] ACCENTS = {GOLD, 0xff6ff4c4, 0xffc7a6ff};
    private static final DateTimeFormatter DATE = DateTimeFormatter.ofPattern("d MMM uuuu", GREEK);
    static final DateTimeFormatter UNTIL = DateTimeFormatter.ofPattern("d MMM uuuu, HH:mm", GREEK)
            .withZone(ZoneId.of("Asia/Nicosia"));
    private final CommunityActivity page;
    private Runnable back, retry;
    private String title;
    private boolean own;

    ProfilePages(CommunityActivity page) { this.page = page; }

    void begin(String title, Runnable back, Runnable retry) {
        this.title = title;
        this.back = back;
        this.retry = retry;
        page.page(title, back);
        page.profileView = this;
    }

    <T> void request(Callable<T> read, CommunityActivity.Accepted<T> display) {
        page.run(() -> {
            if (!page.sameAccount()) throw new ClubApi.Denied();
            return read.call();
        }, value -> {
            if (!page.sameAccount()) { page.finish(); return; }
            display.apply(value);
        });
    }

    void retryWith(Runnable reload) { retry = reload; }

    void unavailable(Exception failure) {
        if (!page.sameAccount()) { page.finish(); return; }
        begin(title, back, retry);
        page.message(failure instanceof ClubApi.Denied ? "Δεν είναι διαθέσιμο αυτό το περιεχόμενο."
                : failure instanceof ClubApi.Changed ? "Τα στοιχεία άλλαξαν. Ανανέωσε για να δεις την τρέχουσα έκδοση."
                : failure instanceof ClubApi.Limited ? "Δοκίμασε ξανά αργότερα."
                : "Δεν λάβαμε επιβεβαίωση. Έλεγξε τη σύνδεσή σου και ανανέωσε.");
        page.button("Ανανέωση", retry);
        // A plan lookup failure must never strand a member outside their normal social controls.
        if (own) ownerLinks();
    }

    private void ownerLinks() {
        SubscriptionOrders.ownerLink(page);
        page.profileLinks();
    }

    LinearLayout panel(int accent) { return panel(page.fields, accent); }

    LinearLayout panel(LinearLayout parent, int accent) {
        LinearLayout card = page.column();
        GradientDrawable surface = new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[]{(accent & 0x00ffffff) | 0x27000000, SURFACE});
        surface.setCornerRadius(page.dp(18));
        surface.setStroke(page.dp(1), (accent & 0x00ffffff) | 0x66000000);
        card.setBackground(surface);
        card.setPadding(page.dp(16), page.dp(10), page.dp(16), page.dp(12));
        LinearLayout.LayoutParams space = new LinearLayout.LayoutParams(-1, -2);
        space.topMargin = space.bottomMargin = page.dp(6);
        parent.addView(card, space);
        return card;
    }

    void heading(LinearLayout card, String text, int color) {
        TextView view = page.label(text, 21, color);
        view.setAccessibilityHeading(true);
        view.setTypeface(Typeface.DEFAULT_BOLD);
        card.addView(view);
    }

    Button primary(LinearLayout parent, String label, Runnable action) {
        Button button = page.action(label, action);
        button.setTextColor(INK);
        button.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
        parent.addView(button);
        return button;
    }

    private static int option(String[] keys, Object key) throws IOException {
        int index = Arrays.asList(keys).indexOf(key);
        if (index < 0) throw new IOException();
        return index;
    }

    private static boolean flag(JSONObject data, String field) throws Exception {
        if (!(data.get(field) instanceof Boolean value)) throw new IOException();
        return value;
    }

    private static int count(JSONObject data, String field) throws Exception {
        if (!(data.get(field) instanceof Integer value) || value < 0) throw new IOException();
        return value;
    }

    static final class Card {
        final String source;
        final boolean dedicated, visible;
        final int revision, position, foot, theme, number;
        Instant paidUntil;
        long deadline = Long.MAX_VALUE;

        Card(UUID member, JSONObject change, String token) throws Exception {
            WorldCatalog.Clock clock = new WorldCatalog.Clock();
            JSONObject data = ClubApi.profilePage(member, change, token, clock);
            source = data.getString("source");
            dedicated = switch (data.getString("tier")) {
                case "dedicated" -> true;
                case "basic" -> false;
                default -> throw new IOException();
            };
            visible = flag(data, "visible");
            revision = count(data, "revision");
            if (member != null) {
                if (!DiscoveryPolicy.peerProjection(source, dedicated, visible, revision, !data.isNull("paid_until")))
                    throw new IOException();
            } else if (dedicated) {
                if (source.equals("paid")) {
                    clock.validate();
                    paidUntil = OffsetDateTime.parse(data.getString("paid_until")).toInstant();
                    deadline = clock.deadline(paidUntil);
                    if (deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Changed();
                } else if (!source.equals("player")) throw new IOException();
            } else if (!source.equals("basic") || visible) throw new IOException();
            if (visible && revision == 0) throw new IOException();
            position = dedicated ? option(POSITIONS, data.get("position")) : 0;
            foot = dedicated ? option(FEET, data.get("foot")) : 0;
            theme = dedicated ? option(THEMES, data.get("theme")) : 0;
            number = dedicated ? count(data, "number") : 0;
            if (number > 99) throw new IOException();
        }
    }

    void owner() { card(null, null, null, false, null); }

    void author(UUID member, UUID post, int revision) {
        new MemberProfile(page, member, post, revision, null).open();
    }

    void peer(UUID member, String handle, Runnable parent) {
        card(member, handle, parent, false, null);
    }

    private void card(UUID member, String handle, Runnable parent, boolean editing, Callable<JSONObject> change) {
        own = member == null;
        Runnable reload = own ? page::profile : () -> peer(member, handle, parent);
        begin(editing ? "Η κάρτα μου" : own ? "Προφίλ" : "Κάρτα μέλους", editing ? reload : parent, reload);
        request(() -> new Card(member, change == null ? null : change.call(), page.token), data -> {
            if (change != null && !data.dedicated) throw new ClubApi.Changed();
            if (data.deadline <= SystemClock.elapsedRealtime()) throw new ClubApi.Changed();
            if (!own && !data.dedicated) {
                page.paragraph("Δεν υπάρχει διαθέσιμη κάρτα για αυτό το μέλος.");
            } else if (!data.dedicated) {
                LinearLayout basic = panel(GOLD);
                heading(basic, "Βασικό προφίλ · Δωρεάν", WHITE);
                basic.addView(page.label("Το ενισχυμένο προφίλ προσθέτει προσωπική ποδοσφαιρική κάρτα. " +
                        "Διατίθεται με συνδρομή ή δωρεάν για ενεργούς παίκτες που πληρούν τις προϋποθέσεις.", 16, WHITE));
                basic.addView(page.label("Δες τα πλάνα και τις ειδοποιήσεις σου παρακάτω.", 14, GOLD));
                if (data.revision > 0) {
                    page.paragraph("Η προηγούμενη κάρτα σου έχει κρυφτεί. Μπορείς να ακυρώσεις την παλιά επιλογή εμφάνισης για τυχόν επανενεργοποίηση.");
                    page.button("Να παραμείνει ιδιωτική η κάρτα μου", () -> withdraw(data));
                }
            } else {
                preview(data, handle);
                if (editing) edit(data);
                else if (own) primary(page.fields, "Επεξεργασία κάρτας", () -> card(null, null, null, true, null));
                if (change != null) page.message("Η κάρτα αποθηκεύτηκε.");
            }
            if (!editing) {
                if (own) ownerLinks();
                else primary(page.fields, "Προφίλ και αναρτήσεις", () ->
                        new MemberProfile(page, member, null, 0, reload).open());
                page.button("Ανανέωση", reload);
            }
            monitor(data, member, reload);
        });
    }

    private void withdraw(Card data) {
        begin("Προφίλ", null, page::profile);
        request(() -> new Card(null, new JSONObject().put("revision", data.revision)
                .put("withdraw_only", true).put("visible", false).put("position", "fan").put("foot", "none")
                .put("number", 0).put("theme", "gold"), page.token), result -> {
            if (result.visible || result.revision <= data.revision) throw new ClubApi.Changed();
            page.paragraph("Η επιλογή αποθηκεύτηκε. Η κάρτα σου θα παραμείνει ιδιωτική.");
            page.button("Επιστροφή στο προφίλ", page::profile);
        });
    }

    private void monitor(Card current, UUID member, Runnable reload) {
        // Fresh owner and peer snapshots also pick up roster changes, withdrawal and blocks.
        // Leave an unchanged draft alone. Never infer a paid extension using the device clock.
        long remaining = current.deadline - SystemClock.elapsedRealtime();
        if (remaining <= 60_000L) {
            page.timer.postDelayed(reload, Math.max(0, remaining));
            return;
        }
        page.timer.postDelayed(() -> {
            if (page.profileView != this) return;
            if (current.deadline < Long.MAX_VALUE)
                page.timer.postDelayed(reload, Math.max(0, current.deadline - SystemClock.elapsedRealtime()));
            request(() -> new Card(member, null, page.token), next -> {
                if (current.revision != next.revision || !current.source.equals(next.source)
                        || current.visible != next.visible || current.dedicated != next.dedicated
                        || !java.util.Objects.equals(current.paidUntil, next.paidUntil)) {
                    reload.run();
                    return;
                }
                page.timer.removeCallbacks(reload);
                monitor(next, member, reload);
            });
        }, 60_000L);
    }

    void preview(Card data, String handle) {
        int accent = ACCENTS[data.theme];
        LinearLayout card = panel(accent);
        card.addView(page.label(own ? "Ενισχυμένο προφίλ" : handle, 16, accent));
        LinearLayout row = new LinearLayout(page);
        row.setGravity(Gravity.CENTER_VERTICAL);
        if (data.number > 0) {
            TextView jersey = page.label(String.valueOf(data.number), 44, accent);
            jersey.setContentDescription("Αριθμός φανέλας " + data.number);
            jersey.setTypeface(Typeface.DEFAULT_BOLD);
            jersey.setPadding(0, 0, page.dp(16), 0);
            row.addView(jersey);
        }
        LinearLayout facts = new LinearLayout(page);
        facts.setOrientation(LinearLayout.VERTICAL);
        heading(facts, POSITION_LABELS[data.position], WHITE);
        if (data.foot > 0) facts.addView(page.label("Πόδι · " + FOOT_LABELS[data.foot], 16, WHITE));
        row.addView(facts, new LinearLayout.LayoutParams(0, -2, 1));
        card.addView(row);
        if (!own) return;
        card.addView(page.label(data.paidUntil == null ? "Δωρεάν όσο είσαι ενεργός παίκτης"
                : "Συνδρομή έως " + UNTIL.format(data.paidUntil) + " ώρα Κύπρου", 16, WHITE));
        card.addView(page.label(data.visible ? "Ορατή στα μέλη που έχουν πρόσβαση στο προφίλ σου"
                : "Ιδιωτική κάρτα", 14, accent));
    }

    private void edit(Card data) {
        Spinner position = page.choice("Θέση", POSITION_LABELS);
        position.setSelection(data.position);
        Spinner foot = page.choice("Καλό πόδι", FOOT_LABELS);
        foot.setSelection(data.foot);
        EditText number = page.input("Αριθμός φανέλας (προαιρετικό)", data.number == 0 ? "" : "" + data.number, 2);
        number.setInputType(InputType.TYPE_CLASS_NUMBER);
        Spinner theme = page.choice("Χρώμα κάρτας", THEME_LABELS);
        theme.setSelection(data.theme);
        CheckBox visible = page.option("Να βλέπουν την κάρτα μου τα μέλη που μπορούν να δουν το προφίλ μου", data.visible);
        visible.setSaveEnabled(false);
        page.paragraph("Ο τρόπος ενεργοποίησης παραμένει ιδιωτικός.");
        primary(page.fields, "Αποθήκευση κάρτας", () -> {
            if (!number.isAttachedToWindow() || data.deadline <= SystemClock.elapsedRealtime()) {
                page.profile();
                return;
            }
            String input = number.getText().toString().trim();
            if (!input.isEmpty() && !input.matches("[1-9][0-9]?")) {
                number.setError("Βάλε αριθμό από 1 έως 99 ή άφησε το πεδίο κενό.");
                return;
            }
            int shirt = input.isEmpty() ? 0 : Integer.parseInt(input);
            int pos = position.getSelectedItemPosition(), side = foot.getSelectedItemPosition();
            int style = theme.getSelectedItemPosition();
            boolean display = visible.isChecked();
            card(null, null, null, false, () -> new JSONObject().put("revision", data.revision)
                    .put("position", POSITIONS[pos]).put("foot", FEET[side]).put("number", shirt)
                    .put("theme", THEMES[style]).put("visible", display));
        });
        page.button("Ακύρωση", page::profile);
    }

    private static final class Business {
        final String id, name, description;
        final boolean official, owned, listed, following;
        final int followers;
        final JSONArray matches;

        boolean unchanged(Business other) {
            return id.equals(other.id) && name.equals(other.name) && description.equals(other.description)
                    && owned == other.owned && listed == other.listed && following == other.following
                    && official == other.official && followers == other.followers
                    && matches.toString().equals(other.matches.toString());
        }

        Business(JSONObject row) throws Exception {
            id = row.getString("id");
            official = flag(row, "official");
            owned = flag(row, "owned");
            listed = flag(row, "listed");
            following = flag(row, "following");
            followers = count(row, "followers");
            name = row.getString("name");
            description = row.getString("description");
            matches = row.getJSONArray("matches");
            if (name.trim().isEmpty() || (!listed && !owned)) throw new IOException();
            if (official) {
                if (owned || !(ClubApi.CLUB_ID.equals(id) || "lefteria_fc_academy".equals(id)))
                    throw new IOException();
                for (int i = 0; i < matches.length(); i++) {
                    if (!flag(matches.getJSONObject(i), "shared")) throw new IOException();
                }
            } else if (!UUID.fromString(id).toString().equals(id) || matches.length() != 0) throw new IOException();
        }
    }

    private static final class Directory {
        final boolean eligible;
        final List<Business> items = new ArrayList<>();
        Directory(JSONObject response) { eligible = Boolean.TRUE.equals(response.opt("can_create_business")); }
    }

    private Directory pages(String id, String action) throws Exception {
        JSONObject change = action == null ? null : new JSONObject().put("page_id", id).put("action", action);
        JSONObject data = ClubApi.json(ClubApi.AUTH + "/pages", change == null ? "GET" : "PUT", change, page.token);
        JSONArray rows = data.getJSONArray("pages");
        HashSet<String> seen = new HashSet<>();
        Directory results = new Directory(data);
        for (int i = 0; i < rows.length(); i++) {
            Business item = new Business(rows.getJSONObject(i));
            if (!seen.add(item.id)) throw new IOException();
            results.items.add(item);
        }
        return results;
    }

    private void monitorPages(Directory current, Runnable reload) {
        // A withdrawal, block or changed result invalidates the displayed snapshot.
        // Never re-send the action responsible for opening the page.
        page.timer.postDelayed(() -> request(() -> pages(null, null), latest -> {
            if (current.eligible != latest.eligible || current.items.size() != latest.items.size()) { reload.run(); return; }
            for (int i = 0; i < latest.items.size(); i++) {
                if (!current.items.get(i).unchanged(latest.items.get(i))) { reload.run(); return; }
            }
            monitorPages(latest, reload);
        }), 60_000L);
    }

    void directory(Runnable parent) { directory(parent, 0, 0); }

    private void directory(Runnable parent, int filter, int offset) {
        Runnable reload = () -> directory(parent, filter, offset);
        begin("Ομάδες και επιχειρήσεις", parent, reload);
        request(() -> pages(null, null), catalog -> {
            List<Business> results = new ArrayList<>(catalog.items);
            LinearLayout tabs = new LinearLayout(page);
            page.fields.addView(tabs);
            String[] labels = {"Όλες", "Ακολουθώ", "Δικές μου"};
            for (int i = 0; i < labels.length; i++) {
                int target = i;
                Button tab = page.action(labels[i], () -> directory(parent, target, 0));
                tab.setSelected(i == filter);
                tab.setTextColor(i == filter ? INK : WHITE);
                tab.setBackgroundColor(i == filter ? GOLD : SURFACE);
                tabs.addView(tab, new LinearLayout.LayoutParams(0, -2, 1));
            }
            if (filter == 2) {
                page.paragraph(catalog.eligible ? "Επίλεξε ποιες εγκεκριμένες σελίδες θα εμφανίζονται στον κατάλογο."
                        : WorldOwners.REQUIREMENTS);
                page.button(catalog.eligible ? "Δημιουργία και διαχείριση σελίδων" : "Διαχείριση σελίδων",
                        () -> new World(page).show(2, ""));
            } else if (filter == 1) {
                page.paragraph("Οι σελίδες που ακολουθείς και οι αγώνες τους.");
            }
            monitorPages(catalog, reload);
            results.removeIf(item -> filter == 1 && !item.following || filter == 2 && !item.owned);
            results.sort((a, b) -> Boolean.compare(b.official, a.official));
            if (offset >= results.size()) page.paragraph("Δεν υπάρχουν σελίδες σε αυτή την προβολή.");
            if (offset > 0) page.button("Προηγούμενες", () -> directory(parent, filter, offset - 12));
            for (int i = offset; i < Math.min(offset + 12, results.size()); i++) {
                Business item = results.get(i);
                LinearLayout card = identity(item);
                String id = item.id;
                String label = item.matches.length() == 0 ? "Προβολή σελίδας" : "Σελίδα και αγώνες";
                card.addView(page.action(label, () -> detail(id, reload, null)));
            }
            if (offset + 12 < results.size()) page.button("Επόμενες", () -> directory(parent, filter, offset + 12));
            page.button("Ανανέωση", reload);
        });
    }

    private LinearLayout identity(Business item) {
        LinearLayout card = panel(item.official ? GOLD : WHITE);
        LinearLayout row = new LinearLayout(page);
        row.setGravity(Gravity.CENTER_VERTICAL);
        if (item.official) {
            ImageView crest = new ImageView(page);
            crest.setImageResource(R.drawable.crest);
            LinearLayout.LayoutParams size = new LinearLayout.LayoutParams(page.dp(34), page.dp(34));
            size.setMarginEnd(page.dp(10));
            row.addView(crest, size);
        }
        row.addView(page.label(item.official ? "Επίσημη σελίδα" : item.owned ? "Η επιχείρησή μου" : "Επιχείρηση", 14, GOLD));
        card.addView(row);
        heading(card, item.name, WHITE);
        String fans = item.followers == 1 ? "1 ακόλουθος" : item.followers + " ακόλουθοι";
        card.addView(page.label(fans + (item.following ? " · Ακολουθείς" : "")
                + (item.listed ? "" : " · Εκτός καταλόγου"), 15, WHITE));
        return card;
    }

    // The owner link and the paid-page detail link are already within this business.
    void business(UUID id, Runnable parent) { detail(id.toString(), parent, null); }

    private void detail(String id, Runnable parent, String action) {
        Runnable reload = () -> detail(id, parent, null);
        begin("Σελίδα", parent, reload);
        request(() -> pages(id, action), results -> {
            Business selected = results.items.stream().filter(item -> item.id.equals(id)).findFirst()
                    .orElseThrow(ClubApi.Denied::new);
            if (action != null) {
                boolean confirmed = switch (action) {
                    case "follow" -> selected.following;
                    case "unfollow" -> !selected.following;
                    case "list" -> selected.owned && selected.listed;
                    case "unlist" -> selected.owned && !selected.listed;
                    default -> false;
                };
                if (!confirmed) throw new ClubApi.Changed();
                page.message("Η αλλαγή αποθηκεύτηκε.");
            }
            LinearLayout card = identity(selected);
            if (!selected.description.isEmpty()) card.addView(page.label(selected.description, 16, WHITE));
            if (selected.owned) {
                card.addView(page.label(results.eligible
                        ? "Στον κατάλογο τα μέλη βλέπουν την επωνυμία, την περιγραφή και τις αναρτήσεις που επιλέγεις."
                        : WorldOwners.REQUIREMENTS, 15, WHITE));
                if (selected.listed || results.eligible)
                    primary(card, selected.listed ? "Απόκρυψη από τον κατάλογο" : "Δημοσίευση στον κατάλογο",
                            () -> detail(id, parent, selected.listed ? "unlist" : "list"));
            } else {
                primary(card, selected.following ? "Διακοπή ακολούθησης" : "Ακολούθησε",
                        () -> detail(id, parent, selected.following ? "unfollow" : "follow"));
            }
            if (!selected.official) {
                UUID business = UUID.fromString(id);
                page.button("Αναρτήσεις σελίδας", () -> new BusinessPosts(page, business, reload).open(false));
                if (selected.owned) {
                    page.button(AdWallet.LINK, () -> new AdWallet(page, business, selected.name, reload).open());
                    page.button("Στατιστικά σελίδας", () -> new BusinessInsights(page, business, reload).open());
                    page.button("Διαχείριση προβολών", () -> new World(page).show(2, ""));
                }
            } else {
                heading(page.fields, "Αγώνες", WHITE);
                if (selected.matches.length() == 0) page.paragraph("Δεν έχουν κοινοποιηθεί αγώνες.");
                for (int i = 0; i < selected.matches.length(); i++) match(selected.matches.getJSONObject(i));
            }
            page.button("Ανανέωση", reload);
            monitorPages(results, reload);
        });
    }

    private void match(JSONObject fixture) throws Exception {
        String status = fixture.getString("status");
        String label = switch (status) {
            case "Scheduled" -> "Προγραμματισμένος";
            case "Completed" -> "Τελικό";
            case "Live" -> "Σε εξέλιξη";
            case "HalfTime" -> "Ημίχρονο";
            case "Cancelled" -> "Ακυρώθηκε";
            case "Postponed" -> "Αναβλήθηκε";
            default -> "Αγώνας";
        };
        String day = DATE.format(LocalDate.parse(fixture.getString("date")));
        String time = fixture.optString("time", "");
        String kickoff = time.matches("([01][0-9]|2[0-3]):[0-5][0-9]") ? " · " + time + " ώρα Κύπρου" : "";
        LinearLayout card = panel(GOLD);
        card.addView(page.label(day + kickoff, 15, WHITE));
        heading(card, fixture.getString("home") + " – " + fixture.getString("away"), WHITE);
        boolean result = "Completed".equals(status) && !fixture.isNull("home_score") && !fixture.isNull("away_score");
        if (result) label += "   " + count(fixture, "home_score") + " – " + count(fixture, "away_score");
        card.addView(page.label(label, result ? 21 : 16, GOLD));
    }
}
