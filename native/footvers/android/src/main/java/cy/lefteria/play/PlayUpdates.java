package cy.lefteria.play;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

/** Inline, optional update notices. No accounts, push notifications or startup dependencies. */
public final class PlayUpdates {
    private final Activity host;
    private final String app;
    private final int installed;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private LinearLayout banner;
    private boolean foreground, pending, manual;
    private int generation;
    private int offered = PlayDecision.UNKNOWN;
    private long checked = -1;

    public PlayUpdates(Activity host, String app, int installed) {
        this.host = host;
        this.app = app;
        this.installed = installed;
    }

    /** Replace a transient screen without retaining its controls or asynchronous replies. */
    public void attach(LinearLayout parent) {
        detach();
        banner = new LinearLayout(host);
        banner.setOrientation(LinearLayout.VERTICAL);
        banner.setVisibility(View.GONE);
        banner.setBackgroundColor(0xff211d12);
        banner.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        parent.addView(banner, -1, -2);
        if (foreground) schedule();
    }

    public void detach() {
        cancel();
        banner = null;
    }

    public void foreground(boolean active) {
        if (foreground == active) return;
        foreground = active;
        if (!active) cancel();
        else if (banner != null) schedule();
    }

    private void cancel() {
        ++generation;
        pending = manual = false;
        ui.removeCallbacksAndMessages(null);
        if (banner != null) {
            banner.setVisibility(View.GONE);
            banner.removeAllViews();
        }
    }

    private void schedule() {
        // Wait until the activity has finished presenting its ordinary controls.
        ui.postDelayed(() -> check(false), 500);
    }

    private boolean ready() {
        return foreground && banner != null && banner.isAttachedToWindow() &&
                !host.isFinishing() && !host.isDestroyed() && app.equals(host.getPackageName()) &&
                PlayDecision.product(app);
    }

    public void checkNow() { check(true); }

    private void check(boolean explicit) {
        if (!ready()) return;
        if (pending) {
            if (explicit) { manual = true; checking(); }
            return;
        }
        if (!PlayDecision.due(checked, SystemClock.elapsedRealtime(), explicit)) {
            if (offered > 0) display(false);
            return;
        }
        cancel();
        int request = generation;
        pending = true;
        manual = explicit;
        if (manual) checking();
        ui.postDelayed(() -> finish(request, PlayDecision.UNKNOWN), 10_000);
        try {
            PlayLookup.query(host, installed, result -> finish(request, result));
        } catch (RuntimeException unavailable) {
            finish(request, PlayDecision.UNKNOWN);
        }
    }

    private void finish(int request, int result) {
        if (!pending || request != generation) return;
        ui.removeCallbacksAndMessages(null);
        pending = false;
        if (!ready()) return;
        checked = SystemClock.elapsedRealtime();
        offered = result;
        display(manual);
    }

    private SharedPreferences preferences() {
        return host.getSharedPreferences("play-update", Activity.MODE_PRIVATE);
    }

    private void display(boolean explicit) {
        if (offered <= 0) {
            if (explicit) notice(offered == PlayDecision.CURRENT
                    ? "Δεν υπάρχει νεότερη έκδοση στο Google Play."
                    : "Ο έλεγχος στο Google Play δεν είναι διαθέσιμος. Δοκίμασε αργότερα.");
            return;
        }
        if (!explicit && !PlayDecision.show(offered, preferences().getInt("version", 0),
                preferences().getLong("time", 0), System.currentTimeMillis())) return;
        message("Διατίθεται νέα έκδοση στο Google Play.");
        LinearLayout row = new LinearLayout(host);
        row.setGravity(Gravity.CENTER_VERTICAL);
        action(row, "Ενημέρωση", () -> {
            if (openStore(host, app)) dismiss();
            else notice("Δεν άνοιξε το Google Play. Δοκίμασε ξανά αργότερα.");
        });
        action(row, "Αργότερα", this::dismiss);
        banner.addView(row, -1, -2);
    }

    private void dismiss() {
        preferences().edit().putInt("version", offered).putLong("time", System.currentTimeMillis()).apply();
        cancel();
    }

    private void checking() { message("Έλεγχος για ενημέρωση στο Google Play…"); }

    private void notice(String text) {
        message(text);
        action(banner, "Κλείσιμο", this::cancel);
    }

    private void message(String text) {
        banner.removeAllViews();
        TextView title = new TextView(host);
        title.setText(text);
        title.setTextSize(15);
        title.setTypeface(Typeface.DEFAULT_BOLD);
        title.setGravity(Gravity.CENTER);
        title.setTextColor(0xffffffff);
        title.setPadding(dp(12), dp(10), dp(12), dp(4));
        banner.addView(title, -1, -2);
        banner.setVisibility(View.VISIBLE);
    }

    private void action(LinearLayout parent, String label, Runnable run) {
        Button button = new Button(host);
        button.setAllCaps(false);
        button.setText(label);
        button.setTextColor(0xfff6bb38);
        button.setBackgroundResource(android.R.drawable.list_selector_background);
        button.setMinimumHeight(dp(48));
        button.setMinHeight(dp(48));
        button.setOnClickListener(v -> { if (ready() && v.isAttachedToWindow()) run.run(); });
        if (parent == banner) parent.addView(button, -1, -2);
        else parent.addView(button, new LinearLayout.LayoutParams(0, -2, 1));
    }

    private int dp(int value) { return Math.round(value * host.getResources().getDisplayMetrics().density); }

    /** No caller-controlled destination, redirect parameter, campaign tag or login data. */
    public static boolean openStore(Activity host, String product) {
        if (!PlayDecision.product(product)) return false;
        Uri uri = Uri.parse("https://play.google.com/store/apps/details?id=" + product);
        try {
            host.startActivity(new Intent(Intent.ACTION_VIEW, uri).setPackage("com.android.vending"));
            return true;
        } catch (RuntimeException noPlayApp) {
            try {
                host.startActivity(new Intent(Intent.ACTION_VIEW, uri).addCategory(Intent.CATEGORY_BROWSABLE));
                return true;
            } catch (RuntimeException unavailable) { return false; }
        }
    }
}
