package cy.lefteria.footvers;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONObject;

import cy.lefteria.play.PlayUpdates;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/** Native, read-through FootVers client. The OS is the only content and account authority. */
public final class FootVersActivity extends Activity {
    private static final int INK = 0xff080808, SURFACE = 0xff121212, WHITE = 0xffffffff, GOLD = 0xfff6bb38;
    private static final String[] TABS = {"Νέα", "Για εσένα", "Ακολουθείς"};
    private final ExecutorService requests = Executors.newSingleThreadExecutor();
    // A stalled HTTPS read must never queue a guest action or login behind it.
    // One extra worker allows an explicit retry while cancellation unwinds.
    private final ThreadPoolExecutor launches = new ThreadPoolExecutor(0, 2, 10, TimeUnit.SECONDS,
            new java.util.concurrent.SynchronousQueue<>());
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final PlayUpdates updates = new PlayUpdates(this, "cy.lefteria.footvers", BuildConfig.VERSION_CODE);
    private final Runnable timeout = this::useGuest;
    private Future<?> startup;
    private final ThreadPoolExecutor photos = new ThreadPoolExecutor(2, 2, 0, TimeUnit.MILLISECONDS,
            new ArrayBlockingQueue<>(20), new ThreadPoolExecutor.DiscardOldestPolicy());
    private final List<ClubApi.Card> items = new ArrayList<>();
    private final Button[] tabs = new Button[TABS.length];
    private final Cards adapter = new Cards();
    private TextView notice;
    private LinearLayout arena;
    private JSONObject settings;
    private String clubName = "τον σύλλογο";
    private Button account, menu, more, retry;
    private ImageButton refresh, activity, compose, world;
    private NativeAlerts alerts;
    private SponsoredSpot sponsored;
    private boolean resumed, feedPresented;
    private ListView timeline;
    private SessionVault vault;
    private String token, challengedPhone;
    private int selected, revision;
    private int next = -1;
    private boolean busy, resumePrivate, signingOut;
    private AlertDialog dialog, changeDialog, menuDialog;
    private volatile Object reportScope = new Object();
    private View contentAfterLaunch;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        long end = SystemClock.elapsedRealtime() + 5_000;
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        NativeMedia.prepare(this);
        vault = new SessionVault(this);
        alerts = new NativeAlerts(this, requests, () -> token, () -> failed(new ClubApi.SessionExpired()));
        View content = layout();
        if (!received(getIntent(), true)) restore(end);
        // A player callback is an interactive exchange, outside the startup budget.
        if (state == null && startup != null) {
            contentAfterLaunch = content;
            setContentView(new FootVersLoader(this, photos));
        } else {
            setContentView(content);
        }
    }

    private void restore(long end) {
        if (busy || token != null || challengedPhone != null) return;
        int current = ++revision;
        busy = true;
        retry.setVisibility(View.GONE);
        reset();
        message("Παρακαλώ περίμενε…");
        ui.postDelayed(timeout, Math.max(0, end - SystemClock.elapsedRealtime()));
        try {
            startup = launches.submit(() -> {
                try {
                    String saved = vault.restore();
                    if (expired(end)) return;
                    if (saved != null) ClubApi.registration();
                    if (expired(end)) return;
                    JSONObject flags;
                    try { flags = ClubApi.settings(); }
                    catch (Exception unavailable) { flags = null; }
                    if (expired(end)) return;
                    ClubApi.Page page = saved == null ? ClubApi.news() : ClubApi.social(false, 0, saved);
                    page.settings = flags;
                    ui.post(() -> {
                        if (current != revision || isDestroyed()) return;
                        if (expired(end)) { useGuest(); return; }
                        stopRestore();
                        token = saved;
                        selected = saved == null ? 0 : 1;
                        message("");
                        display(page);
                        updateControls();
                    });
                } catch (Exception error) {
                    ui.post(() -> {
                        if (current != revision || isDestroyed()) return;
                        useGuest();
                        if (expired(end)) return;
                        failed(error);
                        if (error instanceof ClubApi.SessionExpired) retry.setVisibility(View.GONE);
                    });
                }
            });
        } catch (java.util.concurrent.RejectedExecutionException occupied) {
            useGuest();
        }
    }

    private static boolean expired(long end) {
        return Thread.currentThread().isInterrupted() || SystemClock.elapsedRealtime() >= end;
    }

    private void stopRestore() {
        ui.removeCallbacks(timeout);
        if (startup != null) startup.cancel(true);
        startup = null;
        busy = false;
        retry.setVisibility(View.GONE);
        finishLaunch();
    }

    private void useGuest() {
        revision++;
        alerts.close();
        FootVersMessagingService.silence(this);
        stopRestore();
        token = null; settings = null; selected = 0;
        reset();
        retry.setVisibility(View.VISIBLE);
        message("Μπήκες ως επισκέπτης. Μπορείς να δοκιμάσεις ξανά.");
    }

    private void finishLaunch() {
        if (contentAfterLaunch == null) return;
        setContentView(contentAfterLaunch);
        contentAfterLaunch = null;
        updateVisibility();
    }

    @Override protected void onNewIntent(Intent incoming) {
        super.onNewIntent(incoming);
        closeMenu();
        received(incoming, false);
    }

    private boolean received(Intent incoming, boolean cold) {
        if (!Intent.ACTION_VIEW.equals(incoming.getAction()) || incoming.getData() == null) return false;
        String link = incoming.getDataString();
        setIntent(new Intent(this, FootVersActivity.class));
        // Android's manifest path also matches links with a query or fragment.
        // Only the exact public URI can open the saved home. Never consume a player grant here.
        if ("/app/footvers/open".equals(incoming.getData().getPath())) {
            if ((BuildConfig.ORIGIN + "/app/footvers/open").equals(link)) return false;
            if (cold) {
                message("Ο σύνδεσμος δεν είναι έγκυρος. Δοκίμασε ξανά για να ανοίξεις το FootVers.");
                retry.setVisibility(View.VISIBLE);
            }
            return true;
        }
        if (token != null || !link.startsWith(SessionVault.CALLBACK + "#")) return false;
        // An app link may arrive during a guest feed read or on a cold launch.
        final JSONObject body;
        try { body = vault.consume(link); }
        catch (Exception error) {
            message("Η σύνδεση έληξε ή δεν είναι έγκυρη. Ξεκίνησε ξανά.");
            if (!busy) retry.setVisibility(View.VISIBLE);
            return true;
        }
        revision++;
        stopRestore();
        finishLogin("exchange", body);
        return true;
    }

    @Override protected void onResume() {
        super.onResume();
        resumed = true;
        updateVisibility();
        showSponsored();
    }

    @Override protected void onPause() {
        resumed = false;
        closeMenu();
        updates.foreground(false);
        sponsored.reset();
        super.onPause();
    }

    private void showSponsored() {
        if (!resumed || !feedPresented || token == null || selected != 1 || !enabled("ads")) return;
        sponsored.request(token);
    }

    @Override protected void onStop() {
        alerts.close();
        if (startup != null) useGuest();
        if (changeDialog != null && changeDialog.isShowing()) {
            // Do not keep an unexchanged code in a background confirmation.
            changeDialog.dismiss();
            useGuest();
        }
        super.onStop();
        if (selected != 0 && token != null) {
            if (dialog != null) dialog.dismiss();
            revision++;
            busy = false;
            reset();
            resumePrivate = true;
        }
    }

    @Override protected void onStart() {
        super.onStart();
        if (resumePrivate) {
            resumePrivate = false;
            load(selected, false);
        }
    }

    @Override protected void onDestroy() {
        closeMenu();
        updates.detach();
        sponsored.close();
        alerts.close();
        reportScope = null;
        revision++;
        if (dialog != null) dialog.dismiss();
        if (changeDialog != null) changeDialog.dismiss();
        ui.removeCallbacks(timeout);
        launches.shutdownNow();
        requests.shutdownNow();
        photos.shutdownNow();
        super.onDestroy();
    }

    private void reset() {
        feedPresented = false;
        sponsored.reset();
        reportScope = new Object();
        photos.getQueue().clear();
        items.clear();
        next = -1;
        adapter.notifyDataSetChanged();
        timeline.setSelection(0);
        updateControls();
    }

    private void updateControls() {
        closeMenu();
        updateVisibility();
        account.setVisibility(token == null ? View.VISIBLE : View.GONE);
        account.setEnabled(!busy);
        activity.setVisibility(token == null ? View.GONE : View.VISIBLE);
        activity.setEnabled(!busy);
        world.setVisibility(token == null ? View.GONE : View.VISIBLE);
        world.setEnabled(!busy);
        compose.setVisibility(token != null && enabled("posts") ? View.VISIBLE : View.GONE);
        compose.setEnabled(!busy);
        arena.setVisibility(selected == 0 ? View.VISIBLE : View.GONE);
        refresh.setEnabled(!busy);
        retry.setEnabled(!busy);
        more.setEnabled(!busy);
        more.setVisibility(next < 0 ? View.GONE : View.VISIBLE);
        for (int i = 0; i < tabs.length; i++) {
            tabs[i].setSelected(i == selected);
            tabs[i].setTextColor(i == selected ? GOLD : WHITE);
            tabs[i].setTypeface(i == selected ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
            tabs[i].setEnabled(!busy);
        }
    }

    private void updateVisibility() {
        boolean ready = resumed && !busy && contentAfterLaunch == null
                && (challengedPhone == null || dialog == null || !dialog.isShowing())
                && (changeDialog == null || !changeDialog.isShowing());
        menu.setEnabled(ready);
        updates.foreground(ready);
    }

    private void message(String text) {
        notice.setText(text);
        notice.setVisibility(text.isEmpty() ? View.GONE : View.VISIBLE);
    }

    private interface Result<T> { void apply(T result) throws Exception; }
    private <T> void perform(Callable<T> action, Result<T> accepted) {
        if (busy) return;
        busy = true;
        updateControls();
        message("Παρακαλώ περίμενε…");
        int current = ++revision;
        requests.execute(() -> {
            try {
                T result = action.call();
                runOnUiThread(() -> {
                    if (revision != current || isDestroyed()) return;
                    busy = false;
                    message("");
                    try { accepted.apply(result); }
                    catch (Exception error) { failed(error); }
                    updateControls();
                    // Sign-in can start the first feed request in the same callback.
                    if (!busy) finishLaunch();
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (revision != current || isDestroyed()) return;
                    busy = false;
                    failed(error);
                    updateControls();
                    finishLaunch();
                });
            }
        });
    }

    private void failed(Exception error) {
        if (error instanceof ClubApi.SessionExpired) {
            alerts.close();
            FootVersMessagingService.silence(this);
            vault.clear(); token = null; selected = 0; reset();
            message("Η σύνδεσή σου έληξε. Συνδέσου ξανά.");
        } else if (signingOut) {
            message("Η αποσύνδεση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.");
        } else if (error instanceof ClubApi.Limited) {
            message("Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.");
        } else if (error instanceof ClubApi.InputError) {
            message("Έλεγξε τα στοιχεία ή τον κωδικό που έδωσες.");
        } else if (error instanceof ClubApi.Denied) {
            reset();
            message("Δεν υπάρχει πρόσβαση σε αυτή την ενέργεια.");
        } else if (BuildConfig.ORIGIN.endsWith(".invalid") || BuildConfig.ISSUER.endsWith(".invalid")) {
            message("Το FootVers δεν έχει ρυθμιστεί για αυτόν τον σύλλογο.");
        } else {
            message("Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.");
        }
        signingOut = false;
    }

    private void load(int tab, boolean append) {
        if (busy) return;
        if (tab != 0 && token == null) { chooseLogin(); return; }
        selected = tab;
        int offset = append ? next : 0;
        if (offset < 0) return;
        if (!append) reset();
        final String session = token;
        perform(() -> {
            JSONObject controls;
            try { controls = ClubApi.settings(); }
            catch (Exception unavailable) { controls = null; }
            ClubApi.Page page = tab == 0 ? ClubApi.news() : ClubApi.social(tab == 2, offset, session);
            page.settings = controls;
            return page;
        }, this::display);
    }

    private void display(ClubApi.Page page) {
        settings = page.settings;
        if (page.clubName != null) clubName = page.clubName;
        Set<String> seen = new HashSet<>();
        for (ClubApi.Card row : items) seen.add(row.id);
        for (ClubApi.Card card : page.items) if (seen.add(card.id)) items.add(card);
        next = page.next;
        adapter.notifyDataSetChanged();
        feedPresented = true;
        if (!enabled("ads")) sponsored.reset();
        else showSponsored();
        if (page.partial) message("Μερικά νέα δεν είναι διαθέσιμα αυτή τη στιγμή.");
        else if (items.isEmpty()) message("Δεν υπάρχουν ακόμη αναρτήσεις εδώ.");
    }

    private void chooseLogin() {
        if (busy) return;
        if (challengedPhone != null) { ask(challengedPhone); return; }
        LinearLayout heading = group(LinearLayout.HORIZONTAL);
        heading.setPadding(dp(16), dp(12), dp(16), 0);
        int side = dp(getResources().getConfiguration().screenHeightDp < 420 ? 56 : 96);
        heading.addView(logo(), side, side);
        TextView title = text("Σύνδεση στο FootVers", 19, WHITE, Typeface.BOLD);
        title.setPadding(dp(12), 0, 0, 0);
        title.setAccessibilityHeading(true);
        heading.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        dialog = new AlertDialog.Builder(this).setCustomTitle(heading)
                .setItems(enabled("registration")
                        ? new String[]{"Συνέχεια με " + clubName, "Σύνδεση με SMS", "Δημιουργία λογαριασμού"}
                        : new String[]{"Συνέχεια με " + clubName, "Σύνδεση με SMS"}, (d, index) -> {
                    if (index == 0) perform(ClubApi::registration, club -> {
                        String url = vault.begin(club);
                        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)).addCategory(Intent.CATEGORY_BROWSABLE)); }
                        catch (Exception error) { vault.cancel(); throw error; }
                    });
                    else if (index == 2) signup();
                    else ask(null);
                })
                .setNegativeButton("Κλείσιμο", null).show();
    }

    private boolean enabled(String flag) { return settings != null && settings.optBoolean(flag, false); }

    private EditText registrationField(LinearLayout fields, String hint, int max) {
        EditText field = new EditText(this);
        field.setHint(hint);
        field.setSingleLine();
        field.setSaveEnabled(false);
        field.setFilters(new InputFilter[] { new InputFilter.LengthFilter(max) });
        fields.addView(field);
        return field;
    }

    private void signup() {
        LinearLayout form = group(LinearLayout.VERTICAL);
        form.setPadding(dp(20), dp(12), dp(20), dp(8));
        EditText first = registrationField(form, "Όνομα", 100), last = registrationField(form, "Επώνυμο", 100);
        EditText phone = registrationField(form, "Κινητό τηλέφωνο", 24);
        phone.setInputType(InputType.TYPE_CLASS_PHONE);
        EditText birthday = registrationField(form, "Γέννηση · ΕΕΕΕ-ΜΜ-ΗΗ", 10);
        birthday.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        form.addView(text("Η ημερομηνία γέννησης καθορίζει την πρόσβαση στις λειτουργίες της κοινότητας.", 14, WHITE, Typeface.NORMAL));
        android.widget.ScrollView content = new android.widget.ScrollView(this);
        content.addView(form);
        dialog = new AlertDialog.Builder(this).setTitle("Δημιουργία λογαριασμού")
                .setView(content).setPositiveButton("Αποστολή SMS", null).setNegativeButton("Ακύρωση", null).show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
            String name = first.getText().toString().trim(), family = last.getText().toString().trim();
            String number = phone.getText().toString().trim(), date = birthday.getText().toString().trim();
            if (name.isEmpty()) { first.setError("Συμπλήρωσε το όνομα."); return; }
            if (family.isEmpty()) { last.setError("Συμπλήρωσε το επώνυμο."); return; }
            if (number.isEmpty()) { phone.setError("Συμπλήρωσε το κινητό σου."); return; }
            try {
                if (java.time.LocalDate.parse(date).isAfter(java.time.LocalDate.now()))
                    throw new IllegalArgumentException();
            } catch (RuntimeException invalid) { birthday.setError("Χρησιμοποίησε τη μορφή ΕΕΕΕ-ΜΜ-ΗΗ."); return; }
            dialog.dismiss();
            vault.cancel();
            perform(() -> {
                ClubApi.registration();
                ClubApi.require("registration");
                JSONObject data = new JSONObject().put("first_name", name).put("last_name", family)
                        .put("name", JSONObject.NULL).put("phone", number).put("birthday", date);
                return ClubApi.login("register-fan", data).getString("phone");
            }, normalized -> { challengedPhone = normalized; ask(normalized); });
        });
    }

    private void ask(String phone) {
        boolean initial = phone == null;
        EditText field = new EditText(this);
        field.setInputType(initial ? InputType.TYPE_CLASS_PHONE :
                InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_VARIATION_PASSWORD);
        field.setFilters(new InputFilter[]{new InputFilter.LengthFilter(initial ? 24 : 6)});
        field.setHint(initial ? "Κινητό τηλέφωνο" : "6 ψηφία");
        dialog = new AlertDialog.Builder(this).setTitle(initial ? "Σύνδεση φιλάθλου" : "Κωδικός SMS")
                .setView(field)
                .setPositiveButton(initial ? "Αποστολή SMS" : "Επιβεβαίωση", null)
                .setNegativeButton("Ακύρωση", (d, index) -> challengedPhone = null).show();
        dialog.setOnDismissListener(ignored -> updateVisibility());
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
            String input = field.getText().toString().trim();
            if (input.isEmpty() || (!initial && !input.matches("[0-9]{6}"))) {
                field.setError(initial ? "Συμπλήρωσε τον αριθμό σου." : "Χρειάζονται 6 ψηφία.");
                return;
            }
            field.setText("");
            dialog.dismiss();
            try {
                if (initial) {
                    vault.cancel();
                    perform(() -> {
                        ClubApi.registration();
                        return ClubApi.login("request-otp", new JSONObject().put("phone", input)).getString("phone");
                    }, number -> { challengedPhone = number; ask(number); });
                } else {
                    finishLogin("verify-otp", new JSONObject().put("phone", phone).put("code", input).put("role", "fan"));
                }
            } catch (Exception error) { failed(error); }
        });
    }

    private void finishLogin(String operation, JSONObject body) {
        // A callback can outlive a timed-out launch, including a process restart.
        // Never replace a saved session based only on the current guest UI.
        final String previous;
        try { previous = vault.restore(); }
        catch (Exception unavailable) { challengedPhone = null; useGuest(); return; }
        if (previous == null) { exchange(operation, body, null); return; }
        challengedPhone = null;
        retry.setVisibility(View.VISIBLE);
        changeDialog = new AlertDialog.Builder(this).setTitle("Υπάρχει αποθηκευμένη σύνδεση")
                .setMessage("Η νέα σύνδεση θα αντικαταστήσει την αποθηκευμένη σύνδεση σε αυτή τη συσκευή.")
                .setPositiveButton("Αντικατάσταση σύνδεσης", (d, choice) -> exchange(operation, body, previous))
                .setNegativeButton("Διατήρηση σύνδεσης", (d, choice) -> useGuest())
                .setOnCancelListener(d -> useGuest())
                .create();
        changeDialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        changeDialog.setOnDismissListener(d -> {
            if (d == changeDialog) changeDialog = null;
            updateVisibility();
        });
        changeDialog.show();
    }

    private void exchange(String operation, JSONObject body, String previous) {
        FootVersMessagingService.silence(this);
        perform(() -> {
            // An SMS challenge or player callback can outlive the original registration read.
            String club = ClubApi.registration();
            if ("exchange".equals(operation) && !club.equals(body.opt("club_id"))) throw new ClubApi.Denied();
            if (previous != null) {
                if (!previous.equals(vault.restore())) throw new ClubApi.Changed();
                try { ClubApi.disableAlerts(previous); }
                catch (ClubApi.SessionExpired expired) { /* Already ineligible for delivery. */ }
            }
            return ClubApi.login(operation, body).getString("token");
        }, credential -> {
            if (!java.util.Objects.equals(previous, vault.restore())) { useGuest(); return; }
            vault.store(credential);
            retry.setVisibility(View.GONE);
            challengedPhone = null;
            token = credential;
            load(1, false);
        });
    }

    private void logout() {
        alerts.close();
        FootVersMessagingService.silence(this);
        selected = 0;
        reset();
        signingOut = true;
        String session = token;
        perform(() -> { ClubApi.logout(session); return true; }, done -> {
            signingOut = false;
            vault.clear();
            token = null;
            load(0, false);
        });
    }

    private boolean canReport(ClubApi.Card card, String session, int version) {
        return !isFinishing() && !isDestroyed() && selected != 0 && session != null && session.equals(token)
                && items.contains(card) && card.reportable() && card.revision == version;
    }

    private void showReportDialog(AlertDialog nextDialog) {
        dialog = nextDialog;
        nextDialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        nextDialog.setOnDismissListener(closed -> {
            if (dialog == closed) dialog = null;
        });
        nextDialog.show();
    }

    private void report(ClubApi.Card card) {
        final String session = token;
        final int version = card.revision, current = revision;
        if (busy || !canReport(card, session, version)) return;
        ClubApi.ReportReason[] reasons = ClubApi.ReportReason.values();
        String[] labels = new String[reasons.length];
        for (int i = 0; i < reasons.length; i++) labels[i] = reasons[i].label;
        showReportDialog(new AlertDialog.Builder(this).setTitle("Λόγος αναφοράς ανάρτησης")
                .setItems(labels, (d, index) -> {
                    if (dialog != d || revision != current || busy || !canReport(card, session, version)) return;
                    confirmReport(card, session, version, current, reasons[index]);
                })
                .setNegativeButton("Ακύρωση", null).create());
    }

    private void confirmReport(ClubApi.Card card, String session, int version, int current, ClubApi.ReportReason reason) {
        showReportDialog(new AlertDialog.Builder(this).setTitle("Αναφορά ανάρτησης")
                .setMessage("Ανάρτηση από " + card.headline + "\nΛόγος: " + reason.label +
                        "\n\nΗ ομάδα ελέγχου του FootVers θα δει την ανάρτηση και τον λόγο της αναφοράς. " +
                        "Το όνομά σου δεν εμφανίζεται στην αναφορά.")
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αποστολή", (d, which) -> {
                    if (dialog != d || revision != current || busy || !canReport(card, session, version)) return;
                    final Object scope = reportScope;
                    perform(() -> {
                        // A queued action may outlive the private feed that opened it.
                        if (scope != reportScope) throw new ClubApi.Changed();
                        return ClubApi.report(card, version, reason, session);
                    }, result -> {
                        if (scope != reportScope || !canReport(card, session, version)) return;
                        if (result == ClubApi.ReportResult.ACCEPTED) {
                            message("Λάβαμε την αναφορά σου. Ευχαριστούμε που βοηθάς την κοινότητα.");
                        } else if (result == ClubApi.ReportResult.STALE) {
                            items.remove(card);
                            adapter.notifyDataSetChanged();
                            message("Η ανάρτηση άλλαξε ή δεν είναι διαθέσιμη. Ανανέωσε τη ροή.");
                        } else {
                            message("Η αποστολή της αναφοράς δεν επιβεβαιώθηκε. Δοκίμασε ξανά.");
                        }
                    });
                }).create());
    }

    private void block(ClubApi.Card card) {
        if (busy || token == null || card.authorId == null || !items.contains(card)) return;
        dialog = new AlertDialog.Builder(this).setTitle("Αποκλεισμός χρήστη").setMessage(card.headline)
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αποκλεισμός", (d, which) -> {
                    if (token == null || !items.contains(card)) return;
                    String session = token;
                    perform(() -> ClubApi.block(card, session), updated -> {
                        if (updated) load(selected, false);
                        else message("Ο αποκλεισμός δεν επιβεβαιώθηκε.");
                    });
                }).show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
    }

    private void like(ClubApi.Card card) {
        if (busy || token == null || !enabled("posts") || !items.contains(card)) return;
        final String session = token;
        perform(() -> ClubApi.like(card, session), result -> {
            card.liked = result.getBoolean("liked");
            card.likes = result.getLong("likes_count");
            adapter.notifyDataSetChanged();
        });
    }

    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private LinearLayout group(int orientation) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(orientation);
        row.setGravity(Gravity.CENTER_VERTICAL);
        return row;
    }
    private TextView text(String value, int size, int colour, int weight) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(colour);
        view.setTypeface(Typeface.DEFAULT, weight);
        return view;
    }
    private Button button(String label, View.OnClickListener action) {
        Button view = new Button(this);
        view.setAllCaps(false);
        view.setText(label);
        view.setTextColor(GOLD);
        view.setOnClickListener(action);
        view.setBackgroundResource(android.R.drawable.list_selector_background);
        view.setPadding(dp(6), dp(4), dp(6), dp(4));
        view.setMinWidth(dp(48)); view.setMinimumWidth(dp(48));
        view.setMinHeight(dp(48)); view.setMinimumHeight(dp(48));
        return view;
    }

    private void member(String action, ClubApi.Card card) {
        if (busy || token == null) return;
        if ("comments".equals(action) && (card == null || !items.contains(card) || !card.discussion())) return;
        Intent intent = new Intent(this, CommunityActivity.class).setAction(action);
        if (card != null) {
            intent.putExtra("post", card.id).putExtra("revision", card.revision);
            if ("video".equals(action)) intent.putExtra("path", card.videoPath);
        }
        startActivityForResult(intent, 777);
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        alerts.permissionResult(code, permissions, results);
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == 777 && resultCode == RESULT_FIRST_USER) {
            revision++;
            busy = false;
            resumePrivate = false;
            failed(new ClubApi.SessionExpired());
        }
    }
    private ImageButton shortcut(int icon, String name, View.OnClickListener action) {
        ImageButton view = new ImageButton(this);
        view.setImageResource(icon);
        view.setContentDescription(name);
        view.setTooltipText(name);
        view.setBackgroundResource(android.R.drawable.list_selector_background);
        view.setOnClickListener(action);
        view.setPadding(dp(12), dp(12), dp(12), dp(12));
        return view;
    }

    private void closeMenu() {
        AlertDialog current = menuDialog;
        menuDialog = null;
        if (current != null) current.dismiss();
    }

    private void section(LinearLayout parent, String title) {
        TextView heading = text(title, 14, GOLD, Typeface.BOLD);
        heading.setPadding(dp(16), dp(16), dp(16), dp(4));
        heading.setAccessibilityHeading(true);
        parent.addView(heading, -1, -2);
    }

    private void menuRow(LinearLayout parent, String title, String flag, Runnable action) {
        if (flag != null && !enabled(flag)) return;
        AlertDialog shown = menuDialog;
        String actor = token;
        int current = revision;
        Button row = button(title, v -> {
            if (shown != menuDialog || !shown.isShowing() || !v.isAttachedToWindow()) return;
            closeMenu();
            if (!resumed || busy || isFinishing() || isDestroyed() || current != revision
                    || !java.util.Objects.equals(actor, token) || (flag != null && !enabled(flag))) return;
            action.run();
        });
        row.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        row.setSingleLine(false);
        row.setPadding(dp(16), dp(8), dp(16), dp(8));
        row.setTextColor(WHITE);
        row.setTextSize(16);
        parent.addView(row, -1, -2);
    }

    private void openMenu() {
        if (!menu.isEnabled() || !resumed || busy || menuDialog != null || isFinishing() || isDestroyed()) return;
        // A separate focus-taking window interrupts ad exposure, without detaching the
        // feed or its Play update notice. Dismissal alone never fetches a new feed.
        LinearLayout title = group(LinearLayout.HORIZONTAL);
        title.setBackgroundColor(INK);
        title.setPadding(dp(12), dp(8), dp(8), dp(8));
        title.addView(logo(), dp(48), dp(48));
        TextView heading = text("Μενού", 20, WHITE, Typeface.BOLD);
        heading.setPadding(dp(8), 0, 0, 0);
        heading.setAccessibilityHeading(true);
        title.addView(heading, new LinearLayout.LayoutParams(0, -2, 1));
        Button close = button("Κλείσιμο", v -> closeMenu());
        close.setMaxWidth(dp(112));
        title.addView(close);
        ScrollView scroll = new ScrollView(this);
        scroll.setAccessibilityPaneTitle("Μενού FootVers");
        LinearLayout rows = group(LinearLayout.VERTICAL);
        rows.setBackgroundColor(SURFACE);
        rows.setPadding(0, 0, 0, dp(12));
        scroll.addView(rows, -1, -2);
        menuDialog = new AlertDialog.Builder(this).setCustomTitle(title).setView(scroll).create();
        menuDialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        menuDialog.setOnDismissListener(closed -> {
            if (closed == menuDialog) menuDialog = null;
        });
        if (token != null) {
            section(rows, "Κοινότητα");
            menuRow(rows, "Ομάδες και επιχειρήσεις", null, () -> member("pages", null));
            menuRow(rows, "Μηνύματα", "messages", () -> member("inbox", null));
            menuRow(rows, "Ιστορίες", "stories", () -> member("stories", null));
            menuRow(rows, "Χάρτης 3D · Λεμεσός", null, () -> member("world", null));
            menuRow(rows, "Προβλέψεις", null, () -> member("predictions", null));
            section(rows, "Λογαριασμός");
            menuRow(rows, "Το προφίλ μου", null, () -> member("profile", null));
            menuRow(rows, "Οι σαρώσεις μου", null, () -> member("scans", null));
            menuRow(rows, "Ειδοποιήσεις", null, () -> alerts.open(token));
        } else {
            section(rows, "Κοινότητα");
            menuRow(rows, "Σύνδεση στο FootVers", null, this::chooseLogin);
        }
        section(rows, "FootVers · έκδοση " + BuildConfig.VERSION_NAME);
        menuRow(rows, "Έλεγχος ενημέρωσης", null, updates::checkNow);
        if (token != null) menuRow(rows, "Αποσύνδεση", null, this::logout);
        menuDialog.show();
    }

    private ImageView logo() {
        ImageView mark = new ImageView(this);
        mark.setImageResource(R.drawable.footvers_logo);
        mark.setScaleType(ImageView.ScaleType.FIT_CENTER);
        return mark;
    }

    private View layout() {
        LinearLayout root = group(LinearLayout.VERTICAL);
        root.setBackgroundColor(INK);
        if (Build.VERSION.SDK_INT >= 30) {
            getWindow().setDecorFitsSystemWindows(false);
            root.setOnApplyWindowInsetsListener((v, insets) -> {
                android.graphics.Insets edges = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                v.setPadding(edges.left, edges.top, edges.right, edges.bottom);
                return insets;
            });
        }
        LinearLayout top = group(LinearLayout.HORIZONTAL);
        top.setPadding(dp(8), dp(4), dp(8), dp(4));
        ImageView mark = logo();
        mark.setContentDescription("FootVers");
        top.addView(mark, dp(52), dp(52));
        LinearLayout attribution = group(LinearLayout.HORIZONTAL);
        attribution.setPadding(dp(4), 0, 0, 0);
        attribution.setContentDescription("powered by ΛΕΥΤΕΡΙΑ FC");
        ImageView crest = new ImageView(this);
        crest.setImageResource(R.drawable.crest);
        attribution.addView(crest, dp(24), dp(24));
        TextView club = text("powered by\nΛΕΥΤΕΡΙΑ FC", 12, WHITE, Typeface.NORMAL);
        club.setPadding(dp(4), 0, 0, 0);
        club.setMaxLines(2);
        club.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        // Keep the crest and full-size controls when split screen or font scaling
        // leaves too little room for both lines of the attribution.
        float fullWidth = dp(34) + Math.max(club.getPaint().measureText("powered by"),
                club.getPaint().measureText("ΛΕΥΤΕΡΙΑ FC"));
        attribution.addOnLayoutChangeListener((v, l, t, r, b, ol, ot, or, ob) ->
                club.setVisibility(r - l >= fullWidth ? View.VISIBLE : View.GONE));
        attribution.addView(club, new LinearLayout.LayoutParams(0, -2, 1));
        top.addView(attribution, new LinearLayout.LayoutParams(0, -2, 1));
        refresh = shortcut(R.drawable.feed_refresh, "Ανανέωση ροής", v -> load(selected, false));
        top.addView(refresh, dp(48), dp(48));
        activity = shortcut(R.drawable.feed_activity, "Δραστηριότητα", v -> member("activity", null));
        top.addView(activity, dp(48), dp(48));
        compose = shortcut(R.drawable.feed_compose, "Νέα ανάρτηση", v -> {
            if (enabled("posts")) member("compose", null);
        });
        top.addView(compose, dp(48), dp(48));
        account = button("Σύνδεση", v -> { if (token == null) chooseLogin(); });
        account.setMaxWidth(dp(96));
        top.addView(account);
        menu = button("Μενού", v -> openMenu());
        menu.setMaxWidth(dp(80));
        menu.setTypeface(Typeface.DEFAULT_BOLD);
        top.addView(menu);
        root.addView(top);
        updates.attach(root);
        notice = text("", 15, GOLD, Typeface.NORMAL);
        notice.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        notice.setPadding(dp(16), dp(8), dp(16), dp(8));
        root.addView(notice);
        retry = button("Νέα προσπάθεια", v -> {
            if (challengedPhone != null) chooseLogin();
            else restore(SystemClock.elapsedRealtime() + 5_000);
        });
        retry.setVisibility(View.GONE);
        root.addView(retry);
        timeline = new ListView(this);
        timeline.setDividerHeight(dp(12));
        timeline.setPadding(dp(12), 0, dp(12), 0);
        arena = stadium();
        LinearLayout header = group(LinearLayout.VERTICAL);
        sponsored = new SponsoredSpot(this, () -> resumed && !busy && menuDialog == null && selected == 1 && token != null
                && enabled("ads"), business -> startActivityForResult(new Intent(this, CommunityActivity.class)
                        .setAction("pages").putExtra("business", business.toString()), 777));
        header.addView(sponsored, -1, -2);
        header.addView(arena, -1, -2);
        timeline.addHeaderView(header, null, false);
        timeline.setItemsCanFocus(true);
        timeline.setAdapter(adapter);
        root.addView(timeline, new LinearLayout.LayoutParams(-1, 0, 1));
        more = button("Περισσότερα", v -> load(selected, true));
        root.addView(more, -1, -2);
        LinearLayout bottom = group(LinearLayout.HORIZONTAL);
        bottom.setBackgroundColor(SURFACE);
        for (int i = 0; i < tabs.length; i++) {
            int tab = i;
            tabs[i] = button(TABS[i], v -> load(tab, false));
            bottom.addView(tabs[i], new LinearLayout.LayoutParams(0, -2, 1));
        }
        world = shortcut(R.drawable.feed_world, "Χάρτης 3D · Λεμεσός", v -> member("world", null));
        bottom.addView(world, dp(48), dp(48));
        root.addView(bottom);
        updateControls();
        return root;
    }

    private LinearLayout stadium() {
        LinearLayout card = group(LinearLayout.VERTICAL);
        card.setBackgroundColor(SURFACE);
        LinearLayout content = group(LinearLayout.VERTICAL);
        content.setVisibility(View.GONE);
        Button toggle = button("Άνοιγμα γηπέδου 3D", v -> {
            boolean expand = content.getVisibility() != View.VISIBLE;
            if (expand && content.getChildCount() == 0) buildStadium(content);
            content.setVisibility(expand ? View.VISIBLE : View.GONE);
            ((Button) v).setText(expand ? "Κλείσιμο γηπέδου 3D" : "Άνοιγμα γηπέδου 3D");
        });
        toggle.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        card.addView(toggle, -1, -2);
        card.addView(content, -1, -2);
        return card;
    }

    private void buildStadium(LinearLayout card) {
        Stadium scene = new Stadium(this);
        card.addView(scene, -1, dp(250));
        LinearLayout controls = group(LinearLayout.HORIZONTAL);
        Button left = button("↶", v -> scene.turn(-1));
        left.setContentDescription("Περιστροφή αριστερά");
        Button right = button("↷", v -> scene.turn(1));
        right.setContentDescription("Περιστροφή δεξιά");
        controls.addView(left);
        Button angle = button(scene.viewName() + "  ›", v -> {
            scene.elevate();
            ((Button) v).setText(scene.viewName() + "  ›");
        });
        angle.setTooltipText("Αλλαγή οπτικής");
        scene.setOnClickListener(v -> angle.performClick());
        controls.addView(angle, new LinearLayout.LayoutParams(0, -2, 1));
        controls.addView(right);
        card.addView(controls, -1, -2);
    }

    private final class Cards extends BaseAdapter {
        @Override public int getCount() { return items.size(); }
        @Override public ClubApi.Card getItem(int position) { return items.get(position); }
        @Override public long getItemId(int position) { return position; }
        @Override public View getView(int position, View recycled, ViewGroup parent) {
            ClubApi.Card card = getItem(position);
            LinearLayout row = recycled instanceof LinearLayout ? (LinearLayout) recycled : group(LinearLayout.VERTICAL);
            if (row.getTag() == card) {
                if (card.member) label((Button) row.getChildAt(row.getChildCount() - 1), card);
                return row;
            }
            row.removeAllViews();
            row.setTag(card);
            row.setBackgroundColor(SURFACE);
            row.setPadding(dp(16), dp(16), dp(16), dp(12));
            LinearLayout heading = group(LinearLayout.HORIZONTAL);
            heading.addView(text(card.headline, 18, card.member ? GOLD : WHITE, Typeface.BOLD),
                    new LinearLayout.LayoutParams(0, -2, 1));
            if (card.authorId != null) {
                Button options = button("•••", v -> block(card));
                options.setContentDescription("Αποκλεισμός χρήστη");
                heading.addView(options);
            }
            row.addView(heading);
            if (card.cover != null) {
                ImageView image = new ImageView(FootVersActivity.this);
                image.setAdjustViewBounds(true);
                image.setMaxHeight(dp(420));
                image.setPadding(0, dp(12), 0, 0);
                row.addView(image, -1, -2);
                String credential = card.member ? token : null;
                photos.execute(() -> {
                    Bitmap photo = null;
                    try { photo = ClubApi.cover(card.cover, credential); }
                    catch (Exception ignored) { /* Presentation only. Never retry using another identity. */ }
                    final Bitmap value = photo;
                    runOnUiThread(() -> {
                        if (isDestroyed() || row.getTag() != card || !items.contains(card)) return;
                        if (value != null) image.setImageBitmap(value);
                        else row.addView(text("Η εικόνα δεν είναι διαθέσιμη.", 14, WHITE, Typeface.NORMAL), 1);
                    });
                });
            }
            if (!card.body.isEmpty()) {
                TextView body = text(card.body, 16, WHITE, Typeface.NORMAL);
                body.setPadding(0, dp(12), 0, dp(4));
                row.addView(body);
            }
            if (card.member) {
                if (card.videoPath != null) row.addView(button("Αναπαραγωγή βίντεο", v -> member("video", card)));
                if (card.discussion()) row.addView(button("Σχόλια", v -> member("comments", card)));
                if (card.shareable && enabled("messages")) row.addView(button("Αποστολή σε φίλο", v -> member("share", card)));
                if (card.reportable()) row.addView(button("Αναφορά ανάρτησης", v -> report(card)));
                Button reaction = button("", v -> like(card));
                label(reaction, card);
                row.addView(reaction);
            }
            return row;
        }
        private void label(Button reaction, ClubApi.Card card) {
            reaction.setEnabled(enabled("posts"));
            reaction.setText((card.liked ? "♥ " : "♡ ") + card.likes);
            reaction.setContentDescription((card.liked ? "Αφαίρεση Μου αρέσει, " : "Μου αρέσει, ") + card.likes);
        }
    }
}
