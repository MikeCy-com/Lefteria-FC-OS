package cy.lefteria.footvers;

import android.app.Activity;
import android.content.ClipData;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ColorSpace;
import android.graphics.ImageDecoder;
import android.graphics.Rect;
import android.net.Uri;
import android.os.SystemClock;
import android.util.Base64;
import android.util.Base64OutputStream;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.time.Instant;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.UUID;
import java.util.function.BooleanSupplier;

import javax.net.ssl.HttpsURLConnection;

/** Local video preview and three-photo contributions have separate consent and lifetimes. */
final class WorldScans {
    static final int PICK = 547;
    private static final String[] FORMATS = {"image/jpeg", "image/png", "image/heic", "image/heif"};
    private final World world;
    private final CommunityActivity page;
    private volatile boolean cancelled;
    boolean picking;
    private boolean requesting, live;
    private boolean requestingVideo, openingVideo;
    private LiveScanController video;
    private ScanCamera camera;
    private Payload selection;
    private final List<TextView> details = new ArrayList<>();

    WorldScans(World world) { this.world = world; page = world.page; }

    private static final class Status {
        final boolean enabled, allowed, canReconstruct, canLocate;
        final List<UUID> ids = new ArrayList<>();
        final List<Instant> dates = new ArrayList<>();
        final List<String> stages = new ArrayList<>();
        final List<String> tiles = new ArrayList<>();
        final WorldCatalog.Clock clock;

        Status(JSONObject result, WorldCatalog.Clock clock) throws Exception {
            this.clock = clock;
            if (!(result.get("enabled") instanceof Boolean open) || !(result.get("can_submit") instanceof Boolean submit))
                throw new IOException();
            enabled = open;
            allowed = enabled && submit;
            canReconstruct = ScanProcessing.offered(allowed, result.opt("can_reconstruct"));
            canLocate = ScanProcessing.offered(canReconstruct, result.opt("can_locate"));
            JSONArray items = result.getJSONArray("items");
            if (items.length() > 2) throw new IOException();
            for (int i = 0; i < items.length(); i++) {
                JSONObject row = items.getJSONObject(i);
                UUID id = PostComments.uuid(row.get("id"));
                if (!"pending".equals(row.get("state")) || ids.contains(id)) throw new IOException();
                ids.add(id);
                dates.add(WorldCatalog.time(row, "created_at"));
                stages.add(ScanProcessing.label(row.isNull("reconstruction") ? null : row.get("reconstruction"),
                        row.isNull("point_count") ? null : row.get("point_count")));
                // The server filters owner tiles independently of the remaining upload quota.
                tiles.add(enabled && clock != null
                        ? ScanLocation.tile(row.opt("tile"), row.opt("reconstruction"), row.opt("registered")) : "");
            }
        }
    }

    private void check() throws ClubApi.Denied {
        if (cancelled || !page.sameAccount()) throw new ClubApi.Denied();
    }

    private Status status() throws Exception {
        check();
        WorldCatalog.Clock clock = new WorldCatalog.Clock();
        JSONObject data = ClubApi.world("/scans", null, page.token, clock);
        try { clock.validate(); }
        catch (IOException unavailable) { clock = null; } // Never block owner withdrawal on a missing clock.
        return new Status(data, clock);
    }

    void open() { show(""); }

    private void show(String message) {
        boolean history = "scans".equals(page.getIntent().getAction());
        page.page(history ? "Οι σαρώσεις μου" : "Σάρωση 4K", history ? null : world::open);
        page.worldView = true;
        page.scans = this;
        page.button("Ανανέωση", this::reload);
        page.run(this::status, status -> {
            check();
            page.fields.removeAllViews();
            world.heading("Λεμεσός · Τσίρειο");
            if (history) {
                page.paragraph("Εδώ μπορείς να αποσύρεις εκκρεμείς λήψεις, ακόμη κι αν δεν έχεις πλέον πρόσβαση στον χάρτη.");
                if (status.allowed) page.paragraph("Για νέα αποστολή επίλεξε «Σάρωση 4K» στον Χάρτη 3D.");
            } else if (status.allowed) {
                if (status.canLocate) {
                    page.paragraph("Δες την όψη μπροστά σου να σχηματίζεται σε 3D από ζωντανό βίντεο. Στη συσκευή σου, χωρίς εγγραφή ή αποστολή.");
                    Button videoMode = page.action("Ζωντανή σάρωση 3D", () -> setupVideo(""));
                    videoMode.setFilterTouchesWhenObscured(true);
                    videoMode.setBackgroundColor(CommunityActivity.GOLD);
                    videoMode.setTextColor(CommunityActivity.INK);
                    page.fields.addView(videoMode, -1, -2);
                    world.heading("Ξεχωριστή αποστολή 3 φωτογραφιών");
                }
                page.paragraph("Στείλε τρεις φωτογραφίες για ιδιωτικό έλεγχο. Η σκηνή δεν αλλάζει αυτόματα.");
                if (status.canLocate) {
                    page.paragraph("Στην περιοχή του Τσιρείου μπορείς να τραβήξεις τρεις νέες λήψεις με GPS για ιδιωτική αντιστοίχιση 3D.");
                    page.button("Σάρωση με θέση", () -> setupCamera(""));
                    world.heading("Φωτογραφίες χωρίς θέση");
                }
                if (status.canReconstruct)
                    page.paragraph("Οι φωτογραφίες από τη συλλογή στέλνονται χωρίς θέση. Μπορείς να ζητήσεις ιδιωτική ανακατασκευή 3D.");
                page.paragraph("1. Φωτογράφισε την ίδια εξωτερική όψη από τρία ασφαλή δημόσια σημεία. Μετακινήσου πλάγια από αριστερά προς τα δεξιά και κράτησε τις ίδιες λεπτομέρειες στο κάδρο. Χρησιμοποίησε σταθερό ζουμ.");
                page.paragraph("2. Απόφυγε πρόσωπα, παιδιά, πινακίδες οχημάτων και ιδιωτικούς χώρους.");
                page.paragraph("3. Επίλεξε τις τρεις λήψεις μαζί. Η εφαρμογή κόβει το κέντρο σε 16∶9 ή 9∶16 και αφαιρεί τα μεταδεδομένα. Χρειάζονται τουλάχιστον 3840 × 2160 ή 2160 × 3840 εικονοστοιχεία.");
                page.button("Επιλογή 3 φωτογραφιών", this::pick);
            } else page.paragraph(status.enabled
                    ? "Η αποστολή δεν είναι διαθέσιμη για τον λογαριασμό σου αυτή τη στιγμή."
                    : "Η πιλοτική συλλογή λήψεων είναι κλειστή.");
            page.paragraph("Νέες αποστολές μόνο για ενήλικες · έως 2 ανά 24ωρο, ακόμη και μετά από απόσυρση. Οι εκκρεμείς λήψεις λήγουν σε 24 ώρες.");
            world.heading("Οι εκκρεμείς αποστολές μου");
            if (status.ids.isEmpty()) page.paragraph("Δεν έχεις εκκρεμείς αποστολές.");
            for (int i = 0; i < status.ids.size(); i++) {
                UUID id = status.ids.get(i);
                String date = WorldCatalog.local(status.dates.get(i));
                String stage = status.stages.get(i);
                String end = WorldCatalog.local(status.dates.get(i).plusSeconds(86_400));
                LinearLayout card = world.card("Τσίρειο · 3 λήψεις", date,
                        (stage.isEmpty() ? "Ιδιωτικός έλεγχος σε αναμονή" : "Ιδιωτική ανακατασκευή 3D\n" + stage)
                                + "\nΛήξη · " + end);
                placement(card, status, i);
                card.addView(page.action("Απόσυρση λήψεων", () -> world.confirm(
                        "Να αποσυρθούν οι τρεις λήψεις;", date + "\nΘα διαγραφούν και τυχόν θέσεις ή αποτελέσματα ανακατασκευής.", () -> page.run(() -> {
                            check();
                            WorldCatalog.submit("/scans/withdraw", new JSONObject().put("id", id.toString()), page.token);
                            return true;
                        }, ignored -> new WorldScans(world).show("Οι λήψεις αποσύρθηκαν.")))));
            }
            page.button("Ανανέωση", this::reload);
            page.message(message);
        });
    }

    private void placement(LinearLayout card, Status status, int index) {
        String tile = status.tiles.get(index);
        if (tile.isEmpty() || !page.hasWindowFocus()) return;
        Instant created = status.dates.get(index);
        if (created.isAfter(status.clock.current())) return;
        long remaining = ScanLocation.detailDuration(status.enabled, SystemClock.elapsedRealtime(),
                status.clock.snapshotEnd(), status.clock.deadline(created.plusSeconds(86_400)));
        if (remaining == 0) return;
        TextView detail = page.label(tile, 15, CommunityActivity.GOLD);
        detail.setSaveEnabled(false);
        details.add(detail);
        card.addView(detail);
        page.timer.postDelayed(() -> {
            detail.setText("");
            card.removeView(detail);
            details.remove(detail);
        }, remaining);
    }

    private void clearDetails() {
        for (TextView detail : details) detail.setText("");
        details.clear();
    }

    void reload() { new WorldScans(world).open(); }

    boolean externalUi() { return picking || requesting; }

    void permissionResult() {
        if (cancelled || !requesting) return;
        requesting = false;
        if (!page.sameAccount()) { page.finish(); return; }
        // Permission results must never start capture or restore previous consent.
        String message = ScanCamera.permitted(page) ? "Οι άδειες δόθηκαν. Έλεγξε τις επιλογές πριν ξεκινήσεις."
                : "Χρειάζονται και οι δύο άδειες. Δοκίμασε ξανά ή έλεγξε τις ρυθμίσεις της εφαρμογής.";
        boolean forVideo = requestingVideo;
        requestingVideo = false;
        if (forVideo) setupVideo(message);
        else setupCamera(message);
    }

    private void permissions(boolean forVideo) {
        Button permissions = page.action("Άδεια κάμερας και ακριβούς θέσης", () -> {
            if (requesting || cancelled || !page.hasWindowFocus()) return;
            requesting = true;
            requestingVideo = forVideo;
            try { ScanCamera.request(page); }
            catch (RuntimeException unavailable) { permissionResult(); }
        });
        permissions.setFilterTouchesWhenObscured(true);
        page.fields.addView(permissions, -1, -2);
    }

    long videoDeadline() throws Exception {
        Status current = status();
        check();
        if (!current.canLocate || current.clock == null) return 0;
        return current.clock.snapshotEnd() * 1_000_000L;
    }

    private void setupVideo(String message) {
        if (cancelled || live || picking || requesting || openingVideo || video != null) return;
        clearDetails();
        page.fields.removeAllViews();
        page.scroll.scrollTo(0, 0);
        page.message(message);
        world.heading("Ζωντανή σάρωση 3D · Τσίρειο");
        page.paragraph("Η κάμερα δείχνει ζωντανά τα σημεία 3D. Το GPS ενημερώνει το κελί της κάμερας στον χάρτη. Το FootVers δεν καταγράφει βίντεο ή διαδρομή και δεν ανεβάζει λήψεις, θέσεις ή μοντέλα από αυτή τη λειτουργία.");
        page.paragraph("Η κάμερα ανοίγει μόλις το GPS επιβεβαιώσει ακριβή θέση στο Τσίρειο. Το τοπικό μοντέλο διαγράφεται με τη διακοπή, την έξοδο ή μετά από 3 λεπτά. Ο δημόσιος χάρτης δεν αλλάζει.");
        page.paragraph("Στάσου σε ασφαλές δημόσιο σημείο. Κίνησε αργά μόνο τη συσκευή. Απόφυγε πρόσωπα, παιδιά, πινακίδες και ιδιωτικούς χώρους.");
        world.heading("Google Play Services for AR");
        page.paragraph("Η λειτουργία χρησιμοποιεί τις Υπηρεσίες Google Play για AR (ARCore) της Google. Η συλλογή και η επεξεργασία δεδομένων από την Google διέπονται από την Πολιτική απορρήτου της Google.");
        page.button("Πολιτική απορρήτου της Google", () -> {
            String url = "https://policies.google.com/privacy?hl=el";
            try { page.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url))); }
            catch (RuntimeException unavailable) { page.message(url); }
        });
        if (!ScanCamera.permitted(page)) permissions(true);
        else {
            CheckBox adult = consent("Είμαι ενήλικος και συναινώ στη ζωντανή σάρωση 3D με την κάμερα στη συσκευή μου.");
            CheckBox position = consent("Επιτρέπω την ακριβή θέση GPS όσο είναι ανοιχτή η ζωντανή σάρωση.");
            Button start = page.action("Έναρξη βίντεο 3D", () -> {
                if (cancelled || openingVideo || video != null || !page.hasWindowFocus() ||
                        !adult.isChecked() || !position.isChecked()) return;
                if (!ScanCamera.permitted(page)) { setupVideo("Έλεγξε τις άδειες της εφαρμογής."); return; }
                openingVideo = true;
                page.run(this::videoDeadline, until -> {
                    if (until <= SystemClock.elapsedRealtimeNanos() || !page.sameAccount() || !page.hasWindowFocus()) {
                        stopCamera("Η πρόσβαση στη ζωντανή σάρωση δεν επιβεβαιώθηκε.");
                        return;
                    }
                    video = new LiveScanController(page, this, until);
                    openingVideo = false;
                    video.open();
                });
            });
            start.setEnabled(false);
            start.setFilterTouchesWhenObscured(true);
            adult.setOnCheckedChangeListener((box, on) -> start.setEnabled(on && position.isChecked()));
            position.setOnCheckedChangeListener((box, on) -> start.setEnabled(on && adult.isChecked()));
            page.fields.addView(start, -1, -2);
        }
        page.button("Επιστροφή στις σαρώσεις", this::reload);
    }

    private void setupCamera(String message) {
        if (cancelled || live || requesting || picking) return;
        clearDetails();
        page.fields.removeAllViews();
        page.scroll.scrollTo(0, 0);
        page.message(message);
        world.heading("Σάρωση με θέση · Τσίρειο");
        page.paragraph("Μόνο για ενήλικες. Χρησιμοποίησε την πίσω κάμερα 4K και ακριβή τοποθεσία σε ασφαλές δημόσιο σημείο. Απόφυγε πρόσωπα, παιδιά, πινακίδες και ιδιωτικούς χώρους.");
        page.paragraph("Διάλεξε τρία ασφαλή σημεία σε απαλό τόξο γύρω από την ίδια όψη. Μην κοιτάς την οθόνη περπατώντας. Στάσου για κάθε λήψη, κράτησε ίδια κλίση και ύψος και άφησε πάνω από το μισό κάδρο κοινό.");
        page.paragraph("Το GPS λειτουργεί μόνο όσο η κάμερα είναι ανοιχτή. Κρατάμε τη θέση της κάμερας σε κάθε λήψη με ακρίβεια έως 10 μ. Δεν καταγράφουμε διαδρομή.");
        page.paragraph("Θα ελέγξεις τις τρεις φωτογραφίες πριν σταλούν. Η ιδιωτική αντιστοίχιση στον χάρτη είναι εκτίμηση. Οι λήψεις, οι θέσεις και το αποτέλεσμα διαγράφονται με την απόσυρση ή σε 24 ώρες.");
        if (!ScanCamera.permitted(page)) permissions(false);
        else {
            CheckBox adult = consent("Είμαι ενήλικος και συναινώ στην ιδιωτική ανακατασκευή 3D.");
            CheckBox location = consent("Συναινώ στη χρήση της ακριβούς θέσης κάθε λήψης για αντιστοίχιση στον χάρτη του Τσιρείου.");
            Button start = page.action("Έναρξη σάρωσης", () -> {
                if (cancelled || live || !adult.isChecked() || !location.isChecked() || !page.hasWindowFocus()) return;
                if (!ScanCamera.permitted(page)) { setupCamera("Έλεγξε τις άδειες της εφαρμογής."); return; }
                live = true;
                page.run(this::status, status -> {
                    if (!status.canLocate || !page.hasWindowFocus() || !page.sameAccount() || !ScanCamera.permitted(page)) {
                        stopCamera("Η σάρωση με θέση δεν είναι πλέον διαθέσιμη.");
                        return;
                    }
                    camera = new ScanCamera(page, this);
                    camera.open();
                    if (!cancelled) monitor();
                });
            });
            start.setEnabled(false);
            start.setFilterTouchesWhenObscured(true);
            adult.setOnCheckedChangeListener((box, on) -> start.setEnabled(on && location.isChecked()));
            location.setOnCheckedChangeListener((box, on) -> start.setEnabled(on && adult.isChecked()));
            page.fields.addView(start, -1, -2);
        }
        page.button("Επιστροφή στις σαρώσεις", this::reload);
    }

    private CheckBox consent(String text) {
        CheckBox option = page.option(text, false);
        option.setSaveEnabled(false);
        option.setFilterTouchesWhenObscured(true);
        return option;
    }

    void lostFocus() {
        clearDetails();
        if (openingVideo || video != null) stopCamera("Η ζωντανή σάρωση έκλεισε και το μοντέλο διαγράφηκε.");
        else if (live) stopCamera("Η σάρωση έκλεισε και οι τοπικές λήψεις διαγράφηκαν.");
    }

    void stopCamera(String reason) {
        if (cancelled || page.scans != this) return;
        page.page("Σάρωση 4K", world::open);
        page.worldView = true;
        page.message(reason);
        page.button("Επιστροφή στις σαρώσεις", this::reload);
    }

    boolean cameraError(Exception error) {
        if (openingVideo || video != null) {
            stopCamera("Η ζωντανή σάρωση δεν ήταν διαθέσιμη. Έλεγξε τη σύνδεση και τις άδειες.");
            return true;
        }
        if (!live || error instanceof ClubApi.Denied) return false;
        if (error instanceof ClubApi.Changed || error instanceof ClubApi.Limited)
            stopCamera("Έλεγξε τις εκκρεμείς λήψεις και το όριο αποστολών.");
        else if (error instanceof ClubApi.InputError)
            stopCamera("Οι λήψεις ή οι θέσεις δεν έγιναν δεκτές. Ξεκίνησε νέα σάρωση.");
        else if (selection == null)
            stopCamera("Δεν μπορέσαμε να ελέγξουμε την πρόσβαση. Δοκίμασε ξανά.");
        else page.message("Δεν λάβαμε επιβεβαίωση. Έλεγξε τις εκκρεμείς λήψεις ή δοκίμασε ξανά με τις ίδιες.");
        return true;
    }

    private void monitor() {
        page.whenIdle(30_000, () -> {
            if (cancelled || !live) return;
            page.queue.execute(() -> {
                try {
                    if (status().canLocate && page.sameAccount()) {
                        page.runOnUiThread(() -> { if (!cancelled && live) monitor(); });
                        return;
                    }
                } catch (Exception unavailable) { /* Stop rather than trust the previous grant. */ }
                page.runOnUiThread(() -> stopCamera("Η πρόσβαση στη σάρωση δεν επιβεβαιώθηκε."));
            });
        });
    }

    private boolean fresh(ScanLocation positions) {
        long now = SystemClock.elapsedRealtimeNanos();
        return !cancelled && ScanCamera.permitted(page) && positions.fresh(now) &&
                positions.clockValid(now, System.currentTimeMillis());
    }

    private void expireReview(ScanLocation positions) {
        if (cancelled || !live) return;
        if (!fresh(positions)) stopCamera("Η θέση ή η άδεια έληξε. Ξεκίνησε νέα σάρωση.");
        else page.timer.postDelayed(() -> expireReview(positions), 1_000);
    }

    void reviewCamera(byte[][] frames, ScanLocation positions) {
        camera = null;
        selection = new Payload(frames, true, positions, () -> fresh(positions) && page.sameAccount());
        review(selection);
        expireReview(positions);
    }

    private void pick() {
        if (picking || cancelled || !page.sameAccount()) return;
        clearDetails();
        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                .setType("image/*").putExtra(Intent.EXTRA_MIME_TYPES, FORMATS)
                .putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
        page.fields.removeAllViews();
        page.paragraph("Επίλεξε τρεις φωτογραφίες. Δεν θα αποσταλούν χωρίς επιβεβαίωση.");
        picking = true;
        try { page.startActivityForResult(intent, PICK); }
        catch (RuntimeException unavailable) {
            picking = false;
            new WorldScans(world).show("Η επιλογή φωτογραφιών δεν είναι διαθέσιμη.");
        }
    }

    void result(int result, Intent data) {
        picking = false;
        if (!page.sameAccount() || cancelled) { page.finish(); return; }
        if (result != Activity.RESULT_OK || data == null) { reload(); return; }
        ClipData clips = data.getClipData();
        if (clips == null || clips.getItemCount() != 3) {
            new WorldScans(world).show("Επίλεξε ακριβώς τρεις διαφορετικές φωτογραφίες μαζί.");
            return;
        }
        Uri[] images = new Uri[3];
        HashSet<Uri> seen = new HashSet<>();
        for (int i = 0; i < images.length; i++) {
            Uri uri = clips.getItemAt(i).getUri();
            if (uri == null || !"content".equals(uri.getScheme()) || !seen.add(uri)) {
                new WorldScans(world).show("Χρειάζονται τρεις διαφορετικές φωτογραφίες.");
                return;
            }
            images[i] = uri;
        }
        page.button("Νέα επιλογή", this::reload);
        page.run(() -> {
            Status current = status();
            if (!current.allowed) return null;
            byte[][] frames = new byte[3][];
            for (int i = 0; i < frames.length; i++) {
                check();
                try { frames[i] = prepare(images[i]); }
                catch (Exception | OutOfMemoryError invalid) { throw new ClubApi.InputError(); }
                for (int j = 0; j < i; j++) if (Arrays.equals(frames[i], frames[j])) throw new ClubApi.InputError();
            }
            return new Payload(frames, current.canReconstruct, null, () -> !cancelled && page.sameAccount());
        }, batch -> {
            check();
            if (batch == null) { reload(); return; }
            selection = batch;
            review(batch);
        });
    }

    private byte[] prepare(Uri uri) throws Exception {
        return prepare(ImageDecoder.createSource(page.getContentResolver(), uri));
    }

    byte[] prepare(ImageDecoder.Source source) throws Exception {
        ScanFrame[] plan = new ScanFrame[1];
        Bitmap cropped = ImageDecoder.decodeBitmap(source, (decoder, info, ignored) -> {
            if (info.isAnimated() || !Arrays.asList(FORMATS).contains(info.getMimeType()))
                throw new IllegalArgumentException();
            ScanFrame frame;
            try { frame = new ScanFrame(info.getSize().getWidth(), info.getSize().getHeight()); }
            catch (IOException small) { throw new IllegalArgumentException(); }
            plan[0] = frame;
            decoder.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
            decoder.setTargetColorSpace(ColorSpace.get(ColorSpace.Named.SRGB));
            decoder.setTargetSize(frame.scaledWidth, frame.scaledHeight);
            int x = (frame.scaledWidth - frame.width) / 2;
            int y = (frame.scaledHeight - frame.height) / 2;
            decoder.setCrop(new Rect(x, y, x + frame.width, y + frame.height));
        });
        try {
            ScanFrame frame = plan[0];
            if (frame == null || cropped.getWidth() != frame.width || cropped.getHeight() != frame.height)
                throw new IOException();
            ByteArrayOutputStream jpeg = new ByteArrayOutputStream(1024 * 1024);
            for (int quality : new int[]{94, 90, 85, 79, 72}) {
                if (cancelled) throw new IOException();
                jpeg.reset();
                if (!cropped.compress(Bitmap.CompressFormat.JPEG, quality, jpeg)) throw new IOException();
                if (jpeg.size() > ScanFrame.MAX_BYTES) continue;
                return frame.clean(jpeg.toByteArray());
            }
            throw new IOException();
        } finally { cropped.recycle(); }
    }

    private void review(Payload batch) {
        page.fields.removeAllViews();
        world.heading("Έλεγχος λήψεων · Τσίρειο");
        if (live) page.paragraph("Οι θέσεις βοηθούν στην εκτίμηση της περιοχής. Μπορεί να προκύψει μόνο σχετικό 3D. Ο δημόσιος χάρτης δεν αλλάζει.");
        page.paragraph("Δες την τελική περικοπή. Αν εμφανίζεται πρόσωπο, πινακίδα ή ιδιωτικός χώρος, άλλαξε τις φωτογραφίες.");
        for (int i = 0; i < 3; i++) {
            byte[] photo = batch.frames[i];
            BitmapFactory.Options options = new BitmapFactory.Options();
            options.inSampleSize = 4;
            Bitmap preview = BitmapFactory.decodeByteArray(photo, 0, photo.length, options);
            if (preview == null) { reload(); return; }
            ImageView image = new ImageView(page);
            image.setContentDescription("Λήψη " + (i + 1) + " από 3");
            image.setAdjustViewBounds(true);
            image.setMaxHeight(page.dp(310));
            image.setScaleType(ImageView.ScaleType.FIT_CENTER);
            image.setImageBitmap(preview);
            page.fields.addView(image, -1, -2);
            page.paragraph((i + 1) + " / 3 · " + (preview.getWidth() > preview.getHeight()
                    ? "3840 × 2160" : "2160 × 3840") + (live
                    ? " · GPS ±" + batch.positions.accuracy(i) + " μ." : " · JPEG"));
        }
        page.button(live ? "Ακύρωση και διαγραφή λήψεων" : "Άλλες φωτογραφίες", this::reload);
        CheckBox consent = consent(live
                ? "Έχω δικαίωμα να διαθέσω τις λήψεις. Επιβεβαιώνω την αποστολή των τριών φωτογραφιών και των ακριβών θέσεών τους για ιδιωτική αντιστοίχιση 3D έως 24 ώρες."
                : "Είμαι ενήλικος, έχω δικαίωμα να διαθέσω τις λήψεις και συναινώ να σταλούν για ιδιωτικό έλεγχο του Τσιρείου για έως 24 ώρες.");
        CheckBox reconstruction;
        if (batch.offered && !live) {
            world.heading("Ιδιωτική ανακατασκευή 3D");
            page.paragraph("Προαιρετικά, το FootVers μπορεί να αναζητήσει κοινές λεπτομέρειες στις λήψεις και να υπολογίσει σημεία σε σχετική κλίμακα. Οι λήψεις μπορεί να μην επαρκούν. Ο χάρτης δεν αλλάζει.");
            reconstruction = consent("Συναινώ στην αυτόματη ανακατασκευή 3D. Το αποτέλεσμα μένει ιδιωτικό έως τη λήξη των λήψεων σε 24 ώρες ή την απόσυρσή τους και δεν δημοσιεύεται.");
        } else reconstruction = null;
        Button send = page.action(live ? "Αποστολή λήψεων και θέσεων για 3D" : "Αποστολή για έλεγχο", () -> {
            if (!consent.isChecked() || selection != batch || cancelled || !page.hasWindowFocus()) return;
            boolean optedIn = live || reconstruction != null && reconstruction.isChecked();
            if (!batch.choice.confirm(optedIn)) {
                page.message("Η προηγούμενη αποστολή είχε άλλη επιλογή. Έλεγξε πρώτα τις εκκρεμείς λήψεις σου.");
                return;
            }
            page.run(() -> {
                Status fresh = status();
                if (!batch.choice.allowed(fresh.allowed, fresh.canReconstruct) ||
                        batch.positions != null && (!fresh.canLocate || !fresh(batch.positions))) return false;
                check();
                ClubApi.submitScan(batch, page.token);
                return true;
            }, done -> new WorldScans(world).show(done ? (optedIn ? "Ζήτησες ιδιωτική ανακατασκευή 3D." : "Οι λήψεις στάλθηκαν για έλεγχο.")
                    : "Η αποστολή δεν είναι πλέον διαθέσιμη. Έλεγξε τις εκκρεμείς λήψεις."));
        });
        if (reconstruction != null) reconstruction.setOnCheckedChangeListener((box, checked) ->
                send.setText(checked ? "Αποστολή για έλεγχο και ανακατασκευή 3D" : "Αποστολή για έλεγχο"));
        send.setEnabled(false);
        send.setFilterTouchesWhenObscured(true);
        consent.setOnCheckedChangeListener((box, checked) -> send.setEnabled(checked));
        page.fields.addView(send, -1, -2);
        page.button("Έλεγχος εκκρεμών αποστολών", this::reload);
        page.scroll.scrollTo(0, 0);
    }

    void cancel() {
        clearDetails();
        cancelled = true;
        openingVideo = false;
        if (video != null) video.close();
        video = null;
        live = false;
        if (camera != null) camera.close();
        camera = null;
        if (selection != null) selection.cancel();
        selection = null;
    }

    /** Stream padded base64 once instead of retaining a second 12 MiB JSON document. */
    static final class Payload {
        private final ScanProcessing.Choice choice;
        private final boolean offered;
        private final byte[][] frames;
        private final ScanLocation positions;
        private final BooleanSupplier active;
        private volatile boolean closed;
        volatile HttpsURLConnection sending;

        Payload(byte[][] frames, boolean offered, ScanLocation positions, BooleanSupplier active) {
            this.frames = frames;
            this.positions = positions;
            this.offered = offered;
            choice = new ScanProcessing.Choice(offered, positions);
            this.active = active;
        }

        void cancel() {
            closed = true;
            if (positions != null) positions.clear();
            for (byte[] photo : frames) Arrays.fill(photo, (byte) 0);
            HttpsURLConnection current = sending;
            if (current != null) new Thread(() -> {
                try { current.disconnect(); } catch (RuntimeException ignored) {}
            }, "FootVersScanDisconnect").start();
        }

        void write(HttpsURLConnection http) throws IOException {
            sending = http;
            if (closed || frames.length != 3 || !active.getAsBoolean()) throw new IOException();
            byte[] prefix = choice.prefix(SystemClock.elapsedRealtimeNanos());
            int length = prefix.length + 10; // six quotes, two commas, closing array and object
            for (byte[] frame : frames) {
                if (frame.length == 0 || frame.length > ScanFrame.MAX_BYTES) throw new IOException();
                length += 4 * ((frame.length + 2) / 3);
            }
            http.setDoOutput(true);
            http.setRequestProperty("Content-Type", "application/json");
            http.setFixedLengthStreamingMode(length);
            try (OutputStream out = http.getOutputStream()) {
                if (closed || !active.getAsBoolean()) throw new IOException();
                out.write(prefix);
                for (int i = 0; i < frames.length; i++) {
                    if (closed || !active.getAsBoolean()) throw new IOException();
                    if (i > 0) out.write(',');
                    out.write('"');
                    try (Base64OutputStream encoded = new Base64OutputStream(out, Base64.NO_WRAP | Base64.NO_CLOSE)) {
                        for (int j = 0; j < frames[i].length; j += 32768) {
                            if (closed) throw new IOException();
                            encoded.write(frames[i], j, Math.min(32768, frames[i].length - j));
                        }
                    }
                    out.write('"');
                }
                if (closed || !active.getAsBoolean()) throw new IOException();
                out.write(']');
                out.write('}');
            } finally { Arrays.fill(prefix, (byte) 0); }
        }
    }
}
