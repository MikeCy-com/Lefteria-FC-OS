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
import android.util.Base64;
import android.util.Base64OutputStream;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.ImageView;
import android.widget.LinearLayout;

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

/** One deliberate three-frame contribution. No camera, location, library-wide grant or background job. */
final class WorldScans {
    static final int PICK = 547;
    private static final String[] FORMATS = {"image/jpeg", "image/png", "image/heic", "image/heif"};
    private final World world;
    private final CommunityActivity page;
    private volatile boolean cancelled;
    boolean picking;
    private Payload selection;

    WorldScans(World world) { this.world = world; page = world.page; }

    private static final class Status {
        final boolean enabled, allowed, canReconstruct;
        final List<UUID> ids = new ArrayList<>();
        final List<Instant> dates = new ArrayList<>();
        final List<String> stages = new ArrayList<>();

        Status(JSONObject result) throws Exception {
            if (!(result.get("enabled") instanceof Boolean open) || !(result.get("can_submit") instanceof Boolean submit))
                throw new IOException();
            enabled = open;
            allowed = enabled && submit;
            canReconstruct = ScanProcessing.offered(allowed, result.opt("can_reconstruct"));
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
            }
        }
    }

    private void check() throws ClubApi.Denied {
        if (cancelled || !page.sameAccount()) throw new ClubApi.Denied();
    }

    private Status status() throws Exception {
        check();
        return new Status(ClubApi.world("/scans", null, page.token, null));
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
                page.paragraph("Στείλε τρεις φωτογραφίες για ιδιωτικό έλεγχο. Η σκηνή δεν αλλάζει αυτόματα.");
                if (status.canReconstruct)
                    page.paragraph("Προαιρετικά, στο επόμενο βήμα μπορείς να ζητήσεις ιδιωτική ανακατασκευή 3D.");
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
                card.addView(page.action("Απόσυρση λήψεων", () -> world.confirm(
                        "Να αποσυρθούν οι τρεις λήψεις;", date + "\nΘα διαγραφεί και τυχόν αποτέλεσμα ανακατασκευής.", () -> page.run(() -> {
                            check();
                            WorldCatalog.submit("/scans/withdraw", new JSONObject().put("id", id.toString()), page.token);
                            return true;
                        }, ignored -> new WorldScans(world).show("Οι λήψεις αποσύρθηκαν.")))));
            }
            page.button("Ανανέωση", this::reload);
            page.message(message);
        });
    }

    void reload() { new WorldScans(world).open(); }

    private void pick() {
        if (picking || cancelled || !page.sameAccount()) return;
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
            return new Payload(frames, current.canReconstruct, () -> !cancelled && page.sameAccount());
        }, batch -> {
            check();
            if (batch == null) { reload(); return; }
            selection = batch;
            review(batch);
        });
    }

    private byte[] prepare(Uri uri) throws Exception {
        ScanFrame[] plan = new ScanFrame[1];
        ImageDecoder.Source source = ImageDecoder.createSource(page.getContentResolver(), uri);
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
                    ? "3840 × 2160" : "2160 × 3840") + " · JPEG");
        }
        page.button("Άλλες φωτογραφίες", this::reload);
        CheckBox consent = page.option("Είμαι ενήλικος, έχω δικαίωμα να διαθέσω τις λήψεις και συναινώ να σταλούν για ιδιωτικό έλεγχο του Τσιρείου για έως 24 ώρες.", false);
        consent.setSaveEnabled(false);
        consent.setFilterTouchesWhenObscured(true);
        CheckBox reconstruction;
        if (batch.offered) {
            world.heading("Ιδιωτική ανακατασκευή 3D");
            page.paragraph("Προαιρετικά, το FootVers μπορεί να αναζητήσει κοινές λεπτομέρειες στις λήψεις και να υπολογίσει σημεία σε σχετική κλίμακα. Οι λήψεις μπορεί να μην επαρκούν. Ο χάρτης δεν αλλάζει.");
            reconstruction = page.option("Συναινώ στην αυτόματη ανακατασκευή 3D. Το αποτέλεσμα μένει ιδιωτικό έως τη λήξη των λήψεων σε 24 ώρες ή την απόσυρσή τους και δεν δημοσιεύεται.", false);
            reconstruction.setSaveEnabled(false);
            reconstruction.setFilterTouchesWhenObscured(true);
        } else reconstruction = null;
        Button send = page.action("Αποστολή για έλεγχο", () -> {
            if (!consent.isChecked() || selection != batch || cancelled || !page.hasWindowFocus()) return;
            boolean optedIn = reconstruction != null && reconstruction.isChecked();
            if (!batch.choice.confirm(optedIn)) {
                page.message("Η προηγούμενη αποστολή είχε άλλη επιλογή. Έλεγξε πρώτα τις εκκρεμείς λήψεις σου.");
                return;
            }
            page.run(() -> {
                Status fresh = status();
                if (!batch.choice.allowed(fresh.allowed, fresh.canReconstruct)) return false;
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
        cancelled = true;
        if (selection != null) selection.cancel();
        selection = null;
    }

    /** Stream padded base64 once instead of retaining a second 12 MiB JSON document. */
    static final class Payload {
        private final ScanProcessing.Choice choice;
        private final boolean offered;
        private final byte[][] frames;
        private final BooleanSupplier active;
        private volatile boolean closed;
        volatile HttpsURLConnection sending;

        Payload(byte[][] frames, boolean offered, BooleanSupplier active) {
            this.frames = frames;
            this.offered = offered;
            choice = new ScanProcessing.Choice(offered);
            this.active = active;
        }

        void cancel() {
            closed = true;
            HttpsURLConnection current = sending;
            if (current != null) new Thread(() -> {
                try { current.disconnect(); } catch (RuntimeException ignored) {}
            }, "FootVersScanDisconnect").start();
        }

        void write(HttpsURLConnection http) throws IOException {
            sending = http;
            if (closed || frames.length != 3 || !active.getAsBoolean()) throw new IOException();
            byte[] prefix = choice.prefix();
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
            }
        }
    }
}
