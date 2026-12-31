package cy.lefteria.footvers;

import org.json.JSONArray;
import org.json.JSONObject;
import android.os.SystemClock;

import java.io.IOException;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneId;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.UUID;

/** Render public inventory and owner state separately. Never keep a location fix in this model. */
final class WorldCatalog {
    static final String PATH = ClubApi.AUTH + "/world";
    static final Locale GREEK = Locale.forLanguageTag("el-CY");
    private static final DateTimeFormatter LOCAL = DateTimeFormatter.ofPattern("EEE d MMM, HH:mm", GREEK);
    final List<Page> mine = new ArrayList<>(), venues = new ArrayList<>(), ads = new ArrayList<>();
    final List<Friend> friends = new ArrayList<>();
    final List<Meeting> meetings = new ArrayList<>();
    final boolean listings, advertising, invites, sharing, canCreateBusiness;
    final Clock clock;

    /** Prefer early removal. Charge a full second and the full round-trip to the HTTPS Date. */
    static final class Clock {
        private long sent = SystemClock.elapsedRealtime();
        private long server;
        private long deliveryEnd;

        void begin() { sent = SystemClock.elapsedRealtime(); }
        void receive(long date) { server = date; }
        void validate() throws IOException {
            if (server <= 0 || !fresh()) throw new IOException();
        }
        boolean fresh() { return remaining() > 0; }
        long snapshotEnd() { return sent + 25_000L; }
        long remaining() { return snapshotEnd() - SystemClock.elapsedRealtime(); }
        Instant current() {
            return Instant.ofEpochMilli(server + 1000L + (SystemClock.elapsedRealtime() - sent));
        }
        long deadline(Instant target) { return sent + target.toEpochMilli() - server - 1000L; }

        // The signed payment window can only shorten this snapshot. Compare
        // it to elapsed time, never to the local wall clock or the meeting date.
        void readDelivery(JSONObject source) {
            if (source.isNull("paid_delivery_until")) return;
            try {
                Instant until = time(source, "paid_delivery_until");
                if (until.isAfter(current()) && !until.isAfter(Instant.ofEpochMilli(server).plusSeconds(301)))
                    deliveryEnd = Math.min(snapshotEnd(), deadline(until));
            } catch (Exception invalid) {
                // Owner withdrawal and independent friend controls remain available.
                deliveryEnd = 0;
            }
        }
        long deliveryEnd() { return deliveryEnd; }
        long deliveryRemaining() { return deliveryEnd - SystemClock.elapsedRealtime(); }
        boolean paid() { return deliveryRemaining() > 0; }
    }

    static WorldCatalog load(String token) throws Exception {
        Clock clock = new Clock();
        JSONObject data = ClubApi.world("", null, token, clock);
        // Returning to the screen must never resume a previous share, even after process death.
        JSONArray orphans = (JSONArray) data.remove("presence");
        if (orphans.length() > 5) throw new IOException();
        for (int i = 0; i < orphans.length(); i++) {
            revoke(UUID.fromString(orphans.getJSONObject(i).getString("id")), token);
        }
        clock.validate();
        return new WorldCatalog(data, clock);
    }

    static void revoke(UUID lease, String token) throws Exception {
        submit("/presence/stop", new JSONObject().put("id", lease.toString()), token);
    }

    static void submit(String path, JSONObject body, String token) throws Exception {
        JSONObject result = ClubApi.json(PATH + path, "POST", body, token);
        if (!result.getBoolean("updated")) throw new ClubApi.Changed();
    }

    private static void unique(JSONArray items, int max, String field) throws Exception {
        if (items.length() > max) throw new IOException();
        HashSet<UUID> seen = new HashSet<>();
        for (int i = 0; i < items.length(); i++) {
            if (!seen.add(UUID.fromString(items.getJSONObject(i).getString(field)))) throw new IOException();
        }
    }

    private WorldCatalog(JSONObject data, Clock clock) throws Exception {
        this.clock = clock;
        clock.readDelivery(data);
        listings = data.getBoolean("paid_listings");
        advertising = data.getBoolean("ads");
        canCreateBusiness = Boolean.TRUE.equals(data.opt("can_create_business"));
        invites = listings && data.getBoolean("meetups_enabled");
        sharing = Boolean.TRUE.equals(data.opt("presence_enabled"));
        JSONArray businesses = data.getJSONArray("businesses");
        unique(businesses, 200, "id");
        Instant now = clock.current();
        for (int i = 0; i < businesses.length(); i++) {
            JSONObject item = businesses.getJSONObject(i);
            Page page = new Page(item, clock);
            if (item.getBoolean("mine")) mine.add(page);
            if (listings && page.live("listing", now) != null) venues.add(page);
            if (advertising && page.live("ad", now) != null) ads.add(page);
        }
        JSONArray contacts = data.getJSONArray("friends");
        unique(contacts, 200, "member_id");
        if (invites || sharing) for (int i = 0; i < contacts.length(); i++)
            friends.add(new Friend(contacts.getJSONObject(i)));
        // Never reconstruct held invitations from a previously visible venue.
        // Only a new response can supply the private withdrawal-only rows.
        if (!invites) return;
        if (clock.paid()) addMeetings(data.getJSONArray("meetups"), false, now);
        if (!data.isNull("held_meetups")) addMeetings(data.getJSONArray("held_meetups"), true, now);
    }

    private void addMeetings(JSONArray invitations, boolean held, Instant now) throws Exception {
        unique(invitations, 100, "id");
        for (int i = 0; i < invitations.length(); i++) {
            Meeting m = new Meeting(invitations.getJSONObject(i), held);
            if (held && meetings.stream().anyMatch(row -> row.id.equals(m.id))) throw new ClubApi.Denied();
            if (m.start.isAfter(now)) meetings.add(m);
        }
    }

    static final class Campaign {
        final UUID id;
        final String kind, copy, state;
        final int revision, days;
        final Integer cents, budget;
        final UUID post;
        final Integer postRevision;
        final AdAudience audience;
        final Instant expiry;
        final boolean sponsored, ownerPaused, fundingReceived;
        final AdFunds.Allocation allocation;
        final long unit;
        final UUID delivery;

        Campaign(JSONObject source) throws Exception {
            id = UUID.fromString(source.getString("id"));
            kind = source.getString("kind");
            copy = source.getString("copy");
            state = source.getString("state");
            if (source.has("owner_paused") && !(source.get("owner_paused") instanceof Boolean))
                throw new IOException();
            ownerPaused = "ad".equals(kind) && Boolean.TRUE.equals(source.opt("owner_paused"));
            sponsored = source.getBoolean("sponsored") && !ownerPaused;
            delivery = !"ad".equals(kind) || source.isNull("delivery_id")
                    ? null : PostComments.uuid(source.get("delivery_id"));
            expiry = source.isNull("expires_at") ? null : time(source, "expires_at");
            days = source.getInt("days");
            revision = source.getInt("revision");
            cents = source.isNull("amount_cents") ? null : source.getInt("amount_cents");
            budget = source.isNull("budget_cents") ? null : source.getInt("budget_cents");
            allocation = "ad".equals(kind) && (!source.isNull("spend_cents") || !source.isNull("reserved_cents")
                    || !source.isNull("funding_due_cents")) ? AdFunds.Allocation.read(source, budget) : null;
            fundingReceived = allocation != null && AdFunds.flag(source, "funding_received");
            unit = allocation == null || source.isNull("unit_cost_cents") ? 0 : AdFunds.unit(source);
            post = source.isNull("post_id") ? null : PostComments.uuid(source.get("post_id"));
            postRevision = source.isNull("post_revision") ? null : source.getInt("post_revision");
            audience = source.isNull("audience") ? null : AdAudience.read(source.getJSONObject("audience"));
            if ((post == null) != (postRevision == null) || (postRevision != null && postRevision <= 0)
                    || (budget != null && (budget < 1 || budget > 10_000_000))) throw new IOException();
        }

        boolean current(Instant date) {
            return state.equals("active") && expiry != null && expiry.isAfter(date);
        }

        boolean open(Instant now) {
            return state.equals("quoted") || state.equals("pending") || current(now);
        }
    }

    static final class Page {
        final UUID id;
        final String name, description, address, category, state;
        final double lat, lon;
        final boolean mine;
        final AdFunds.Balance balance;
        final long newUnit;
        final int revision;
        final Clock clock;
        final List<Campaign> campaigns = new ArrayList<>();

        Page(JSONObject source, Clock clock) throws Exception {
            this.clock = clock;
            if (!(source.get("mine") instanceof Boolean owned)) throw new IOException();
            mine = owned;
            balance = mine ? AdFunds.Balance.read(source) : null;
            newUnit = mine && !source.isNull("unit_cost_cents") ? AdFunds.unit(source) : 0;
            id = UUID.fromString(source.getString("id"));
            name = source.getString("name");
            address = source.getString("address");
            description = source.getString("description");
            state = source.getString("state");
            category = source.getString("category");
            revision = source.getInt("revision");
            lat = source.getDouble("latitude");
            lon = source.getDouble("longitude");
            if (!coordinates(lat, lon)) throw new IOException();
            JSONArray rows = source.getJSONArray("campaigns");
            unique(rows, 30, "id");
            for (int i = 0; i < rows.length(); i++) campaigns.add(new Campaign(rows.getJSONObject(i)));
        }

        Campaign live(String kind, Instant at) {
            if (!clock.paid() || !state.equals("approved")) return null;
            for (Campaign c : campaigns) {
                if (kind.equals(c.kind) && c.sponsored && c.current(at)) return c;
            }
            return null;
        }

        BoardLayout.Offer board() {
            if (mine || !clock.fresh()) return null;
            Instant at = clock.current();
            Campaign listing = live("listing", at), ad = live("ad", at);
            if (listing == null || ad == null) return null;
            long end = Math.min(clock.deliveryEnd(), Math.min(clock.deadline(listing.expiry), clock.deadline(ad.expiry)));
            BoardLayout.Offer offer = new BoardLayout.Offer(id, revision, listing.id, listing.revision,
                    ad.id, ad.revision, ad.delivery, ad.copy, end);
            return offer.current(SystemClock.elapsedRealtime()) ? offer : null;
        }
    }

    boolean canInvite(UUID venue, UUID friend, Instant start) {
        Instant now = clock.current();
        if (!invites || !clock.fresh() || !start.isAfter(now) || start.isAfter(now.plusSeconds(2_592_000))) return false;
        for (Friend person : friends) if (person.id.equals(friend)) {
            for (Page page : venues) if (page.id.equals(venue)) return page.live("listing", start) != null;
        }
        return false;
    }

    static final class Friend {
        final UUID id;
        final String name;

        Friend(JSONObject item) throws Exception {
            id = UUID.fromString(item.getString("member_id"));
            name = item.getString("display_name").trim();
            if (name.isEmpty() || name.length() > 60) throw new IOException();
        }

        // A short public member reference disambiguates friends with identical display names.
        String label() { return name + " · " + id.toString().substring(0, 6); }
    }

    static final class Meeting {
        final UUID id;
        final String location, state;
        final Friend friend;
        final Instant start;
        final boolean incoming, held;
        Meeting(JSONObject item, boolean held) throws Exception {
            this.held = held;
            id = UUID.fromString(item.getString("id"));
            friend = new Friend(item);
            location = held ? null : item.getString("business_name") + "\n" + item.getString("address");
            incoming = item.getBoolean("incoming");
            start = time(item, "starts_at");
            state = item.getString("state");
            if (held && (item.length() != 6 || !(state.equals("pending") || state.equals("accepted"))))
                throw new IOException();
        }

        boolean visible(Clock clock) {
            return (held ? clock.fresh() : clock.paid()) && start.isAfter(clock.current());
        }

        boolean allows(Clock clock, String decision) {
            if (!visible(clock)) return false;
            if (state.equals("pending") && incoming)
                return decision.equals("decline") || (!held && decision.equals("accept"));
            return (state.equals("pending") || state.equals("accepted")) && decision.equals("cancel");
        }

        boolean sameAs(Meeting m) {
            return id.equals(m.id) && state.equals(m.state) && incoming == m.incoming && held == m.held &&
                    friend.id.equals(m.friend.id) && friend.name.equals(m.friend.name) && start.equals(m.start)
                    && java.util.Objects.equals(location, m.location);
        }
    }

    static Instant time(JSONObject source, String key) throws Exception {
        return OffsetDateTime.parse(source.getString(key)).toInstant();
    }
    static String local(Instant date) { return LOCAL.format(date.atZone(ZoneId.systemDefault())); }
    static boolean coordinates(double lat, double lon) { return Math.abs(lat) <= 90 && Math.abs(lon) <= 180; }

    static String state(String key) {
        return switch (key) {
            case "pending" -> "Σε αναμονή";
            case "published", "attached" -> "Δημοσιευμένη";
            case "removed", "deleted", "detached" -> "Αφαιρέθηκε";
            case "reversed" -> "Αντιστροφή πληρωμής";
            case "hidden" -> "Κρυφή";
            case "paused", "held" -> "Σε παύση";
            case "exhausted" -> "Το όριο δεν καλύπτει άλλη εμφάνιση";
            case "unfunded" -> "Αναμονή χρηματοδότησης";
            case "ended" -> "Ολοκληρώθηκε";
            case "approved" -> "Εγκεκριμένη";
            case "accepted" -> "Επιβεβαιωμένη";
            case "cancelled" -> "Ακυρώθηκε";
            case "declined", "rejected" -> "Απορρίφθηκε";
            case "revoked" -> "Αποσύρθηκε";
            case "quoted" -> "Προσφορά · αναμονή πληρωμής";
            case "active" -> "Ενεργή";
            case "expired" -> "Έληξε";
            default -> "Μη διαθέσιμη";
        };
    }

    static String category(String key) {
        return switch (key) {
            case "cafe" -> "Καφέ";
            case "restaurant" -> "Εστιατόριο";
            case "sport" -> "Αθλητισμός";
            default -> "Άλλο";
        };
    }
}
