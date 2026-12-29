package cy.lefteria.footvers;

import android.Manifest;
import android.content.pm.PackageManager;
import android.graphics.ImageDecoder;
import android.graphics.ImageFormat;
import android.graphics.Matrix;
import android.graphics.SurfaceTexture;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureFailure;
import android.hardware.camera2.CaptureRequest;
import android.hardware.camera2.CaptureResult;
import android.hardware.camera2.TotalCaptureResult;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.media.Image;
import android.media.ImageReader;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Size;
import android.view.Gravity;
import android.view.Surface;
import android.view.TextureView;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.nio.ByteBuffer;
import java.util.Arrays;

import static android.os.SystemClock.elapsedRealtimeNanos;
import static cy.lefteria.footvers.ScanLocation.Reading;

/** One rear camera, one outstanding still, GPS only while this foreground view is active.
 * All device callbacks run on the main looper. Pixel decoding runs on the activity queue. */
final class ScanCamera implements LocationListener, TextureView.SurfaceTextureListener {
    static final int REQUEST = 548;
    private static final String ERROR = "Η λήψη 4K με επιβεβαιωμένο χρόνο έκθεσης δεν είναι διαθέσιμη. Έλεγξε την κάμερα και δοκίμασε ξανά.";
    private static final String GPS = "Χρειάζεται ενεργό GPS και άδεια ακριβούς τοποθεσίας κατά τη χρήση.";
    private final CommunityActivity page;
    private final WorldScans scans;
    // Keep device callbacks separate from the page timer so late camera opens can still close.
    private final Handler main = new Handler(Looper.getMainLooper());
    private final LocationManager gps;
    private final TextureView preview;
    private final TextView quality;
    private final Button shutter;
    private final ScanLocation positions = new ScanLocation(elapsedRealtimeNanos(), System.currentTimeMillis());
    private byte[][] frames = new byte[3][];
    private CameraDevice camera;
    private CameraCaptureSession session;
    private ImageReader reader;
    private Surface surface;
    private Size stream;
    private int rotation, orientation;
    private Reading latest;
    private Shot shot;
    private volatile boolean closed;
    private long deadline;
    private boolean visible;

    static boolean permitted(CommunityActivity page) {
        return page.checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED &&
                page.checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED;
    }

    static void request(CommunityActivity page) {
        page.requestPermissions(new String[]{Manifest.permission.CAMERA, Manifest.permission.ACCESS_COARSE_LOCATION,
                Manifest.permission.ACCESS_FINE_LOCATION}, REQUEST);
    }

    ScanCamera(CommunityActivity page, WorldScans scans) {
        this.page = page;
        this.scans = scans;
        gps = page.getSystemService(LocationManager.class);
        preview = new TextureView(page);
        preview.setContentDescription("Προεπισκόπηση πίσω κάμερας");
        quality = page.label("", 15, CommunityActivity.WHITE);
        quality.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        shutter = page.action("Λήψη 1 από 3", this::take);
        shutter.setEnabled(false);
        shutter.setFilterTouchesWhenObscured(true);
    }

    void open() {
        page.fields.removeAllViews();
        page.scroll.scrollTo(0, 0);
        page.title.setText("Σάρωση με θέση");
        try {
            if (!permitted(page) || gps == null || !gps.isProviderEnabled(LocationManager.GPS_PROVIDER)) {
                fail(GPS);
                return;
            }
            CameraManager manager = page.getSystemService(CameraManager.class);
            String id = choose(manager);
            if (id == null) { fail(ERROR); return; }
            page.fields.addView(preview, new LinearLayout.LayoutParams(-1, page.dp(240)));
            preview.setSurfaceTextureListener(this);
            page.fields.addView(quality, -1, -2);
            page.fields.addView(shutter, -1, -2);
            page.button("Ακύρωση σάρωσης", scans::reload);
            page.paragraph("Τρία ασφαλή σημεία σε απαλό τόξο μέσα σε 3 λεπτά. Στάσου πριν από κάθε λήψη. Κράτησε ίδια κλίση και ύψος, με πάνω από το μισό κάδρο κοινό.");
            deadline = SystemClock.elapsedRealtime() + 15_000;
            gps.requestLocationUpdates(LocationManager.GPS_PROVIDER, 1000, 0, this, main.getLooper());
            manager.openCamera(id, new CameraDevice.StateCallback() {
                @Override public void onOpened(CameraDevice device) {
                    if (closed) { device.close(); return; }
                    camera = device;
                    configure();
                }
                @Override public void onDisconnected(CameraDevice device) { device.close(); fail(ERROR); }
                @Override public void onError(CameraDevice device, int code) { device.close(); fail(ERROR); }
            }, main);
            tick();
        } catch (CameraAccessException | RuntimeException unavailable) { fail(ERROR); }
    }

    private String choose(CameraManager manager) throws CameraAccessException {
        for (String id : manager.getCameraIdList()) {
            CameraCharacteristics info = manager.getCameraCharacteristics(id);
            if (!Integer.valueOf(CameraCharacteristics.LENS_FACING_BACK).equals(info.get(CameraCharacteristics.LENS_FACING)) ||
                    !Integer.valueOf(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME)
                            .equals(info.get(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE))) continue;
            StreamConfigurationMap map = info.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
            Integer sensor = info.get(CameraCharacteristics.SENSOR_ORIENTATION);
            if (map == null || sensor == null) continue;
            Size[] sizes = map.getOutputSizes(ImageFormat.JPEG);
            Size[] views = map.getOutputSizes(SurfaceTexture.class);
            if (sizes == null || views == null) continue;
            Size jpeg = null;
            for (Size size : sizes) {
                int w = size.getWidth(), h = size.getHeight();
                if (w >= 3840 && h >= 2160 && (long) w * h <= 24_000_000L &&
                        (jpeg == null || w * h < jpeg.getWidth() * jpeg.getHeight())) jpeg = size;
            }
            if (jpeg == null) continue;
            Size best = null;
            for (Size size : views) {
                if (size.getWidth() > 1920 || size.getHeight() > 1080) continue;
                if (best == null || score(size) < score(best)) best = size;
            }
            if (best == null) continue;
            stream = best;
            rotation = page.getWindowManager().getDefaultDisplay().getRotation();
            orientation = (sensor + 360 - rotation * 90) % 360;
            reader = ImageReader.newInstance(jpeg.getWidth(), jpeg.getHeight(), ImageFormat.JPEG, 2);
            reader.setOnImageAvailableListener(this::receive, main);
            return id;
        }
        return null;
    }

    private static double score(Size size) {
        return Math.abs(size.getWidth() / (double) size.getHeight() - 16. / 9) * 10000
                + Math.abs(size.getWidth() - 1280);
    }

    private void configure() {
        if (closed || camera == null || !preview.isAvailable() || surface != null) return;
        try {
            SurfaceTexture texture = preview.getSurfaceTexture();
            texture.setDefaultBufferSize(stream.getWidth(), stream.getHeight());
            surface = new Surface(texture);
            camera.createCaptureSession(Arrays.asList(surface, reader.getSurface()), new CameraCaptureSession.StateCallback() {
                @Override public void onConfigured(CameraCaptureSession current) {
                    if (closed) { current.close(); return; }
                    session = current;
                    try {
                        CaptureRequest.Builder request = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
                        request.addTarget(surface);
                        current.setRepeatingRequest(request.build(), null, main);
                    } catch (CameraAccessException | RuntimeException unavailable) { fail(ERROR); }
                }
                @Override public void onConfigureFailed(CameraCaptureSession current) { current.close(); fail(ERROR); }
            }, main);
        } catch (CameraAccessException | RuntimeException unavailable) { fail(ERROR); }
    }

    private void fit(int width, int height) {
        if (closed || width <= 0 || height <= 0) return;
        boolean portrait = orientation % 180 != 0;
        float ratio = portrait ? 9f / 16 : 16f / 9;
        int available = page.fields.getWidth() - page.fields.getPaddingLeft() - page.fields.getPaddingRight();
        int h = Math.min(Math.round(available / ratio), Math.max(page.dp(168), page.scroll.getHeight() - page.dp(218)));
        int w = Math.round(h * ratio);
        if (width != w || height != h) {
            LinearLayout.LayoutParams box = new LinearLayout.LayoutParams(w, h);
            box.gravity = Gravity.CENTER_HORIZONTAL;
            preview.setLayoutParams(box);
        }
        float bw = portrait ? stream.getHeight() : stream.getWidth();
        float bh = portrait ? stream.getWidth() : stream.getHeight();
        float scale = Math.max(w / bw, h / bh);
        Matrix matrix = new Matrix();
        boolean turn = (rotation & 1) != 0;
        matrix.setScale(scale * (turn ? bh : bw) / w, scale * (turn ? bw : bh) / h, w / 2f, h / 2f);
        matrix.postRotate(-rotation * 90f, w / 2f, h / 2f);
        preview.setTransform(matrix);
    }

    @Override public void onSurfaceTextureAvailable(SurfaceTexture texture, int w, int h) { fit(w, h); configure(); }
    @Override public void onSurfaceTextureSizeChanged(SurfaceTexture texture, int w, int h) { fit(w, h); }
    @Override public boolean onSurfaceTextureDestroyed(SurfaceTexture texture) { fail(ERROR); return true; }
    @Override public void onSurfaceTextureUpdated(SurfaceTexture texture) { visible = true; }

    @Override public void onLocationChanged(Location location) {
        if (closed || positions.count() == 3) return;
        long time = location.getElapsedRealtimeNanos();
        if (latest != null && latest.time() > time) return;
        if (!LocationManager.GPS_PROVIDER.equals(location.getProvider()) ||
                (Build.VERSION.SDK_INT >= 31 ? location.isMock() : location.isFromMockProvider()) ||
                !location.hasAccuracy() || time > elapsedRealtimeNanos() || !positions.clockValid(time, location.getTime())) {
            latest = null;
        } else {
            latest = new Reading(location.getLatitude(), location.getLongitude(), location.getAccuracy(), time);
        }
        if (shot != null && shot.shutter != 0 && time <= shot.shutter) shot.fix = latest;
        update();
    }

    @Override public void onProviderDisabled(String provider) { fail(GPS); }
    @Override public void onProviderEnabled(String provider) {}
    @Override public void onStatusChanged(String provider, int status, Bundle extras) {}

    private void tick() {
        if (closed) return;
        long now = elapsedRealtimeNanos();
        if (!permitted(page) || !page.hasWindowFocus()) { fail(GPS); return; }
        if (!positions.clockValid(now, System.currentTimeMillis()) ||
                !positions.capturing(now) && positions.count() < 3) {
            fail("Ο διαθέσιμος χρόνος έληξε. Ξεκίνησε νέα σάρωση.");
            return;
        }
        if (preview.getDisplay() == null || rotation != preview.getDisplay().getRotation() ||
                ((!visible || shot != null) && SystemClock.elapsedRealtime() > deadline)) { fail(ERROR); return; }
        update();
        main.postDelayed(this::tick, 500);
    }

    private void update() {
        long now = elapsedRealtimeNanos();
        ScanLocation.Signal signal = positions.signal(latest, now);
        String text = !visible ? "Άνοιγμα κάμερας…" : shot != null ? "Έλεγχος λήψης…" : switch (signal) {
            case WAIT -> "Αναμονή νέου σήματος GPS…";
            case INACCURATE -> "Το GPS χρειάζεται ακρίβεια 10 μ. ή καλύτερη.";
            case FAR -> "Μείνε έως 100 μ. από κάθε προηγούμενη λήψη.";
            case OUTSIDE -> "Η θέση πρέπει να βρίσκεται μέσα στην περιοχή του Τσιρείου.";
            case READY -> {
                ScanLocation.Spacing spacing = positions.spacing(latest);
                String hint = switch (spacing) {
                    case FIRST -> "Στάσου στο πρώτο ασφαλές σημείο του τόξου.";
                    case SUITABLE -> "Καλή απόσταση για εκτίμηση θέσης.";
                    case CLOSE, LINE -> (spacing == ScanLocation.Spacing.CLOSE
                            ? "Πολύ κοντινά σημεία." : "Σημεία σχεδόν σε ευθεία.")
                            + " Πιθανό μόνο σχετικό 3D. Αν είναι ασφαλές, διάλεξε άλλη θέση.";
                };
                yield "GPS · ακρίβεια ±" + (int) Math.ceil(latest.accuracy()) + " μ.\n" + hint;
            }
        };
        if (!quality.getText().toString().equals(text)) quality.setText(text);
        shutter.setEnabled(visible && session != null && shot == null && signal == ScanLocation.Signal.READY);
    }

    private static final class Shot {
        final long requested = elapsedRealtimeNanos();
        Reading fix;
        long shutter, sensor, jpeg;
        byte[] raw;
    }

    private void take() {
        if (closed || shot != null || session == null || !visible) return;
        if (!page.hasWindowFocus() || !permitted(page) || !page.sameAccount()) { fail(GPS); return; }
        if (positions.signal(latest, elapsedRealtimeNanos()) != ScanLocation.Signal.READY) { update(); return; }
        try {
            CaptureRequest.Builder capture = camera.createCaptureRequest(CameraDevice.TEMPLATE_STILL_CAPTURE);
            capture.addTarget(reader.getSurface());
            capture.set(CaptureRequest.JPEG_ORIENTATION, orientation);
            Shot pending = new Shot();
            shot = pending;
            deadline = SystemClock.elapsedRealtime() + 20_000;
            page.message("");
            update();
            session.capture(capture.build(), new CameraCaptureSession.CaptureCallback() {
                @Override public void onCaptureStarted(CameraCaptureSession current, CaptureRequest request,
                                                       long timestamp, long frameNumber) {
                    if (closed || shot != pending) return;
                    pending.shutter = timestamp;
                    pending.fix = latest;
                    pair(pending);
                }
                @Override public void onCaptureCompleted(CameraCaptureSession current, CaptureRequest request,
                                                         TotalCaptureResult result) {
                    if (closed || shot != pending) return;
                    Long sensor = result.get(CaptureResult.SENSOR_TIMESTAMP);
                    if (sensor == null || sensor <= 0) { fail(ERROR); return; }
                    pending.sensor = sensor;
                    pair(pending);
                }
                @Override public void onCaptureFailed(CameraCaptureSession current, CaptureRequest request,
                                                       CaptureFailure failure) { if (shot == pending) fail(ERROR); }
            }, main);
        } catch (CameraAccessException | RuntimeException unavailable) { fail(ERROR); }
    }

    private void receive(ImageReader source) {
        if (closed) return;
        try (Image image = source.acquireNextImage()) {
            if (image == null) return;
            if (shot == null || shot.jpeg != 0 || image.getTimestamp() <= 0) { fail(ERROR); return; }
            ByteBuffer data = image.getPlanes()[0].getBuffer();
            if (data.remaining() <= 0 || data.remaining() > 24 * 1024 * 1024) { fail(ERROR); return; }
            shot.jpeg = image.getTimestamp();
            shot.raw = new byte[data.remaining()];
            data.get(shot.raw);
            pair(shot);
        } catch (RuntimeException | OutOfMemoryError unavailable) { fail(ERROR); }
    }

    private void pair(Shot pending) {
        if (pending.raw == null || pending.sensor == 0 || pending.shutter == 0) return;
        byte[] data = pending.raw;
        pending.raw = null;
        boolean accepted = positions.append(pending.fix, pending.requested, pending.shutter, pending.sensor,
                pending.jpeg, elapsedRealtimeNanos());
        pending.fix = null;
        if (!accepted) {
            Arrays.fill(data, (byte) 0);
            shot = null;
            page.message("Η θέση δεν επιβεβαιώθηκε τη στιγμή της λήψης. Δοκίμασε ξανά.");
            update();
            return;
        }
        if (positions.count() == 3) stopGps();
        page.queue.execute(() -> {
            try {
                if (closed) return;
                byte[] clean = scans.prepare(ImageDecoder.createSource(ByteBuffer.wrap(data)));
                main.post(() -> accept(clean));
            } catch (Exception | OutOfMemoryError invalid) {
                main.post(() -> fail("Η λήψη δεν μετατράπηκε σε 4K JPEG. Δοκίμασε ξανά."));
            } finally { Arrays.fill(data, (byte) 0); }
        });
    }

    private void accept(byte[] photo) {
        if (closed || !permitted(page) || !page.hasWindowFocus() || !page.sameAccount()) {
            Arrays.fill(photo, (byte) 0);
            fail(GPS);
            return;
        }
        int index = positions.count() - 1;
        for (int i = 0; i < index; i++) {
            if (Arrays.equals(photo, frames[i])) {
                Arrays.fill(photo, (byte) 0);
                fail("Χρειάζονται τρεις διαφορετικές λήψεις. Ξεκίνησε ξανά.");
                return;
            }
        }
        frames[index] = photo;
        shot = null;
        if (index == 2) {
            byte[][] batch = frames;
            frames = null; // Ownership of frames and positions moves to the review screen.
            close();
            scans.reviewCamera(batch, positions);
        } else {
            shutter.setText("Λήψη " + (index + 2) + " από 3");
            page.message("Κοίτα την οθόνη μόνο αφού σταματήσεις σε ασφαλές σημείο.");
            update();
        }
    }

    private void fail(String message) { if (!closed) scans.stopCamera(message); }

    private void stopGps() {
        if (gps != null) try { gps.removeUpdates(this); } catch (RuntimeException ignored) {}
        latest = null;
    }

    void close() {
        if (closed) return;
        closed = true;
        preview.setSurfaceTextureListener(null);
        stopGps();
        if (session != null) session.close();
        if (camera != null) camera.close();
        if (reader != null) reader.close();
        if (surface != null) surface.release();
        if (shot != null) {
            shot.fix = null;
            if (shot.raw != null) Arrays.fill(shot.raw, (byte) 0);
        }
        shot = null;
        if (frames != null) {
            for (byte[] photo : frames) if (photo != null) Arrays.fill(photo, (byte) 0);
            positions.clear();
        }
    }
}
