package cy.lefteria.rotation;

import android.app.Activity;
import android.app.Instrumentation;
import android.app.Notification;
import android.app.NotificationManager;
import android.service.notification.StatusBarNotification;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Rect;
import android.graphics.Canvas;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.View;
import android.view.ViewGroup;
import android.widget.TextView;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicReference;
import java.util.regex.Pattern;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;

/** Runs on the disposable watch. Interacts with the same activity controls as the coach. */
public final class WatchSmoke extends Instrumentation {
    // The Wear system can recreate the activity as its display configuration settles after boot.
    // Keep the current resumed instance. A view tree returned on first launch can be detached.
    private static final String MATCH_TITLE = "ΛΕΥΤΕΡΙΑ · Αγώνας";
    private static final String TRAINING_TITLE = "ΛΕΥΤΕΡΙΑ · Προπόνηση";
    private volatile Activity activity;
    private int resumes, pauses, destroys;

    @Override public void callActivityOnResume(Activity resumed) {
        super.callActivityOnResume(resumed);
        if (resumed instanceof MatchActivity || resumed instanceof TrainingActivity) { activity = resumed; resumes++; }
    }

    @Override public void callActivityOnPause(Activity paused) {
        if (paused instanceof MatchActivity || paused instanceof TrainingActivity) { pauses++; if (activity == paused) activity = null; }
        super.callActivityOnPause(paused);
    }

    @Override public void callActivityOnDestroy(Activity destroyed) {
        if (destroyed instanceof MatchActivity || destroyed instanceof TrainingActivity) { destroys++; if (activity == destroyed) activity = null; }
        super.callActivityOnDestroy(destroyed);
    }

    @Override public void onCreate(Bundle args) { super.onCreate(args); start(); }

    @Override public void onStart() {
        Bundle report = new Bundle();
        try {
            Intent launch = new Intent().setClassName(getTargetContext(), "cy.lefteria.rotation.MatchActivity");
            launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
            startActivitySync(launch);
            waitText(Pattern.compile("Σύνδεση αγώνα"));
            verifyRecreatedScreen();
            click("Σύνδεση αγώνα");
            TextView code = waitText(Pattern.compile("(?:[A-F0-9]{4} ){5}[A-F0-9]{4}"));
            AtomicReference<String> displayed = new AtomicReference<>();
            runOnMainSync(() -> displayed.set(code.getText().toString().replace(" ", "").toLowerCase(Locale.ROOT)));
            fixtureCommand("pair", new JSONObject().put("code", displayed.get()));
            waitText(Pattern.compile("00:00"));
            waitText(Pattern.compile(".*Αναμονή για τη σέντρα.*"));
            requireClockMonitor(MatchService.LIVE, "match-monitor", MATCH_TITLE);
            fixtureCommand("kickoff", new JSONObject());
            waitText(Pattern.compile("[0-9]{2}:[0-9]{2}"));
            waitText(Pattern.compile("(?s).*Fixture In.*Fixture Out.*"));
            TextView confirm = waitText(Pattern.compile("Έγινε η αλλαγή"));
            runOnMainSync(() -> confirm.requestRectangleOnScreen(new Rect(0, 0, confirm.getWidth(), confirm.getHeight()), true));
            captureSyntheticClock("wear-next-change.png");
            notificationConfirmation(false).actionIntent.send();
            waitText(Pattern.compile("Δεν απομένουν προγραμματισμένες αλλαγές\\."));
            click("Τερματισμός παρακολούθησης");
            click("Προπόνηση");
            click("Σύνδεση προπόνησης");
            pairTrainingWatch();
            waitText(Pattern.compile("Έτοιμο πλάνο"));
            click("Έναρξη προπόνησης");
            waitText(Pattern.compile("1/5 · Άσκηση δοκιμής"));
            requireClockMonitor(501, "training-monitor", TRAINING_TITLE);
            requireNoTrainingReminder();
            verifyRemoteDrill();
            // The next boundary leads into the existing recovery and reconnect scenario.
            fixtureCommand("training-boundary", new JSONObject());
            waitText(Pattern.compile("Διάλειμμα"));
            Notification.Action initialNext = notificationConfirmation(true);
            setTrainingOnline(false, 3);
            waitTrainingUnavailable();
            initialNext.actionIntent.send();
            setTrainingOnline(true, 3);
            waitText(Pattern.compile("Διάλειμμα"));
            Notification.Action restoredNext = notificationConfirmation(true);
            StatusBarNotification restored = waitTrainingReminder("Διάλειμμα. Επόμενη άσκηση: Αποκατάσταση δοκιμής", true);
            captureSyntheticClock("wear-training-break.png");
            waitTrainingRefreshes();
            StatusBarNotification unchanged = trainingReminder();
            if (unchanged == null || unchanged.getPostTime() != restored.getPostTime())
                throw new IllegalStateException("A healthy poll removed or reposted the restored reminder");
            restoredNext.actionIntent.send();
            waitText(Pattern.compile("4/5 · Αποκατάσταση δοκιμής"));
            verifyRecoveryReminders();
            setTrainingOnline(false, 6);
            waitTrainingUnavailable();
            fixtureCommand("training-boundary", new JSONObject());
            setTrainingOnline(true, 6);
            waitText(Pattern.compile("Διάλειμμα"));
            StatusBarNotification last = waitTrainingReminder("Η τελευταία άσκηση ολοκληρώθηκε.", false);
            initialNext.actionIntent.send();
            // Explicit dismissal of a healthy reminder (same removal as a user swipe).
            getTargetContext().getSystemService(NotificationManager.class).cancel(last.getId());
            setTrainingOnline(true, 6);
            waitTrainingRefreshes();
            requireNoTrainingReminder();
            setTrainingOnline(false, 6);
            waitTrainingUnavailable();
            setTrainingOnline(true, 6);
            waitTrainingRefreshes();
            requireNoTrainingReminder();
            setTrainingOnline(true, 6);
            verifyColdTrainingJoin();
            report.putString("summary", "pairing and one substitution confirmed; training reminder restored quietly, due action confirmed once, changed and dismissed reminders verified");
            finish(Activity.RESULT_OK, report);
        } catch (Throwable error) {
            AtomicReference<String> state = new AtomicReference<>();
            runOnMainSync(() -> {
                View root = activity == null ? null : activity.getWindow().getDecorView();
                state.set("resumes=" + resumes + ", pauses=" + pauses + ", destroys=" + destroys
                    + ", attached=" + (root != null && root.isAttachedToWindow())
                    + ", focused=" + (root != null && root.hasWindowFocus())
                    + ", interactive=" + getTargetContext().getSystemService(android.os.PowerManager.class).isInteractive()
                    + ", locked=" + getTargetContext().getSystemService(android.app.KeyguardManager.class).isDeviceLocked());
            });
            report.putString("failure", error.getClass().getSimpleName() + ": " + error.getMessage());
            report.putString("watch_lifecycle", state.get());
            finish(Activity.RESULT_CANCELED, report);
        }
    }

    private void pairTrainingWatch() throws Exception {
        TextView code = waitText(Pattern.compile("(?:[A-F0-9]{4} ){5}[A-F0-9]{4}"));
        AtomicReference<String> displayed = new AtomicReference<>();
        runOnMainSync(() -> displayed.set(code.getText().toString().replace(" ", "").toLowerCase(Locale.ROOT)));
        fixtureCommand("training-pair", new JSONObject().put("code", displayed.get()));
    }

    private void verifyRemoteDrill() throws Exception {
        // A phone skip advances directly to a builder drill between watch reads.
        backgroundTrainingActivity();
        fixtureCommand("training-phone-advance", new JSONObject().put("from_step", 0).put("status", "running"));
        String current = "Ξεκίνησε η άσκηση: Πάσα και κίνηση";
        StatusBarNotification first = waitTrainingReminder(current, false);
        requirePrivateDrillCue(first);
        if (activity != null) throw new IllegalStateException("The drill cue should arrive while the app is in the background");
        Intent show = new Intent(getTargetContext(), TrainingActivity.class)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
        startActivitySync(show);
        waitText(Pattern.compile("2/5 · Πάσα και κίνηση"));
        captureSyntheticClock("wear-training-drill.png");
        setTrainingOnline(true, 1);
        waitTrainingRefreshes();
        StatusBarNotification steady = trainingReminder();
        if (steady == null || steady.getPostTime() != first.getPostTime())
            throw new IllegalStateException("The ordinary drill cue changed during healthy polls");

        // Withdrawing an active cue on outage may only restore it silently.
        setTrainingOnline(false, 1);
        waitTrainingUnavailable();
        setTrainingOnline(true, 1);
        waitText(Pattern.compile("2/5 · Πάσα και κίνηση"));
        StatusBarNotification restored = waitTrainingReminder(current, true);
        requirePrivateDrillCue(restored);
        getTargetContext().getSystemService(NotificationManager.class).cancel(restored.getId());
        click("Παύση");
        waitText(Pattern.compile("Σε παύση"));
        click("Συνέχεια");
        waitText(Pattern.compile("Παύση"));
        setTrainingOnline(true, 3);
        waitTrainingRefreshes();
        requireNoTrainingReminder();

        fixtureCommand("training-boundary", new JSONObject());
        waitText(Pattern.compile("Διάλειμμα"));
        waitTrainingReminder("Διάλειμμα. Επόμενη άσκηση: Τελειώματα", false);
        fixtureCommand("training-phone-advance", new JSONObject().put("from_step", 1).put("status", "break"));
        waitText(Pattern.compile("3/5 · Τελειώματα"));
        requireNoRepeatedDrillCue("Ξεκίνησε η άσκηση: Τελειώματα", 3);
    }

    private void verifyRecoveryReminders() throws Exception {
        String cue = "Ώρα για αποκατάσταση: Αποκατάσταση δοκιμής";
        requirePrivateDrillCue(waitTrainingReminder(cue, false));
        click("Παύση");
        waitText(Pattern.compile("Σε παύση"));
        requireNoTrainingReminder();
        click("Συνέχεια");
        waitText(Pattern.compile("Παύση"));
        StatusBarNotification resumed = waitTrainingReminder(cue, true);
        requirePrivateDrillCue(resumed);

        // A phone pause/resume may finish between watch polls. A dismissed cue stays dismissed.
        getTargetContext().getSystemService(NotificationManager.class).cancel(resumed.getId());
        fixtureCommand("training-phone-pause-resume", new JSONObject().put("from_step", 3));
        setTrainingOnline(true, 6);
        waitTrainingRefreshes();
        requireNoTrainingReminder();

        // The next builder step deliberately has the same title and must alert in its own right.
        fixtureCommand("training-phone-advance", new JSONObject().put("from_step", 3).put("status", "running"));
        waitText(Pattern.compile("5/5 · Αποκατάσταση δοκιμής"));
        requirePrivateDrillCue(waitTrainingReminder(cue, false));
    }

    private void backgroundTrainingActivity() throws Exception {
        AtomicReference<Boolean> moved = new AtomicReference<>(false);
        runOnMainSync(() -> moved.set(activity instanceof TrainingActivity && activity.moveTaskToBack(true)));
        if (!moved.get()) throw new IllegalStateException("Could not put the training app in the background");
        long deadline = SystemClock.elapsedRealtime() + 10_000;
        while (activity != null && SystemClock.elapsedRealtime() < deadline) Thread.sleep(100);
        if (activity != null) throw new IllegalStateException("The watch Activity did not pause");
    }

    private void verifyColdTrainingJoin() throws Exception {
        click("Αποσύνδεση ρολογιού");
        waitText(Pattern.compile("Σύνδεση προπόνησης"));
        fixtureCommand("training-join-running", new JSONObject());
        click("Σύνδεση προπόνησης");
        pairTrainingWatch();
        waitText(Pattern.compile("1/5 · Άσκηση δοκιμής"));
        setTrainingOnline(true, 6);
        waitTrainingRefreshes();
        requireNoTrainingReminder();
        setTrainingOnline(false, 6);
        waitTrainingUnavailable();
        fixtureCommand("training-phone-advance", new JSONObject().put("from_step", 0).put("status", "running"));
        setTrainingOnline(true, 6);
        waitText(Pattern.compile("2/5 · Πάσα και κίνηση"));
        waitTrainingRefreshes();
        requireNoTrainingReminder();

        fixtureCommand("training-boundary", new JSONObject());
        waitText(Pattern.compile("Διάλειμμα"));
        waitTrainingReminder("Διάλειμμα. Επόμενη άσκηση: Τελειώματα", false);
        click("Έναρξη επόμενης");
        waitText(Pattern.compile("3/5 · Τελειώματα"));
        requireNoRepeatedDrillCue("Ξεκίνησε η άσκηση: Τελειώματα", 7);
    }

    private void requireNoRepeatedDrillCue(String current, int writes) throws Exception {
        setTrainingOnline(true, writes);
        waitTrainingRefreshes();
        if (trainingReminder() != null)
            requirePrivateDrillCue(waitTrainingReminder(current, true));
    }

    private static void requirePrivateDrillCue(StatusBarNotification posted) {
        Notification note = posted.getNotification();
        Notification redacted = note.publicVersion;
        if (note.visibility != Notification.VISIBILITY_PRIVATE
                || !hasTitle(note, TRAINING_TITLE)
                || note.actions != null && note.actions.length > 0
                || !note.extras.getCharSequence(Notification.EXTRA_TEXT, "")
                    .toString().contentEquals(note.extras.getCharSequence(Notification.EXTRA_BIG_TEXT, ""))
                || redacted == null || redacted.visibility != Notification.VISIBILITY_PUBLIC
                || !hasTitle(redacted, TRAINING_TITLE)
                || redacted.actions != null && redacted.actions.length > 0
                || !"Άνοιξε την προπόνηση για την ενημέρωση.".contentEquals(
                    redacted.extras.getCharSequence(Notification.EXTRA_TEXT, "")))
            throw new IllegalStateException("The current drill cue must be private, expandable and actionless");
    }

    private void verifyRecreatedScreen() throws Exception {
        AtomicReference<Activity> original = new AtomicReference<>();
        runOnMainSync(() -> {
            original.set(activity);
            activity.recreate();
        });
        long deadline = SystemClock.elapsedRealtime() + 15_000;
        while (SystemClock.elapsedRealtime() < deadline) {
            AtomicReference<Boolean> replaced = new AtomicReference<>(false);
            runOnMainSync(() -> replaced.set(activity != null && activity != original.get() && original.get().isDestroyed()));
            if (replaced.get()) return;
            Thread.sleep(100);
        }
        throw new IllegalStateException("Watch activity was not recreated and resumed");
    }

    private void click(String label) throws Exception {
        TextView button = waitText(Pattern.compile(Pattern.quote(label)));
        AtomicReference<Boolean> clicked = new AtomicReference<>(false);
        runOnMainSync(() -> clicked.set(button.isEnabled() && button.performClick()));
        if (!clicked.get()) throw new IllegalStateException("Control did not accept click: " + label);
    }

    private TextView waitText(Pattern pattern) throws Exception {
        long deadline = SystemClock.elapsedRealtime() + 25_000;
        while (SystemClock.elapsedRealtime() < deadline) {
            AtomicReference<TextView> found = new AtomicReference<>();
            runOnMainSync(() -> {
                if (activity == null) return;
                View root = activity.getWindow().getDecorView();
                if (root.isAttachedToWindow() && root.hasWindowFocus()) found.set(find(root, pattern));
            });
            if (found.get() != null) return found.get();
            Thread.sleep(200);
        }
        throw new IllegalStateException("Missing watch control matching " + pattern);
    }

    private static TextView find(View view, Pattern pattern) {
        if (!view.isShown()) return null;
        if (view instanceof TextView && pattern.matcher(((TextView) view).getText()).matches()) return (TextView) view;
        if (view instanceof ViewGroup) {
            ViewGroup parent = (ViewGroup) view;
            for (int i = 0; i < parent.getChildCount(); i++) {
                TextView match = find(parent.getChildAt(i), pattern);
                if (match != null) return match;
            }
        }
        return null;
    }

    private void captureSyntheticClock(String filename) throws Exception {
        // Capture only the synthetic activity content inside the test process.
        // Android's secure-window flag stays active throughout the exercise.
        AtomicReference<Bitmap> rendered = new AtomicReference<>();
        runOnMainSync(() -> {
            View content = activity.getWindow().getDecorView();
            Bitmap image = Bitmap.createBitmap(content.getWidth(), content.getHeight(), Bitmap.Config.ARGB_8888);
            content.draw(new Canvas(image));
            rendered.set(image);
        });
        Bitmap bitmap = rendered.get();
        try (FileOutputStream file = new FileOutputStream(new File(getTargetContext().getFilesDir(), filename))) {
            if (!bitmap.compress(Bitmap.CompressFormat.PNG, 100, file)) throw new IllegalStateException("PNG encoding failed");
        } finally { bitmap.recycle(); }
    }

    private static boolean hasTitle(Notification note, String expected) {
        return expected.contentEquals(note.extras.getCharSequence(Notification.EXTRA_TITLE, ""));
    }

    private void requireClockMonitor(int id, String channel, String title) throws Exception {
        NotificationManager manager = getTargetContext().getSystemService(NotificationManager.class);
        long deadline = SystemClock.elapsedRealtime() + 12000;
        while (SystemClock.elapsedRealtime() < deadline) {
            for (StatusBarNotification active : manager.getActiveNotifications()) {
                Notification note = active.getNotification();
                if (active.getId() != id || !channel.equals(note.getChannelId())) continue;
                if (note.visibility != Notification.VISIBILITY_PRIVATE || !hasTitle(note, title))
                    throw new IllegalStateException("Unexpected notification monitor title or visibility: " + channel);
                return;
            }
            Thread.sleep(150);
        }
        throw new IllegalStateException("Android did not post the notification monitor: " + channel);
    }

    private Notification.Action notificationConfirmation(boolean training) throws Exception {
        NotificationManager manager = getTargetContext().getSystemService(NotificationManager.class);
        long deadline = SystemClock.elapsedRealtime() + 5000;
        while (SystemClock.elapsedRealtime() < deadline) {
            for (StatusBarNotification active : manager.getActiveNotifications()) {
                Notification note = active.getNotification();
                // Android may also post a channel/group summary. Inspect the app's actual due alert.
                if (active.getId() != (training ? 502 : MatchService.DUE) ||
                    !(training ? "training-boundary" : "match-due").equals(note.getChannelId())) continue;
                String title = String.valueOf(note.extras.getCharSequence(Notification.EXTRA_TITLE));
                String text = String.valueOf(note.extras.getCharSequence(Notification.EXTRA_TEXT));
                if (note.visibility != Notification.VISIBILITY_PRIVATE || !(training ? TRAINING_TITLE : MATCH_TITLE).equals(title)
                    || !(training ? "Διάλειμμα. Επόμενη άσκηση: Αποκατάσταση δοκιμής" : "Ώρα για την επόμενη αλλαγή.").equals(text))
                    throw new IllegalStateException("Unexpected due notification: visibility=" + note.visibility + ", title=" + title + ", text=" + text);
                if (training && (!text.contentEquals(note.extras.getCharSequence(Notification.EXTRA_BIG_TEXT, ""))
                        || note.publicVersion == null || note.publicVersion.visibility != Notification.VISIBILITY_PUBLIC
                        || !hasTitle(note.publicVersion, TRAINING_TITLE)
                        || note.publicVersion.actions != null && note.publicVersion.actions.length > 0
                        || !"Άνοιξε την προπόνηση για την ενημέρωση.".contentEquals(note.publicVersion.extras.getCharSequence(Notification.EXTRA_TEXT, ""))))
                    throw new IllegalStateException("Training reminder must name the drill privately and redact the lock screen");
                if (note.actions == null || note.actions.length != 1 || !(training ? "Επόμενη άσκηση" : "Έγινε").contentEquals(note.actions[0].title)
                    || !note.actions[0].isAuthenticationRequired() || note.actions[0].actionIntent == null)
                    throw new IllegalStateException("Missing single protected notification action");
                return note.actions[0];
            }
            Thread.sleep(150);
        }
        throw new IllegalStateException("Android did not post a due notification");
    }

    private StatusBarNotification trainingReminder() {
        NotificationManager manager = getTargetContext().getSystemService(NotificationManager.class);
        for (StatusBarNotification entry : manager.getActiveNotifications()) {
            if (entry.getId() == 502 && "training-boundary".equals(entry.getNotification().getChannelId())) return entry;
        }
        return null;
    }

    private StatusBarNotification waitTrainingReminder(String expected, boolean silent) throws Exception {
        long deadline = SystemClock.elapsedRealtime() + 12_000;
        while (SystemClock.elapsedRealtime() < deadline) {
            StatusBarNotification entry = trainingReminder();
            if (entry != null) {
                Notification note = entry.getNotification();
                if (expected.contentEquals(note.extras.getCharSequence(Notification.EXTRA_TEXT, ""))) {
                    boolean silentChild = note.getGroup() != null && (note.flags & Notification.FLAG_GROUP_SUMMARY) == 0
                        && note.getGroupAlertBehavior() == Notification.GROUP_ALERT_SUMMARY;
                    if (silentChild != silent) throw new IllegalStateException("Unexpected training reminder alert behavior");
                    return entry;
                }
            }
            Thread.sleep(150);
        }
        throw new IllegalStateException("Missing training reminder: " + expected);
    }

    private void requireNoTrainingReminder() {
        if (trainingReminder() != null) throw new IllegalStateException("A stale or dismissed training reminder was visible");
    }

    private void waitTrainingUnavailable() throws Exception {
        waitText(Pattern.compile("Η προπόνηση δεν είναι διαθέσιμη\\."));
        requireNoTrainingReminder();
    }

    private static void setTrainingOnline(boolean online, int expectedWrites) throws Exception {
        fixtureCommand("training-network", new JSONObject().put("online", online).put("expected_writes", expectedWrites));
    }

    private static void waitTrainingRefreshes() throws Exception {
        long deadline = SystemClock.elapsedRealtime() + 20_000;
        while (SystemClock.elapsedRealtime() < deadline) {
            int status = fixtureStatus("training-refreshed", new JSONObject());
            if (status == 200) return;
            if (status != 409) throw new IllegalStateException("Fixture could not confirm a healthy watch poll");
            Thread.sleep(200);
        }
        throw new IllegalStateException("Watch did not perform two healthy polls");
    }

    private static void fixtureCommand(String action, JSONObject payload) throws Exception {
        if (fixtureStatus(action, payload) != 200) throw new IllegalStateException("Fixture rejected synthetic phone " + action + " action");
    }

    private static int fixtureStatus(String action, JSONObject payload) throws Exception {
        HttpsURLConnection connection = (HttpsURLConnection) new URL("https://localhost:18443/fixture/" + action).openConnection();
        try {
            connection.setRequestMethod("POST");
            connection.setInstanceFollowRedirects(false);
            connection.setConnectTimeout(5000);
            connection.setReadTimeout(5000);
            connection.setDoOutput(true);
            connection.setRequestProperty("Content-Type", "application/json");
            try (OutputStream body = connection.getOutputStream()) {
                body.write(payload.toString().getBytes(StandardCharsets.UTF_8));
            }
            return connection.getResponseCode();
        } finally { connection.disconnect(); }
    }
}
