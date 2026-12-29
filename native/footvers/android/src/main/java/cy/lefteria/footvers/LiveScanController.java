package cy.lefteria.footvers;

import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraManager;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.opengl.GLSurfaceView;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.view.View;

import com.google.ar.core.ArCoreApk;
import com.google.ar.core.Config;
import com.google.ar.core.Session;

import static android.os.SystemClock.elapsedRealtimeNanos;
import static cy.lefteria.footvers.LiveScanAccess.End;
import static cy.lefteria.footvers.LiveScanAccess.SECOND;

/** The local camera route only obtains a short-lived access deadline from WorldScans.
 * No recording, upload payload, shared location or AR cloud session. */
final class LiveScanController implements LiveScanRenderer.Host, LocationListener {
    private static final String UNSUPPORTED = "Για ζωντανή σάρωση χρειάζονται συμβατή κάμερα και ενημερωμένες Υπηρεσίες Google Play για AR. Μπορείς να επιλέξεις τις τρεις φωτογραφίες.";
    private static final String CAMERA = "Η ζωντανή κάμερα δεν είναι διαθέσιμη. Κλείσε τυχόν άλλη εφαρμογή κάμερας και δοκίμασε ξανά.";
    private static final String LOCATION = "Χρειάζεται πρόσφατο, ακριβές GPS στο Τσίρειο. Η σάρωση διαγράφηκε.";
    private static final String ACCESS = "Η πρόσβαση στη ζωντανή σάρωση δεν επιβεβαιώθηκε. Ξεκίνησε ξανά.";
    private final CommunityActivity page;
    private final WorldScans owner;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final LocationManager gps;
    private final LiveScanAccess access;
    private final long started = elapsedRealtimeNanos();
    private final long wall = System.currentTimeMillis();
    private final LiveScanPanel panel;
    private volatile int rotation;
    private volatile boolean closed;
    private boolean checking, resumed;
    private long accountCheck;
    private Session session;
    private GLSurfaceView surface;
    private LiveScanRenderer renderer;

    LiveScanController(CommunityActivity page, WorldScans owner, long deadline) {
        this.page = page;
        this.owner = owner;
        gps = page.getSystemService(LocationManager.class);
        access = new LiveScanAccess(started, deadline);
        panel = new LiveScanPanel(page, access, () -> stop("Η κάμερα έκλεισε και το τοπικό μοντέλο διαγράφηκε."));
    }

    private boolean foreground() {
        return !closed && page.scans == owner && !page.isFinishing() && !page.isDestroyed() &&
                page.hasWindowFocus() && page.sharing == null && ScanCamera.permitted(page);
    }

    void open() {
        if (!foreground() || !access.active(elapsedRealtimeNanos())) { stop(ACCESS); return; }
        panel.show();
        watch();
        if (!closed) support();
    }

    private void support() {
        if (closed) return;
        try {
            ArCoreApk.Availability available = ArCoreApk.getInstance().checkAvailability(page);
            if (available.isTransient() && elapsedRealtimeNanos() - started < 8 * SECOND) {
                ui.postDelayed(this::support, 350);
                return;
            }
            if (available != ArCoreApk.Availability.SUPPORTED_INSTALLED) { stop(UNSUPPORTED); return; }
            if (!foreground() || gps == null || !gps.isProviderEnabled(LocationManager.GPS_PROVIDER)) {
                stop(LOCATION);
                return;
            }
            panel.awaitLocation();
            gps.requestLocationUpdates(LocationManager.GPS_PROVIDER, 1000, 0, this, ui.getLooper());
        } catch (RuntimeException | LinkageError unavailable) { stop(UNSUPPORTED); }
    }

    private void startCamera() {
        try {
            // No AR session, camera stream or feature tracking before the first eligible fix.
            session = new Session(page);
            CameraManager manager = page.getSystemService(CameraManager.class);
            CameraCharacteristics hardware = manager.getCameraCharacteristics(session.getCameraConfig().getCameraId());
            if (!Integer.valueOf(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME)
                    .equals(hardware.get(CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE)) ||
                    !Integer.valueOf(CameraCharacteristics.LENS_FACING_BACK)
                            .equals(hardware.get(CameraCharacteristics.LENS_FACING))) {
                stop(UNSUPPORTED);
                return;
            }
            boolean depth = session.isDepthModeSupported(Config.DepthMode.AUTOMATIC);
            Config config = new Config(session)
                    .setUpdateMode(Config.UpdateMode.LATEST_CAMERA_IMAGE)
                    .setPlaneFindingMode(Config.PlaneFindingMode.DISABLED)
                    .setLightEstimationMode(Config.LightEstimationMode.DISABLED)
                    .setCloudAnchorMode(Config.CloudAnchorMode.DISABLED)
                    .setGeospatialMode(Config.GeospatialMode.DISABLED)
                    .setDepthMode(depth ? Config.DepthMode.AUTOMATIC : Config.DepthMode.DISABLED);
            session.configure(config);
            if (!foreground() || !page.sameAccount() || !access.startCamera(elapsedRealtimeNanos())) {
                stop(ACCESS);
                return;
            }
            session.resume();
            resumed = true;
            renderer = new LiveScanRenderer(session, depth, this);
            GLSurfaceView video = new GLSurfaceView(page);
            video.setSecure(true);
            video.setSaveEnabled(false);
            video.setContentDescription("Ζωντανή εικόνα με σημεία 3D");
            video.setEGLContextClientVersion(2);
            video.setRenderer(renderer);
            surface = video;
            panel.attach(video);
            surface.onResume();
        } catch (com.google.ar.core.exceptions.UnavailableException | LinkageError unavailable) {
            stop(UNSUPPORTED);
        } catch (Exception | OutOfMemoryError unavailable) { stop(CAMERA); }
    }

    // Poll independently of GL and GPS. A stalled producer must not freeze a private view.
    private void watch() {
        if (closed) return;
        long now = elapsedRealtimeNanos();
        if (!foreground()) { stop(ACCESS); return; }
        rotation = page.getWindowManager().getDefaultDisplay().getRotation();
        LiveScanAccess.Snapshot state = access.snapshot(now);
        if (state == null) {
            End end = access.ended(now);
            stop(switch (end) {
                case EXPIRED -> ACCESS;
                case GPS -> LOCATION;
                case TIME_LIMIT -> "Συμπληρώθηκαν 3 λεπτά. Το μοντέλο διαγράφηκε. Μπορείς να ξεκινήσεις νέα σάρωση.";
                case TRACKING -> "Η κάμερα δεν μπόρεσε να παρακολουθήσει την όψη. Δοκίμασε ξανά με καλύτερο φως.";
                default -> CAMERA;
            });
            return;
        }
        panel.display(state);
        boolean refresh = access.needsRefresh(now);
        if (!checking && (refresh || now >= accountCheck)) {
            checking = true;
            accountCheck = now + 2 * SECOND;
            page.queue.execute(() -> verify(refresh));
        }
        ui.postDelayed(this::watch, 100);
    }

    private void verify(boolean refresh) {
        if (closed) return;
        try {
            long until = refresh ? owner.videoDeadline() : 0;
            if (page.sameAccount() && (!refresh || access.renew(until, elapsedRealtimeNanos()))) {
                ui.post(() -> checking = false);
                return;
            }
        } catch (Exception unavailable) { /* A missing grant cannot extend this session. */ }
        access.close(End.EXPIRED);
        ui.post(() -> stop(ACCESS));
    }

    @Override public void onLocationChanged(Location location) {
        if (closed) return;
        long now = elapsedRealtimeNanos(), time = location.getElapsedRealtimeNanos();
        if (!foreground() || !LocationManager.GPS_PROVIDER.equals(location.getProvider()) ||
                (Build.VERSION.SDK_INT >= 31 ? location.isMock() : location.isFromMockProvider())) {
            stop(LOCATION);
            return;
        }
        if (time < started || time > now) return;
        if (Math.abs(location.getTime() - (wall + (time - started) / 1_000_000L)) > 3_000) {
            stop(LOCATION);
            return;
        }
        access.observe(location.getLatitude(), location.getLongitude(),
                location.hasAccuracy() ? location.getAccuracy() : 0, time, now);
        LiveScanAccess.Snapshot state = access.snapshot(now);
        if (state == null) stop(LOCATION);
        else if (session == null && state.signal() == LiveScanAccess.Signal.READY) startCamera();
    }

    @Override public void onProviderDisabled(String provider) { stop(LOCATION); }
    @Override public void onProviderEnabled(String provider) {}
    @Override public void onStatusChanged(String provider, int status, Bundle extras) {}

    // GL callbacks touch only their own single-use session. The UI samples it at 10 Hz.
    @Override public int rotation() { return rotation; }
    @Override public boolean active(long nowNs) { return !closed && access.active(nowNs); }
    @Override public boolean located(long exposureNs, long nowNs) { return !closed && access.located(exposureNs, nowNs); }
    @Override public void frame(long stamp, boolean tracking, boolean paired, int count, boolean depth) {
        access.frame(stamp, tracking, paired, count, depth, elapsedRealtimeNanos());
    }
    @Override public void model(float[] xyzrgb) { access.model(xyzrgb, elapsedRealtimeNanos()); }
    @Override public void failed() {
        access.close(End.STALLED);
        ui.post(() -> stop(CAMERA));
    }

    private void stop(String message) {
        if (!closed && page.scans == owner) owner.stopCamera(message);
    }

    void close() {
        if (closed) return;
        closed = true;
        access.close(End.STOPPED);
        ui.removeCallbacksAndMessages(null);
        panel.clear();
        if (gps != null) try { gps.removeUpdates(this); } catch (RuntimeException ignored) {}
        if (surface != null) {
            surface.setVisibility(View.INVISIBLE);
            surface.onPause();
        }
        if (renderer != null) renderer.close();
        if (session != null) {
            Session old = session;
            if (resumed) try { old.pause(); } catch (RuntimeException ignored) {}
            new Thread(() -> {
                try { old.close(); } catch (RuntimeException ignored) {}
            }, "FootVersReleaseAR").start();
        }
        session = null;
        renderer = null;
        surface = null;
    }
}
