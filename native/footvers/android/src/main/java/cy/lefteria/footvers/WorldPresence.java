package cy.lefteria.footvers;

import android.Manifest;
import android.content.pm.PackageManager;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.widget.CheckBox;
import android.widget.Spinner;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.IOException;
import java.time.Instant;
import java.util.Collections;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.WorldCatalog.*;

/** A one-shot, foreground-only consent. The instance is permanently invalid after stop. */
final class WorldPresence implements LocationListener {
    static final int REQUEST = 4182;
    private static final String COARSE = Manifest.permission.ACCESS_COARSE_LOCATION;
    private static final String FINE = Manifest.permission.ACCESS_FINE_LOCATION;
    private static final long FRESH_MS = 30_000L;

    static boolean permitted(CommunityActivity page) {
        return page.checkSelfPermission(COARSE) == PackageManager.PERMISSION_GRANTED;
    }

    static void choose(World world, WorldCatalog data) {
        CommunityActivity page = world.page;
        page.page("Κοινή τοποθεσία", world::open);
        page.paragraph("Εσύ και ένας ενήλικος φίλος επιλέγετε ο ένας τον άλλο. Βλέπετε τις θέσεις σας μόνο όσο έχετε και οι δύο ανοιχτό τον χάρτη και στέλνετε πρόσφατο σήμα.");
        Spinner contacts = world.people(data);
        int[] lengths = {5, 15, 30, 60};
        Spinner period = world.choice("Διάρκεια", new String[]{"5 λεπτά", "15 λεπτά", "30 λεπτά", "60 λεπτά"});
        CheckBox include = page.option("Να φαίνεται και η ταχύτητά μου, όταν είναι διαθέσιμη", false);
        include.setFilterTouchesWhenObscured(true);
        page.button("Έλεγχος επιλογών", () -> {
            int position = contacts.getSelectedItemPosition() - 1;
            if (position < 0) { page.message("Επίλεξε φίλο."); return; }
            Friend friend = data.friends.get(position);
            int minutes = lengths[period.getSelectedItemPosition()];
            boolean speed = include.isChecked();
            page.page("Επιβεβαίωση", () -> choose(world, data));
            world.heading(friend.label());
            page.paragraph(minutes + " λεπτά · " + (speed ? "Θέση και ταχύτητα" : "Μόνο θέση"));
            page.paragraph("Το FootVers λαμβάνει την τρέχουσα θέση σου και περιμένει την αμοιβαία επιλογή. Διατηρεί μόνο το τελευταίο σήμα για έως 30 δευτερόλεπτα, χωρίς ιστορικό διαδρομής.");
            page.paragraph("Αν φύγεις από τον χάρτη, η αποστολή σταματά. Αν χαθεί η σύνδεση, το τελευταίο σήμα μπορεί να παραμείνει ορατό μέχρι τη λήξη του.");
            if (!permitted(page)) {
                page.paragraph("Η άδεια της συσκευής από μόνη της δεν ξεκινά την κοινοποίηση.");
                page.button("Άδεια τοποθεσίας κατά τη χρήση", () -> {
                    if (!permitted(page)) page.requestPermissions(new String[]{COARSE, FINE}, REQUEST);
                    else page.message("Η άδεια έχει δοθεί. Πάτησε έναρξη για κοινή τοποθεσία.");
                });
            }
            // Never start from a permission callback, restored state or a lifecycle event.
            android.widget.Button start = page.action("Έναρξη με " + friend.label() + " · " + minutes + " λεπτά", () -> {
                if (!permitted(page)) { page.message("Δώσε πρώτα άδεια τοποθεσίας στη συσκευή."); return; }
                if (!page.hasWindowFocus() || page.isFinishing() || page.sharing != null) return;
                new WorldPresence(world, friend, minutes, speed).begin();
            });
            start.setFilterTouchesWhenObscured(true);
            page.fields.addView(start);
        });
    }

    private final World world;
    private final CommunityActivity page;
    private final Friend friend;
    private final String token;
    private final int minutes;
    private final boolean speed;
    private final LocationManager manager;
    private final ClubApi.LocationUpload upload = new ClubApi.LocationUpload();
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private final Handler timer = new Handler(Looper.getMainLooper());
    private final long started = now(), wall = System.currentTimeMillis();
    private final Clock grant = new Clock();
    private final WorldMap map;
    private final TextView countdown, contact;
    private volatile boolean closed;
    private boolean reading, sending, reciprocal, fineRequired;
    private long until, lastSent, nextRead, peerUntil, ownUntil, lastReply;
    private UUID lease;

    private WorldPresence(World world, Friend friend, int minutes, boolean speed) {
        this.world = world;
        this.page = world.page;
        this.friend = friend;
        this.minutes = minutes;
        this.speed = speed;
        token = page.token;
        manager = page.getSystemService(LocationManager.class);
        map = new WorldMap(page, Collections.emptyList(), null);
        countdown = page.label("Σύνδεση…", 16, GOLD);
        contact = page.label("Αναμονή για σήμα", 16, WHITE);
        until = started + TimeUnit.MINUTES.toMillis(minutes);
        ownUntil = lastReply = started + FRESH_MS;
    }

    private static long now() { return SystemClock.elapsedRealtime(); }

    private boolean visible() {
        return !closed && page.sharing == this && !page.isFinishing() && !page.isDestroyed()
                && page.hasWindowFocus() && token.equals(page.token) && allowed() && now() < until;
    }

    private boolean allowed() {
        return permitted(page) && (!fineRequired || page.checkSelfPermission(FINE) == PackageManager.PERMISSION_GRANTED);
    }

    private void begin() {
        page.page("Κοινή τοποθεσία", this::leave);
        page.sharing = this;
        page.button("Διακοπή τώρα", this::leave);
        page.fields.addView(countdown);
        world.heading(friend.label());
        page.fields.addView(map, -1, page.dp(240));
        page.fields.addView(contact);
        page.paragraph("Ε · Εγώ     Φ · Φίλος\n" + (speed ? "Ταχύτητα με ακριβή θέση, όταν διατίθεται." : "Η ταχύτητά μου είναι κρυφή."));
        page.button("Διακοπή και αποκλεισμός", this::block);
        if (!visible() || manager == null || !manager.isLocationEnabled()) {
            finish("Ενεργοποίησε την τοποθεσία στη συσκευή σου."); return;
        }
        timer.post(this::tick);
        worker.execute(() -> {
            UUID id = null;
            try {
                checkAccount();
                WorldCatalog fresh = load(token);
                if (!fresh.sharing || fresh.friends.stream().noneMatch(peer -> peer.id.equals(friend.id)
                        && peer.name.equals(friend.name))) throw new ClubApi.Denied();
                checkAccount();
                grant.begin();
                JSONObject result = ClubApi.world("/presence/start",
                        new JSONObject().put("member_id", friend.id.toString()).put("minutes", minutes), token, grant);
                id = UUID.fromString(result.getString("id"));
                grant.validate();
                long expiry = grant.deadline(time(result, "expires_at"));
                UUID issued = id;
                page.runOnUiThread(() -> granted(issued, expiry));
            } catch (Exception error) {
                if (id != null) release(id);
                failed(error);
            }
        });
    }

    private void checkAccount() throws Exception {
        if (closed) throw new IOException();
        String current = new SessionVault(page).restore();
        if (closed || !token.equals(current)) throw new IOException();
    }

    private void granted(UUID id, long expiry) {
        if (closed) { release(id); return; }
        lease = id;
        until = Math.min(until, expiry);
        if (!visible()) { leave(); return; }
        try {
            fineRequired = page.checkSelfPermission(FINE) == PackageManager.PERMISSION_GRANTED;
            String source = fineRequired && manager.isProviderEnabled(LocationManager.GPS_PROVIDER)
                    ? LocationManager.GPS_PROVIDER : LocationManager.NETWORK_PROVIDER;
            if (!manager.isProviderEnabled(source)) { finish("Δεν βρέθηκε διαθέσιμο σήμα θέσης."); return; }
            manager.requestLocationUpdates(source, 8_000L, 0f, this, Looper.getMainLooper());
            poll();
        } catch (RuntimeException unavailable) {
            finish("Δεν είναι διαθέσιμη η τοποθεσία.");
        }
    }

    private void tick() {
        if (closed) return;
        long current = now();
        if (current >= until) { finish("Η διάρκεια κοινοποίησης έληξε."); return; }
        if (!visible() || Math.abs((System.currentTimeMillis() - wall) - (current - started)) > 2_000L) {
            leave(); return;
        }
        if (current >= ownUntil || current >= lastReply) {
            finish("Η ενημέρωση της θέσης διακόπηκε."); return;
        }
        if (peerUntil > 0 && current >= peerUntil) {
            map.clearPeer();
            contact.setText("Αναμονή για πρόσφατο σήμα.");
            peerUntil = 0;
        }
        long left = (until - current + 999L) / 1000L;
        countdown.setText((lease == null ? "Σύνδεση" : "Κοινοποίηση") + " · " +
                String.format(GREEK, "%02d:%02d", left / 60, left % 60));
        if (lease != null && !reading && current >= nextRead) poll();
        long next = Math.min(until, Math.min(ownUntil, lastReply));
        if (peerUntil > 0) next = Math.min(next, peerUntil);
        timer.postDelayed(this::tick, Math.max(1, Math.min(1000, next - current)));
    }

    @Override public void onLocationChanged(Location location) {
        long current = now();
        if (closed || sending || lease == null || (lastSent > 0 && current - lastSent < 7_500L)) return;
        if (!visible()) { leave(); return; }
        long measured = TimeUnit.NANOSECONDS.toMillis(location.getElapsedRealtimeNanos());
        long age = current - measured;
        if (measured < started || age < 0 || age > 10_000 ||
                Math.abs(System.currentTimeMillis() - location.getTime() - age) > 2_000) return;
        double lat = location.getLatitude(), lon = location.getLongitude();
        if (!coordinates(lat, lon)) { leave(); return; }
        boolean precise = page.checkSelfPermission(FINE) == PackageManager.PERMISSION_GRANTED;
        double kmh = location.getSpeed() * 3.6;
        boolean sendSpeed = speed && precise && location.hasSpeed() && kmh >= 0 && kmh <= 400;
        UUID id = lease;
        long observed = location.getTime();
        long validTo = Math.min(until, Math.min(measured + FRESH_MS, grant.deadline(Instant.ofEpochMilli(observed)) + FRESH_MS));
        sending = true;
        lastSent = current;
        worker.execute(() -> {
            try {
                checkAccount();
                if (now() >= validTo || closed || !allowed()) throw new IOException();
                JSONObject body = new JSONObject().put("id", id.toString()).put("latitude", lat)
                        .put("longitude", lon).put("observed_at", Instant.ofEpochMilli(observed).toString());
                if (sendSpeed && page.checkSelfPermission(FINE) == PackageManager.PERMISSION_GRANTED)
                    body.put("speed_kph", Math.round(kmh));
                upload.send(body, token, () -> !closed && now() < validTo && allowed());
                page.runOnUiThread(() -> {
                    if (closed) return;
                    sending = false;
                    if (!visible() || now() >= validTo) { leave(); return; }
                    ownUntil = validTo;
                    map.self(lat, lon, validTo);
                    if (!reading) poll();
                });
            } catch (Exception error) { failed(error); }
        });
    }

    @Override public void onProviderDisabled(String provider) { if (!closed) leave(); }
    @Override public void onProviderEnabled(String provider) {}
    @Override public void onStatusChanged(String provider, int status, Bundle extras) {}

    private void poll() {
        reading = true;
        nextRead = now() + 5_000L;
        UUID local = lease;
        worker.execute(() -> {
            try {
                checkAccount();
                Clock response = new Clock();
                JSONObject data = ClubApi.world("", null, token, response);
                response.validate();
                if (!data.getBoolean("presence_enabled")) throw new ClubApi.Denied();
                JSONArray friends = data.getJSONArray("friends");
                boolean contactAllowed = false;
                for (int i = 0; i < friends.length(); i++) {
                    JSONObject item = friends.getJSONObject(i);
                    if (friend.id.toString().equals(item.getString("member_id"))
                            && friend.name.equals(item.getString("display_name").trim())) contactAllowed = true;
                }
                if (!contactAllowed) throw new ClubApi.Denied();
                JSONArray rows = data.getJSONArray("presence");
                JSONObject mine = null;
                for (int i = 0; i < rows.length(); i++) {
                    JSONObject item = rows.getJSONObject(i);
                    if (local.toString().equals(item.getString("id"))
                            && friend.id.toString().equals(item.getString("member_id"))) mine = item;
                }
                if (mine == null) throw new ClubApi.Denied();
                JSONObject current = mine;
                page.runOnUiThread(() -> receive(current, response));
            } catch (Exception error) { failed(error); }
        });
    }

    private void receive(JSONObject other, Clock response) {
        if (closed) return;
        reading = false;
        if (!visible()) { leave(); return; }
        try {
            long current = now();
            lastReply = current + 15_000L;
            if (other.isNull("latitude") || other.isNull("longitude") || other.isNull("observed_at")) {
                map.clearPeer();
                if (reciprocal) { finish("Η αμοιβαία κοινοποίηση διακόπηκε."); return; }
                contact.setText("Αναμονή για κοινή επιλογή και πρόσφατο σήμα και από τους δύο.");
                return;
            }
            double lat = other.getDouble("latitude"), lon = other.getDouble("longitude");
            long observed = response.deadline(time(other, "observed_at"));
            long limit = Math.min(Math.min(until, ownUntil),
                    Math.min(response.deadline(time(other, "expires_at")), observed + FRESH_MS));
            if (!coordinates(lat, lon) || observed > current + 3_000 || current >= limit || lastSent == 0) {
                leave(); return;
            }
            reciprocal = true;
            peerUntil = limit;
            map.peer(lat, lon, limit);
            String suffix = "";
            if (!other.isNull("speed_kph")) {
                double speedKph = other.getDouble("speed_kph");
                if (speedKph >= 0 && speedKph <= 400) suffix = " · " + Math.round(speedKph) + " χλμ./ώρα";
            }
            contact.setText("Αμοιβαία κοινοποίηση" + suffix);
            // Expiry must not depend on the next network round trip.
            timer.postDelayed(() -> {
                if (!closed && peerUntil == limit && now() >= limit) {
                    peerUntil = 0; map.clearPeer(); contact.setText("Αναμονή για πρόσφατο σήμα.");
                }
            }, Math.max(1, limit - now()));
        } catch (Exception malformed) { leave(); }
    }

    private void failed(Exception error) {
        page.runOnUiThread(() -> {
            if (closed) return;
            finish("Δεν επιβεβαιώθηκε η επικοινωνία με το FootVers.");
            if (error instanceof ClubApi.SessionExpired) page.failed(error);
        });
    }

    void leave() { finish("Η κοινοποίηση σταμάτησε στη συσκευή."); }

    private void finish(String reason) {
        if (closed) return;
        stop();
        if (page.isDestroyed() || page.isFinishing()) return;
        page.page("Κοινή τοποθεσία", world::open);
        page.paragraph(reason);
        page.paragraph("Τυχόν τελευταίο σήμα λήγει το αργότερο σε 30 δευτερόλεπτα.");
        page.button("Επιστροφή στον χάρτη", world::open);
    }

    private void block() {
        leave();
        page.confirm("Να αποκλειστεί ο χρήστης " + friend.label() + ";", () ->
                page.run(() -> ClubApi.json(ClubApi.NETWORK + "/members/" + friend.id + "/relationships",
                        "POST", new JSONObject().put("action", "block"), token).getBoolean("updated"), updated -> {
                    if (!updated) throw new ClubApi.Changed();
                    world.show(0, "Ο χρήστης αποκλείστηκε.");
                }));
    }

    void stop() {
        if (closed) return;
        closed = true;
        page.sharing = null;
        timer.removeCallbacksAndMessages(null);
        map.clearPrivate();
        contact.setText("");
        upload.cancel();
        try { if (manager != null) manager.removeUpdates(this); }
        catch (RuntimeException ignored) { /* All listeners also reject after close. */ }
        worker.shutdown();
        if (lease != null) release(lease);
    }

    private void release(UUID id) {
        // This request has no coordinates. Keep it independent of any blocked read or closing Activity.
        new Thread(() -> {
            try { WorldCatalog.revoke(id, token); }
            catch (Exception unavailable) { /* Bounded server lifetime. The next open reclaims this device's lease. */ }
        }, "FootVersRevoke").start();
    }
}
