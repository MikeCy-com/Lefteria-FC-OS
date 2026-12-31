package cy.lefteria.footvers;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.provider.Settings;
import android.os.Build;
import android.view.View;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import com.google.firebase.FirebaseApp;
import com.google.firebase.FirebaseOptions;
import com.google.firebase.messaging.FirebaseMessaging;

import java.util.concurrent.Callable;
import java.util.concurrent.Executor;
import java.util.concurrent.ThreadLocalRandom;
import java.util.function.Supplier;

/** Explicit, per-session consent. A GET never requests permission or initializes Firebase. */
final class NativeAlerts {
    private final Activity host;
    private final Executor requests;
    private final Supplier<String> account;
    private final Runnable expired;
    private AlertDialog dialog;
    private String session;
    private TextView status;
    private CheckBox messages, meetups;
    private Button save, remove, refresh, undo, activity, inbox, settings;
    private TextView draft;
    private ClubApi.AlertChoices choices;
    private int permission = -1;
    private volatile int generation;

    NativeAlerts(Activity host, Executor requests, Supplier<String> account, Runnable expired) {
        this.host = host;
        this.requests = requests;
        this.account = account;
        this.expired = expired;
    }

    void open(String token, boolean canMessage, java.util.function.Consumer<String> navigate) {
        close();
        session = token;
        ScrollView scroll = new ScrollView(host);
        LinearLayout form = new LinearLayout(host);
        form.setOrientation(LinearLayout.VERTICAL);
        int spacing = Math.round(20 * host.getResources().getDisplayMetrics().density);
        form.setPadding(spacing, spacing, spacing, 0);
        scroll.addView(form);
        java.util.function.Consumer<String> open = destination -> {
            if (!current(generation) || !token.equals(session) || !refresh.isEnabled()) return;
            close();
            navigate.accept(destination);
        };
        activity = button(form, "Δραστηριότητα κοινότητας", () -> open.accept("activity"));
        inbox = canMessage ? button(form, "Άνοιγμα μηνυμάτων", () -> open.accept("inbox")) : null;
        status = new TextView(host);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        form.addView(status);
        settings = button(form, "Ρυθμίσεις ειδοποιήσεων Android", () -> {
            if (!current(generation) || !refresh.isEnabled()) return;
            try {
                host.startActivity(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                        .putExtra(Settings.EXTRA_APP_PACKAGE, host.getPackageName()));
            } catch (android.content.ActivityNotFoundException | SecurityException error) {
                status.append("\nΆνοιξε τις ρυθμίσεις ειδοποιήσεων του FootVers από τις εφαρμογές Android.");
            }
        });
        settings.setVisibility(View.GONE);
        TextView description = new TextView(host);
        description.setText("Επίλεξε τι θέλεις να λαμβάνεις σε αυτή τη συσκευή. " +
                "Η ειδοποίηση δείχνει μόνο ότι υπάρχει νέα δραστηριότητα. " +
                "Η αποθήκευση αντικαθιστά τις προηγούμενες επιλογές.");
        description.setPadding(0, spacing, 0, spacing);
        form.addView(description);
        messages = new CheckBox(host);
        messages.setText("Νέα μηνύματα");
        form.addView(messages);
        meetups = new CheckBox(host);
        meetups.setText("Προσκλήσεις σε συναντήσεις");
        form.addView(meetups);
        draft = new TextView(host);
        draft.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        form.addView(draft);
        undo = button(form, "Αναίρεση επιλογών", () -> {
            messages.setChecked(false);
            meetups.setChecked(false);
        });
        save = button(form, "Αποθήκευση επιλογών", this::save);
        remove = button(form, "Διακοπή ειδοποιήσεων", this::remove);
        refresh = button(form, "Ανανέωση", this::refresh);
        messages.setOnCheckedChangeListener((view, checked) -> showDraft());
        meetups.setOnCheckedChangeListener((view, checked) -> showDraft());
        dialog = new AlertDialog.Builder(host).setTitle("Ειδοποιήσεις FootVers").setView(scroll)
                .setNegativeButton("Κλείσιμο", null).create();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.setOnDismissListener(d -> { if (d == dialog) close(); });
        dialog.show();
        refresh();
    }

    private Button button(LinearLayout form, String label, Runnable action) {
        Button button = new Button(host);
        button.setAllCaps(false);
        button.setText(label);
        button.setOnClickListener(v -> action.run());
        form.addView(button);
        return button;
    }

    void close() {
        generation++;
        permission = -1;
        session = null;
        choices = null;
        AlertDialog old = dialog;
        dialog = null;
        if (old != null && old.isShowing()) old.dismiss();
    }

    private boolean current(int attempt) {
        return attempt == generation && session != null && session.equals(account.get()) && dialog != null
                && dialog.isShowing() && !host.isFinishing() && !host.isDestroyed();
    }

    private void showDraft() {
        int selected = (messages.isChecked() ? 1 : 0) + (meetups.isChecked() ? 1 : 0);
        boolean editing = selected > 0 && messages.isEnabled() && meetups.isEnabled();
        draft.setText("Δεν αποθηκεύτηκαν ακόμη · " + selected + " από 2 κατηγορίες");
        draft.setVisibility(editing ? View.VISIBLE : View.GONE);
        undo.setVisibility(editing ? View.VISIBLE : View.GONE);
        save.setEnabled(editing);
        settings.setEnabled(!editing);
        refresh.setEnabled(!editing);
        activity.setEnabled(!editing);
        if (inbox != null) inbox.setEnabled(!editing);
    }

    private int begin(String text) {
        permission = -1;
        status.setText(text);
        settings.setVisibility(View.GONE);
        messages.setEnabled(false);
        meetups.setEnabled(false);
        save.setEnabled(false);
        undo.setVisibility(View.GONE);
        draft.setVisibility(View.GONE);
        refresh.setEnabled(false);
        activity.setEnabled(false);
        if (inbox != null) inbox.setEnabled(false);
        return ++generation;
    }

    private void display(ClubApi.AlertChoices response, String text) {
        // A stored choice may be for a retired registration. Never preselect it.
        choices = response;
        messages.setChecked(false);
        meetups.setChecked(false);
        boolean permitted = FootVersMessagingService.permitted(host);
        settings.setVisibility(permitted ? View.GONE : View.VISIBLE);
        boolean available = response != null && response.available;
        if (!text.isEmpty()) text += "\n\n";
        text += "Άδεια και κανάλι Android · " + (permitted ? "Ενεργά" : "Δεν επιτρέπονται ειδοποιήσεις");
        text += "\nΥπηρεσία FootVers · " + (response == null ? "Άγνωστη" : available ? "Διαθέσιμη" : "Μη διαθέσιμη");
        if (response != null) {
            String saved = response.messages && response.meetups ? "Μηνύματα και συναντήσεις"
                    : response.messages ? "Μηνύματα" : response.meetups ? "Συναντήσεις" : "Καμία επιλογή";
            boolean matches = (response.messages || response.meetups)
                    && FootVersMessagingService.matchesRegistration(host, response.revision);
            text += "\nΑποθηκευμένα · " + saved;
            text += "\nΕγγραφή στη συσκευή · " + (matches ? "Συμφωνεί με τις επιλογές" : "Δεν επιβεβαιώθηκε");
        }
        if (available) {
            FirebaseOptions options = FirebaseOptions.fromResource(host);
            available = options != null && options.getGcmSenderId() != null && options.getProjectId() != null;
            if (!available) text += "\nΗ έκδοση της εφαρμογής δεν έχει ρυθμιστεί για ειδοποιήσεις.";
        }
        text += "\nΗ εγγραφή δεν επιβεβαιώνει παράδοση.";
        messages.setEnabled(available);
        meetups.setEnabled(available);
        remove.setEnabled(true);
        showDraft();
        status.setText(text);
    }

    private void refresh() {
        int attempt = begin("Φόρτωση επιλογών…");
        String owner = session;
        request(attempt, () -> ClubApi.alerts(owner), null, false);
    }

    private void remove() {
        // Local suppression happens immediately, even during a token request or outage.
        int attempt = begin("Διακοπή ειδοποιήσεων…");
        remove.setEnabled(false);
        FootVersMessagingService.silence(host);
        String owner = session;
        request(attempt, () -> ClubApi.disableAlerts(owner), null, true);
    }

    private void save() {
        if (!current(generation) || choices == null || !choices.available) return;
        if (!(messages.isChecked() || meetups.isChecked())) {
            status.setText("Επίλεξε τουλάχιστον μία κατηγορία ή πάτησε «Διακοπή ειδοποιήσεων».");
            return;
        }
        int attempt = begin("Αναμονή άδειας ειδοποιήσεων…");
        if (Build.VERSION.SDK_INT >= 33 && host.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)
                != PackageManager.PERMISSION_GRANTED) {
            permission = ThreadLocalRandom.current().nextInt(1000, 65535);
            host.requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, permission);
        } else register(attempt);
    }

    void permissionResult(int code, String[] permissions, int[] results) {
        if (permission == -1 || permission != code || !current(generation)) return;
        permission = -1;
        if (permissions.length != 1 || !Manifest.permission.POST_NOTIFICATIONS.equals(permissions[0])
                || results.length != 1 || results[0] != PackageManager.PERMISSION_GRANTED) {
            denied();
            return;
        }
        register(generation);
    }

    private void denied() {
        generation++;
        FootVersMessagingService.silence(host);
        display(choices, "Οι ειδοποιήσεις είναι κλειστές στις ρυθμίσεις Android. Μπορείς να διακόψεις την εγγραφή.");
    }

    private void register(int attempt) {
        if (!current(attempt)) return;
        if (!FootVersMessagingService.permitted(host)) { denied(); return; }
        status.setText("Εγγραφή συσκευής…");
        String owner = session, revision = choices.revision;
        boolean chat = messages.isChecked(), invitations = meetups.isChecked();
        try {
            if (FirebaseApp.initializeApp(host.getApplicationContext()) == null) { unavailable(); return; }
            FirebaseMessaging.getInstance().getToken().addOnCompleteListener(result -> {
                if (!current(attempt)) return;
                if (!result.isSuccessful() || result.getResult() == null) { unavailable(); return; }
                if (!FootVersMessagingService.permitted(host)) { denied(); return; }
                String registration = result.getResult();
                int write = begin("Αποθήκευση επιλογών…");
                request(write, () -> {
                    ClubApi.registration();
                    if (generation != write || !FootVersMessagingService.permitted(host)) throw new ClubApi.Changed();
                    return ClubApi.enableAlerts(owner, registration, revision, chat, invitations);
                }, registration, false);
            });
            status.postDelayed(() -> { if (current(attempt)) unavailable(); }, 20_000);
        } catch (RuntimeException unavailable) { unavailable(); }
    }

    private void unavailable() {
        generation++;
        display(choices, "Η εγγραφή της συσκευής δεν ολοκληρώθηκε. Δοκίμασε ξανά.");
    }

    private void request(int attempt, Callable<ClubApi.AlertChoices> action, String registration, boolean removing) {
        String owner = session;
        requests.execute(() -> {
            try {
                SessionVault vault = new SessionVault(host);
                if (attempt != generation && !removing) return;
                if (!owner.equals(vault.restore())) throw new ClubApi.Changed();
                ClubApi.AlertChoices response = action.call();
                if (!owner.equals(vault.restore())) throw new ClubApi.Changed();
                host.runOnUiThread(() -> {
                    if (!current(attempt)) return;
                    if (removing) display(response, "Οι ειδοποιήσεις διακόπηκαν.");
                    else if (registration != null) {
                        if (!FootVersMessagingService.permitted(host)) { denied(); return; }
                        try {
                            FootVersMessagingService.remember(host, response.revision, registration);
                            display(response, "Οι επιλογές αποθηκεύτηκαν για αυτή τη συσκευή.");
                        } catch (Exception error) { unavailable(); }
                    } else display(response, "");
                });
            } catch (Exception error) {
                host.runOnUiThread(() -> {
                    if (!current(attempt)) return;
                    if (error instanceof ClubApi.SessionExpired) { close(); expired.run(); return; }
                    display(null, removing ? "Η συσκευή σίγησε. Η διακοπή στον διακομιστή δεν επιβεβαιώθηκε. Δοκίμασε ξανά."
                            : error instanceof ClubApi.Changed ? "Οι επιλογές άλλαξαν. Πάτησε «Ανανέωση»."
                            : "Η ενέργεια δεν επιβεβαιώθηκε. Πάτησε «Ανανέωση».");
                });
            }
        });
    }
}
