package cy.lefteria.footvers;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.TextUtils;
import android.view.View;
import android.widget.Button;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONObject;

import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.function.BooleanSupplier;
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** One server-selected promotion in the signed-in discovery feed. Independent of ordinary feed requests. */
final class SponsoredSpot extends LinearLayout {
    private final Activity host;
    private final BooleanSupplier canOpen;
    private final Consumer<UUID> openPage;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private Future<?> pending;
    private volatile int generation;
    private boolean attempted;
    private long deadline;

    SponsoredSpot(Activity host, BooleanSupplier canOpen, Consumer<UUID> openPage) {
        super(host);
        this.host = host;
        this.canOpen = canOpen;
        this.openPage = openPage;
        setOrientation(VERTICAL);
        setVisibility(GONE);
        setSaveFromParentEnabled(false);
        setImportantForAutofill(IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        if (android.os.Build.VERSION.SDK_INT >= 30)
            setImportantForContentCapture(IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
    }

    private boolean current(int ticket, String token) {
        if (ticket != generation || host.isDestroyed() || host.isFinishing()) return false;
        try { return token != null && token.equals(new SessionVault(host).restore()); }
        catch (Exception unavailable) { return false; }
    }

    void request(String token) {
        if (attempted || token == null || worker.isShutdown()) return;
        attempted = true;
        int ticket = ++generation;
        pending = worker.submit(() -> {
            try {
                if (!current(ticket, token)) return;
                WorldCatalog.Clock clock = new WorldCatalog.Clock();
                JSONObject response = ClubApi.world("/sponsored", new JSONObject(), token, clock);
                if (response.isNull("item")) return;
                JSONObject item = response.getJSONObject("item");
                clock.validate();
                long end = Math.min(clock.snapshotEnd(), clock.deadline(WorldCatalog.time(item, "until")));
                UUID business = PostComments.uuid(item.get("business_id"));
                UUID campaign = PostComments.uuid(item.get("campaign_id"));
                UUID delivery = PostComments.uuid(item.get("delivery_id"));
                if (!(item.get("name") instanceof String name) || name.trim().isEmpty()
                        || !(item.get("copy") instanceof String copy)) return;
                ClubApi.Card post = item.isNull("post") ? null : ClubApi.businessPost(item.getJSONObject("post"), false);
                String body = post == null || post.body.trim().isEmpty() ? copy : post.body;
                if (post == null && body.trim().isEmpty()) return;
                if (end <= SystemClock.elapsedRealtime() || !current(ticket, token)) return;
                BusinessSignals signals = BusinessSignals.paid(business, campaign, delivery, token, end);
                ui.post(() -> {
                    if (ticket != generation || end <= SystemClock.elapsedRealtime() || !current(ticket, token)) return;
                    deadline = end;
                    render(name, body, business, signals, post != null, ticket, token);
                    ui.postDelayed(() -> { if (ticket == generation) clear(); },
                            Math.max(0, deadline - SystemClock.elapsedRealtime()));
                });
                if (post != null && post.cover != null && current(ticket, token)) {
                    Bitmap image = ClubApi.cover(post.cover, token);
                    if (image == null) return;
                    ui.post(() -> {
                        if (ticket != generation || end <= SystemClock.elapsedRealtime()
                                || !current(ticket, token) || getChildCount() != 1) return;
                        LinearLayout panel = (LinearLayout) getChildAt(0);
                        ImageView picture = new ImageView(host);
                        picture.setContentDescription(post.videoPath == null ? "Εικόνα ανάρτησης" : "Προεπισκόπηση βίντεο");
                        picture.setMaxHeight(dp(200));
                        picture.setAdjustViewBounds(true);
                        picture.setScaleType(ImageView.ScaleType.FIT_CENTER);
                        picture.setImageBitmap(image);
                        panel.addView(picture, 2, new LayoutParams(-1, -2));
                    });
                }
            } catch (Exception suppressed) {
                // Ad delivery and media are optional. Never retry under another session or pause the feed.
            }
        });
    }

    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }

    private TextView label(String value, int size, int color, boolean bold) {
        TextView text = new TextView(host);
        text.setText(value);
        text.setTextSize(size);
        text.setTextColor(color);
        if (bold) text.setTypeface(Typeface.DEFAULT_BOLD);
        text.setPadding(0, dp(4), 0, dp(6));
        return text;
    }

    private void render(String name, String body, UUID business, BusinessSignals signals,
                        boolean boosted, int ticket, String token) {
        LinearLayout panel = new LinearLayout(host);
        panel.setOrientation(VERTICAL);
        panel.setPadding(dp(16), dp(12), dp(16), dp(12));
        GradientDrawable chrome = new GradientDrawable();
        chrome.setColor(SURFACE);
        chrome.setCornerRadius(dp(16));
        chrome.setStroke(dp(1), GOLD);
        panel.setBackground(chrome);
        panel.addView(label(boosted ? "Χορηγούμενη ανάρτηση" : "Χορηγούμενη διαφήμιση", 14, GOLD, true));
        TextView heading = label(name, 20, WHITE, true);
        heading.setAccessibilityHeading(true);
        panel.addView(heading);
        if (!body.isEmpty()) {
            TextView detail = label(body, 16, WHITE, false);
            detail.setMaxLines(5);
            detail.setEllipsize(TextUtils.TruncateAt.END);
            panel.addView(detail);
        }
        Button visit = new Button(host);
        visit.setAllCaps(false);
        visit.setText("Άνοιγμα σελίδας");
        visit.setContentDescription("Άνοιγμα σελίδας · " + name);
        visit.setMinHeight(dp(48));
        visit.setTextColor(INK);
        visit.setBackgroundTintList(android.content.res.ColorStateList.valueOf(GOLD));
        visit.setOnClickListener(v -> {
            if (ticket != generation || !canOpen.getAsBoolean()) return;
            if (deadline <= SystemClock.elapsedRealtime() || !current(ticket, token)) { clear(); return; }
            signals.click(panel);
            openPage.accept(business);
        });
        panel.addView(visit);
        addView(panel);
        setVisibility(VISIBLE);
        signals.impression(panel);
    }

    private void clear() {
        generation++;
        ui.removeCallbacksAndMessages(null);
        if (pending != null) pending.cancel(true);
        pending = null;
        deadline = 0;
        removeAllViews();
        setVisibility(GONE);
    }

    void reset() { attempted = false; clear(); }
    void close() { clear(); worker.shutdownNow(); }
}
