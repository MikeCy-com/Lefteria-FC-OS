package cy.lefteria.footvers;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.RippleDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.AbsListView;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.HorizontalScrollView;
import android.widget.ImageButton;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONObject;

import cy.lefteria.play.PlayUpdates;
import cy.lefteria.footvers.FeedDestination.Group;
import cy.lefteria.footvers.FeedDestination.Guide;
import cy.lefteria.footvers.FeedDestination.Place;
import cy.lefteria.footvers.FeedDestination.Read;
import cy.lefteria.footvers.FeedDestination.Step;
import cy.lefteria.footvers.FeedDestination.Tool;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.EnumMap;
import java.util.EnumSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

import static cy.lefteria.footvers.FeedPolicy.Mark;
import static cy.lefteria.footvers.FeedPolicy.REPOSTS;
import static cy.lefteria.footvers.FeedPolicy.SAVED;
import static cy.lefteria.footvers.FeedPolicy.TAG;
import static cy.lefteria.footvers.FeedPolicy.TOPICS;

/** Native, read-through FootVers client. The OS is the only content and account authority. */
public final class FootVersActivity extends Activity {
    private static final int INK = 0xff080808, SURFACE = 0xff121212, WHITE = 0xffffffff, GOLD = 0xfff6bb38;
    private static final int FEED_ACCENT = 0xff70ff28; // Stadium lime
    private static final String[] TABS = {"Νέα", "Για εσένα", "Ακολουθείς"};
    private final ExecutorService requests = Executors.newSingleThreadExecutor();
    // Paging must not queue a block, report or sign-out behind a stalled connection.
    private final ExecutorService pages = Executors.newSingleThreadExecutor();
    private Future<?> pendingPage;
    private final FeedPolicy.Paging paging = new FeedPolicy.Paging();
    private boolean scrolling, skipSponsored;
    private Read feedRead = Read.IDLE;
    // A stalled HTTPS read must never queue a guest action or login behind it.
    // One extra worker allows an explicit retry while cancellation unwinds.
    private final ThreadPoolExecutor launches = new ThreadPoolExecutor(0, 2, 10, TimeUnit.SECONDS,
            new java.util.concurrent.SynchronousQueue<>());
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final PlayUpdates updates = new PlayUpdates(this, "cy.lefteria.footvers", BuildConfig.VERSION_CODE);
    private final Runnable timeout = this::useGuest;
    private Future<?> startup;
    private final ThreadPoolExecutor photos = new ThreadPoolExecutor(2, 2, 0, TimeUnit.MILLISECONDS,
            new ArrayBlockingQueue<>(20), new ThreadPoolExecutor.AbortPolicy());
    private final List<ClubApi.Card> items = new ArrayList<>();
    private final Button[] tabs = new Button[TABS.length];
    private final Cards adapter = new Cards();
    private TextView notice, collectionTitle;
    private LinearLayout arena, detail;
    private DockRail dock;
    private HorizontalScrollView channels;
    private Button videos, collections;
    private ImageButton discover, menu, back, detailVideos;
    private final FeedDestination.Route route = new FeedDestination.Route();
    private Place discoveryPlace;
    private int interaction;
    private Runnable removeChannelBack;
    private Object dockScope;
    private List<FeedDestination> destinations = java.util.Collections.emptyList();
    private JSONObject settings;
    private String clubName = "τον σύλλογο";
    private Button retry;
    private LinearLayout footer;
    private ImageButton refresh, activity;
    private NativeAlerts alerts;
    private SponsoredSpot sponsored;
    private boolean resumed, feedPresented;
    private ListView timeline;
    private SessionVault vault;
    private String token, challengedPhone, currentTag;
    private int selected, revision;
    private boolean busy, resumePrivate, signingOut;
    private AlertDialog dialog, changeDialog, menuDialog;
    private volatile Object feedScope = new Object();
    private View contentAfterLaunch;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        long end = SystemClock.elapsedRealtime() + 5_000;
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        NativeMedia.prepare(this);
        vault = new SessionVault(this);
        alerts = new NativeAlerts(this, requests, () -> token, () -> failed(new ClubApi.SessionExpired()));
        View content = layout();
        if (!received(getIntent(), true)) restore(end, false);
        // A player callback is an interactive exchange, outside the startup budget.
        if (state == null && startup != null) {
            contentAfterLaunch = content;
            setContentView(new FootVersLoader(this, photos));
        } else {
            setContentView(content);
        }
    }

    private void restore(long end, boolean retrying) {
        if (busy || token != null || challengedPhone != null) return;
        int current = ++revision;
        busy = true;
        retry.setVisibility(View.GONE);
        reset();
        skipSponsored = retrying;
        message("Παρακαλώ περίμενε…");
        ui.postDelayed(timeout, Math.max(0, end - SystemClock.elapsedRealtime()));
        try {
            startup = launches.submit(() -> {
                boolean readingNews = false;
                try {
                    String saved = vault.restore();
                    readingNews = saved == null;
                    if (expired(end)) return;
                    if (saved != null) ClubApi.registration();
                    if (expired(end)) return;
                    JSONObject flags;
                    try { flags = ClubApi.settings(); }
                    catch (Exception unavailable) { flags = null; }
                    if (expired(end)) return;
                    ClubApi.Page page = saved == null ? ClubApi.news() : ClubApi.social(FeedPolicy.FOR_YOU, 0, saved);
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
                    boolean publicFeed = readingNews;
                    ui.post(() -> {
                        if (current != revision || isDestroyed()) return;
                        useGuest();
                        if (expired(end)) return;
                        if (publicFeed) {
                            retry.setVisibility(View.GONE);
                            failedRead(error);
                            updateControls();
                        } else {
                            failed(error);
                        }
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
        token = null; settings = null; selected = 0; currentTag = null;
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
        syncChannelBack();
        updateVisibility();
        showSponsored();
    }

    @Override protected void onPause() {
        interaction++;
        resumed = false;
        syncChannelBack();
        closeMenu();
        updates.foreground(false);
        sponsored.reset();
        super.onPause();
    }

    private void showSponsored() {
        if (!resumed || skipSponsored || !feedPresented || token == null || selected != 1 || !enabled("ads")) return;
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
            load(selected);
        }
    }

    @Override protected void onDestroy() {
        closeMenu();
        updates.detach();
        sponsored.close();
        alerts.close();
        feedScope = null;
        revision++;
        if (dialog != null) dialog.dismiss();
        if (changeDialog != null) changeDialog.dismiss();
        ui.removeCallbacks(timeout);
        launches.shutdownNow();
        pages.shutdownNow();
        requests.shutdownNow();
        photos.shutdownNow();
        super.onDestroy();
    }

    private void reset() {
        feedPresented = false;
        // Only a successful first page can enable features for the new feed.
        // Transient pagination failures keep the current feed and its settings.
        settings = null;
        sponsored.reset();
        feedScope = new Object();
        photos.getQueue().clear();
        items.clear();
        cancelPage();
        paging.received(-1, false);
        feedRead = Read.IDLE;
        skipSponsored = false;
        scrolling = false;
        adapter.notifyDataSetChanged();
        timeline.setSelection(0);
        updateControls();
    }

    private void updateControls() {
        closeMenu();
        updateVisibility();
        boolean member = token != null;
        activity.setVisibility(member ? View.VISIBLE : View.GONE);
        activity.setEnabled(!busy);
        discover.setVisibility(member ? View.VISIBLE : View.GONE);
        discover.setEnabled(!busy);
        arena.setVisibility(member && selected == 0 && feedPresented ? View.VISIBLE : View.GONE);
        refresh.setEnabled(!busy);
        retry.setEnabled(!busy);
        videos.setVisibility(member ? View.VISIBLE : View.GONE);
        videos.setEnabled(!busy);
        if (!member) {
            route.reset();
            discoveryPlace = null;
        }
        collections.setVisibility(member ? View.VISIBLE : View.GONE);
        collections.setEnabled(!busy);
        boolean activeCollection = FeedDestination.collections(member).contains(selected);
        if (collections.isSelected() != activeCollection) {
            collections.setSelected(activeCollection);
            collections.setCompoundDrawablesWithIntrinsicBounds(
                    activeCollection ? R.drawable.feed_bookmarked : R.drawable.feed_bookmark, 0, 0, 0);
        }
        back.setContentDescription("Επιστροφή · " + TABS[route.root()]);
        boolean nested = selected >= SAVED;
        detail.setVisibility(nested ? View.VISIBLE : View.GONE);
        channels.setVisibility(nested ? View.GONE : View.VISIBLE);
        back.setEnabled(!busy);
        detailVideos.setEnabled(!busy);
        syncChannelBack();
        updateDock();
        collectionTitle.setText(selected == TAG ? "#" + currentTag : collectionLabel(selected));
        if (member) retry.setVisibility(View.GONE);
        updatePaging();
        for (int i = 0; i < tabs.length; i++) {
            boolean requiresLogin = !member && i != 0;
            tabs[i].setContentDescription(requiresLogin ? TABS[i] + " · Χρειάζεται σύνδεση" : TABS[i]);
            Drawable lock = null;
            if (requiresLogin) {
                lock = getDrawable(android.R.drawable.ic_lock_lock).mutate();
                lock.setTint(WHITE);
                lock.setBounds(0, 0, dp(16), dp(16));
                tabs[i].setCompoundDrawablePadding(dp(5));
            }
            tabs[i].setCompoundDrawablesRelative(lock, null, null, null);
            tabs[i].setSelected(i == selected);
            tabs[i].setTextColor(i == selected ? FEED_ACCENT : WHITE);
            tabs[i].setTypeface(i == selected ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
            tabs[i].setEnabled(!busy);
            tabs[i].setBackground(pill(i == selected ? 0x2570ff28 : 0x00000000));
            if (i == selected) {
                Button active = tabs[i];
                active.post(() -> {
                    if (active.isSelected() && channels.isShown()) {
                        int start = active.getLeft();
                        int end = active.getRight() - channels.getWidth();
                        channels.scrollTo(Math.max(end, Math.min(start, channels.getScrollX())), 0);
                    }
                });
            }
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
        perform(action, accepted, this::failed);
    }

    private <T> void perform(Callable<T> action, Result<T> accepted, java.util.function.Consumer<Exception> onFailure) {
        if (busy) return;
        cancelPage();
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
                    catch (Exception error) { onFailure.accept(error); }
                    updateControls();
                    // Sign-in can start the first feed request in the same callback.
                    if (!busy) finishLaunch();
                });
            } catch (Exception error) {
                runOnUiThread(() -> {
                    if (revision != current || isDestroyed()) return;
                    busy = false;
                    onFailure.accept(error);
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
            vault.clear(); token = null; settings = null; selected = 0; currentTag = null;
            retry.setVisibility(View.GONE);
            reset();
            message("Η σύνδεσή σου έληξε. Συνδέσου ξανά.");
        } else if (signingOut) {
            message("Η αποσύνδεση δεν επιβεβαιώθηκε. Δοκίμασε ξανά.");
        } else if (error instanceof ClubApi.Limited) {
            message("Έφτασες το όριο ενεργειών. Δοκίμασε αργότερα.");
        } else if (error instanceof ClubApi.InputError) {
            message("Έλεγξε τα στοιχεία ή τον κωδικό που έδωσες.");
        } else if (error instanceof ClubApi.Changed && selected != 0) {
            reset();
            message("");
            feedRead = Read.CHANGED;
            updatePaging();
        } else if (error instanceof ClubApi.Denied) {
            reset();
            message("Δεν υπάρχει πρόσβαση σε αυτή την ενέργεια.");
        } else if (BuildConfig.ORIGIN.endsWith(".invalid") || BuildConfig.ISSUER.endsWith(".invalid")) {
            retry.setVisibility(View.GONE);
            message("Το FootVers δεν έχει ρυθμιστεί για αυτόν τον σύλλογο.");
        } else {
            message("Η ενέργεια δεν ολοκληρώθηκε. Έλεγξε τη σύνδεσή σου και δοκίμασε ξανά.");
        }
        signingOut = false;
    }

    private void failedRead(Exception error) {
        if (error instanceof ClubApi.Denied || error instanceof ClubApi.SessionExpired
                || error instanceof ClubApi.Changed || error instanceof ClubApi.InputError
                || BuildConfig.ORIGIN.endsWith(".invalid") || BuildConfig.ISSUER.endsWith(".invalid")) {
            if (error instanceof ClubApi.InputError) reset();
            failed(error);
            return;
        }
        // Keep the list and cursor. Only a new explicit GET can retry a failed page.
        feedRead = error instanceof ClubApi.Limited ? Read.LIMITED : Read.FAILED;
        if (!feedPresented) message("");
    }

    private Place visibleRoot() {
        if (token == null || selected >= SAVED || !feedPresented) return null;
        for (int i = 0; i < timeline.getChildCount(); i++) {
            View child = timeline.getChildAt(i);
            if (!(child instanceof FeedRow row) || row.bound == null || !items.contains(row.bound)
                    || child.getBottom() <= timeline.getPaddingTop()
                    || child.getTop() >= timeline.getHeight() - timeline.getPaddingBottom()) continue;
            return new Place(selected, row.bound.id, row.bound.revision);
        }
        return null;
    }

    private void load(int tab) { load(tab, false); }

    private void load(int tab, boolean retrying) {
        load(tab, retrying, tab >= SAVED ? visibleRoot() : null);
    }

    private void load(int tab, boolean retrying, Place visible) {
        if (busy) return;
        if (tab != 0 && token == null) { chooseLogin(tab); return; }
        boolean returning = selected >= SAVED && tab < SAVED;
        Place target = route.move(token != null, selected, tab, visible);
        selected = tab;
        if (tab != TAG) currentTag = null;
        retry.setVisibility(View.GONE);
        reset();
        skipSponsored = retrying || returning;
        final Object source = feedScope;
        final int before = interaction;
        final String session = token, tag = currentTag;
        perform(() -> {
            JSONObject controls;
            try { controls = ClubApi.settings(); }
            catch (Exception unavailable) { controls = null; }
            ClubApi.Page page = tab == 0 ? ClubApi.news() : ClubApi.social(tab, 0, session, tag, null);
            page.settings = controls;
            return page;
        }, page -> {
            if (!FeedPolicy.sameView(source, feedScope, tab, selected, session, token)) return;
            display(page);
            // Resolve once, synchronously, against this validated first page only.
            if (target == null || !feedPresented || before != interaction || !readyToNavigate()) return;
            for (int i = 0; i < items.size(); i++) {
                ClubApi.Card row = items.get(i);
                if (target.matches(token != null, selected, row.id, row.revision)) {
                    timeline.setSelectionFromTop(timeline.getHeaderViewsCount() + i, 0);
                    break;
                }
            }
        }, error -> {
            if (FeedPolicy.sameView(source, feedScope, tab, selected, session, token)) failedRead(error);
        });
    }

    private void cancelPage() {
        if (pendingPage != null) pendingPage.cancel(true);
        pendingPage = null;
    }

    private Guide currentGuide() {
        if (busy || pendingPage != null) return null;
        return FeedDestination.guide(token != null, selected, feedRead, items.isEmpty(), paging.next);
    }

    private void updatePaging() {
        footer.removeAllViews();
        if (pendingPage != null) {
            TextView waiting = text("Φόρτωση αναρτήσεων…", 15, WHITE, Typeface.NORMAL);
            waiting.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
            waiting.setGravity(Gravity.CENTER);
            waiting.setMinHeight(dp(48));
            footer.addView(waiting, -1, -2);
            return;
        }
        Guide guide = currentGuide();
        if (guide == null) return;
        LinearLayout panel = group(LinearLayout.VERTICAL);
        if (!guide.title().isEmpty()) {
            GradientDrawable surface = new GradientDrawable();
            surface.setColor(SURFACE);
            surface.setCornerRadius(dp(16));
            panel.setBackground(surface);
            panel.setPadding(dp(18), dp(18), dp(18), dp(10));
            TextView title = text(guide.title(), 19, WHITE, Typeface.BOLD);
            title.setAccessibilityHeading(true);
            title.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
            panel.addView(title, -1, -2);
            TextView detail = text(guide.detail(), 15, 0xffc7c7c7, Typeface.NORMAL);
            detail.setPadding(0, dp(8), 0, dp(16));
            panel.addView(detail, -1, -2);
        }
        Object source = feedScope;
        int channel = selected;
        String session = token;
        for (Step step : guide.actions()) {
            Button choice = button(step.label, v -> {
                if (!readyToNavigate() || !v.isAttachedToWindow()
                        || !FeedPolicy.sameView(source, feedScope, channel, selected, session, token)
                        || !guide.equals(currentGuide())) return;
                switch (step) {
                    case MORE, RETRY_PAGE -> appendPage();
                    case RETRY, REFRESH -> load(channel, true);
                    case STADIUM -> guestStadium();
                    case EXPLORE -> member("discover", null);
                    case FOR_YOU -> load(FeedPolicy.FOR_YOU);
                    case SAVED -> load(FeedPolicy.SAVED);
                    case REPOSTS -> load(FeedPolicy.REPOSTS);
                }
            });
            boolean primary = guide.actions().get(0) == step && step != Step.MORE;
            choice.setBackground(pill(primary ? FEED_ACCENT : 0x00000000));
            choice.setTextColor(primary ? INK : FEED_ACCENT);
            choice.setTypeface(Typeface.DEFAULT_BOLD);
            choice.setTextSize(15);
            panel.addView(choice, -1, -2);
        }
        footer.addView(panel, -1, -2);
    }

    private void appendPage() {
        if (!readyToNavigate() || token == null || selected == 0 || !feedPresented
                || pendingPage != null || paging.next <= 0) return;
        int channel = selected, offset = paging.next, generation = revision;
        String session = token, tag = currentTag;
        Object scope = feedScope;
        paging.request();
        pendingPage = pages.submit(() -> {
            ClubApi.Page result = null;
            Exception failure = null;
            try {
                if (scope != feedScope || !session.equals(vault.restore())) throw new ClubApi.Denied();
                result = ClubApi.social(channel, offset, session, tag, null);
                if (!session.equals(vault.restore())) throw new ClubApi.Denied();
            } catch (Exception error) { failure = error; }
            final ClubApi.Page page = result;
            final Exception error = failure;
            ui.post(() -> {
                if (generation != revision || offset != paging.next || pendingPage == null || isDestroyed()
                        || !FeedPolicy.sameView(scope, feedScope, channel, selected, session, token)) return;
                pendingPage = null;
                if (error == null) display(page);
                else failedRead(error);
                updatePaging();
            });
        });
        updatePaging();
    }

    private void display(ClubApi.Page page) {
        boolean first = !feedPresented;
        if (first) settings = page.settings;
        if (page.clubName != null) clubName = page.clubName;
        int previous = items.size();
        LinkedHashMap<String, ClubApi.Card> seen = new LinkedHashMap<>();
        for (ClubApi.Card row : items) seen.put(row.id, row);
        for (ClubApi.Card card : page.items) {
            ClubApi.Card prior = seen.putIfAbsent(card.id, card);
            if (prior != null && card.member && (!card.post.sameRevision(prior.post)
                    || !Arrays.equals(card.slots, prior.slots))) {
                failed(new ClubApi.Changed());
                return;
            }
        }
        items.clear();
        items.addAll(seen.values());
        paging.received(page.next, items.size() > previous);
        feedRead = page.partial ? Read.PARTIAL : Read.READY;
        adapter.notifyDataSetChanged();
        feedPresented = true;
        // A page continuation never requests a second sponsored placement.
        if (first) showSponsored();
    }

    private void chooseLogin() { chooseLogin(0); }

    private void chooseLogin(int channel) {
        if (busy || token != null) return;
        if (challengedPhone != null) { ask(challengedPhone); return; }
        ScrollView scroll = new ScrollView(this);
        LinearLayout panel = group(LinearLayout.VERTICAL);
        panel.setBackgroundColor(INK);
        panel.setPadding(dp(18), dp(12), dp(18), dp(10));
        scroll.addView(panel, -1, -2);
        LinearLayout heading = group(LinearLayout.HORIZONTAL);
        heading.addView(logo(), dp(58), dp(58));
        TextView title = text("Σύνδεση στο FootVers", 19, WHITE, Typeface.BOLD);
        title.setPadding(dp(10), 0, 0, 0);
        title.setAccessibilityHeading(true);
        heading.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        panel.addView(heading, -1, -2);
        if (channel > 0 && channel < TABS.length) {
            TextView detail = text("Η ροή «" + TABS[channel] + "» είναι διαθέσιμη μετά τη σύνδεση.",
                    15, 0xffc7c7c7, Typeface.NORMAL);
            detail.setPadding(0, dp(6), 0, dp(10));
            panel.addView(detail, -1, -2);
        }
        AlertDialog choices = new AlertDialog.Builder(this).setView(scroll).create();
        accessGroup(panel, "Παίκτης συλλόγου");
        accessChoice(panel, choices, "Συνέχεια με " + clubName, R.drawable.crest, false,
                () -> perform(ClubApi::registration, club -> {
                    String url = vault.begin(club);
                    try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url)).addCategory(Intent.CATEGORY_BROWSABLE)); }
                    catch (Exception error) { vault.cancel(); throw error; }
                }));
        accessGroup(panel, "Φίλαθλος");
        accessChoice(panel, choices, "Σύνδεση με SMS", R.drawable.feed_inbox, true, () -> ask(null));
        if (enabled("registration"))
            accessChoice(panel, choices, "Δημιουργία λογαριασμού", R.drawable.feed_add, false, () -> {
                if (enabled("registration")) signup();
            });
        Button dismiss = button("Συνέχεια ως επισκέπτης", v -> choices.dismiss());
        dismiss.setTextColor(WHITE);
        panel.addView(dismiss, -1, -2);
        dialog = choices;
        choices.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        choices.show();
    }

    private void accessGroup(LinearLayout panel, String label) {
        TextView heading = text(label, 15, FEED_ACCENT, Typeface.BOLD);
        heading.setPadding(0, dp(12), 0, dp(6));
        heading.setAccessibilityHeading(true);
        panel.addView(heading, -1, -2);
    }

    private void accessChoice(LinearLayout panel, AlertDialog sheet, String label, int symbol, boolean primary,
                              Runnable action) {
        int origin = revision;
        Button choice = button(label, v -> {
            if (dialog != sheet || !sheet.isShowing() || token != null || !resumed || busy || origin != revision
                    || isFinishing() || isDestroyed()) return;
            sheet.dismiss();
            action.run();
        });
        choice.setSingleLine(false);
        choice.setBackground(pill(primary ? FEED_ACCENT : 0xff202222));
        choice.setTextColor(primary ? INK : WHITE);
        choice.setTextSize(15);
        choice.setTypeface(Typeface.DEFAULT_BOLD);
        choice.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        choice.setPadding(dp(14), dp(12), dp(14), dp(12));
        Drawable icon = getDrawable(symbol).mutate();
        if (symbol != R.drawable.crest) icon.setTint(primary ? INK : FEED_ACCENT);
        icon.setBounds(0, 0, dp(24), dp(24));
        choice.setCompoundDrawablesRelative(icon, null, null, null);
        choice.setCompoundDrawablePadding(dp(12));
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1, -2);
        params.bottomMargin = dp(8);
        panel.addView(choice, params);
    }

    private boolean enabled(String flag) { return settings != null && settings.optBoolean(flag, false); }

    private static void guide(Runnable render, EditText... fields) {
        android.text.TextWatcher watcher = new android.text.TextWatcher() {
            public void beforeTextChanged(CharSequence value, int start, int count, int after) {}
            public void onTextChanged(CharSequence value, int start, int before, int count) {}
            public void afterTextChanged(android.text.Editable value) { render.run(); }
        };
        for (EditText field : fields) field.addTextChangedListener(watcher);
        render.run();
    }

    private static String birthHint(String date) {
        try {
            if (!java.time.LocalDate.parse(date).isAfter(java.time.LocalDate.now())) return "";
        } catch (java.time.DateTimeException invalid) { /* Partial or impossible date. */ }
        return "Γράψε την ημερομηνία γέννησης στη μορφή ΕΕΕΕ-ΜΜ-ΗΗ.";
    }

    private EditText registrationField(LinearLayout fields, String hint, int max) {
        EditText field = new EditText(this);
        TextView caption = new TextView(this);
        caption.setText(hint);
        field.setId(View.generateViewId());
        caption.setLabelFor(field.getId());
        fields.addView(caption);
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
        TextView guidance = new TextView(this);
        guidance.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        form.addView(guidance);
        android.widget.ScrollView content = new android.widget.ScrollView(this);
        content.addView(form);
        dialog = new AlertDialog.Builder(this).setTitle("Δημιουργία λογαριασμού")
                .setView(content).setPositiveButton("Αποστολή SMS", null).setNegativeButton("Ακύρωση", null).show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        Button submit = dialog.getButton(AlertDialog.BUTTON_POSITIVE);
        guide(() -> {
            String hint = first.getText().toString().trim().isEmpty() ? "Συμπλήρωσε το όνομά σου." :
                last.getText().toString().trim().isEmpty() ? "Συμπλήρωσε το επώνυμό σου." :
                phone.getText().toString().trim().isEmpty() ? "Συμπλήρωσε το κινητό σου." :
                birthHint(birthday.getText().toString().trim());
            guidance.setText(hint);
            guidance.setVisibility(hint.isEmpty() ? View.GONE : View.VISIBLE);
            submit.setEnabled(hint.isEmpty());
        }, first, last, phone, birthday);
        submit.setOnClickListener(v -> {
            if (busy || !v.isAttachedToWindow()) return;
            String name = first.getText().toString().trim(), family = last.getText().toString().trim();
            String number = phone.getText().toString().trim(), date = birthday.getText().toString().trim();
            if (name.isEmpty()) { first.setError("Συμπλήρωσε το όνομα."); return; }
            if (family.isEmpty()) { last.setError("Συμπλήρωσε το επώνυμο."); return; }
            if (number.isEmpty()) { phone.setError("Συμπλήρωσε το κινητό σου."); return; }
            if (!birthHint(date).isEmpty()) { birthday.setError(birthHint(date)); return; }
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
        field.setSaveEnabled(false);
        field.setSingleLine();
        LinearLayout form = group(LinearLayout.VERTICAL);
        form.setPadding(dp(20),dp(8),dp(20),0);
        form.addView(field);
        TextView guidance = new TextView(this);
        guidance.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        form.addView(guidance);
        dialog = new AlertDialog.Builder(this).setTitle(initial ? "Σύνδεση φιλάθλου" : "Κωδικός SMS")
                .setView(form)
                .setPositiveButton(initial ? "Αποστολή SMS" : "Επιβεβαίωση", null)
                .setNegativeButton("Ακύρωση", (d, index) -> challengedPhone = null).show();
        dialog.setOnDismissListener(ignored -> updateVisibility());
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        Button submit = dialog.getButton(AlertDialog.BUTTON_POSITIVE);
        guide(() -> {
            String value = field.getText().toString().trim();
            boolean ready = initial ? !value.isEmpty() : value.matches("[0-9]{6}");
            submit.setEnabled(ready);
            guidance.setText(initial ? (ready ? "" : "Συμπλήρωσε το κινητό σου.") :
                ready ? "Ο κωδικός συμπληρώθηκε. Πάτησε «Επιβεβαίωση»." :
                "Κωδικός SMS · " + value.length() + " από 6 ψηφία");
            guidance.setVisibility(initial && ready ? View.GONE : View.VISIBLE);
        }, field);
        submit.setOnClickListener(v -> {
            if (busy || !v.isAttachedToWindow()) return;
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
            load(1);
        });
    }

    private void logout() {
        alerts.close();
        FootVersMessagingService.silence(this);
        selected = 0;
        currentTag = null;
        reset();
        signingOut = true;
        String session = token;
        perform(() -> { ClubApi.logout(session); return true; }, done -> {
            signingOut = false;
            vault.clear();
            token = null;
            load(0);
        });
    }

    private boolean canReport(ClubApi.Card card, String session, int version) {
        return !isFinishing() && !isDestroyed() && selected != 0 && session != null && session.equals(token)
                && items.contains(card) && card.reportable() && card.revision == version;
    }

    private void showPostDialog(AlertDialog nextDialog) {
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
        showPostDialog(new AlertDialog.Builder(this).setTitle("Λόγος αναφοράς ανάρτησης")
                .setItems(labels, (d, index) -> {
                    if (dialog != d || revision != current || busy || !canReport(card, session, version)) return;
                    confirmReport(card, session, version, current, reasons[index]);
                })
                .setNegativeButton("Ακύρωση", null).create());
    }

    private void confirmReport(ClubApi.Card card, String session, int version, int current, ClubApi.ReportReason reason) {
        showPostDialog(new AlertDialog.Builder(this).setTitle("Αναφορά ανάρτησης")
                .setMessage("Ανάρτηση από " + card.headline + "\nΛόγος: " + reason.label +
                        "\n\nΗ ομάδα ελέγχου του FootVers θα δει την ανάρτηση και τον λόγο της αναφοράς. " +
                        "Το όνομά σου δεν εμφανίζεται στην αναφορά.")
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αποστολή", (d, which) -> {
                    if (dialog != d || revision != current || busy || !canReport(card, session, version)) return;
                    final Object scope = feedScope;
                    perform(() -> {
                        // A queued action may outlive the private feed that opened it.
                        if (scope != feedScope) throw new ClubApi.Changed();
                        return ClubApi.report(card, version, reason, session);
                    }, result -> {
                        if (scope != feedScope || !canReport(card, session, version)) return;
                        if (result == ClubApi.ReportResult.ACCEPTED) {
                            message("Λάβαμε την αναφορά σου. Ευχαριστούμε που βοηθάς την κοινότητα.");
                        } else if (result == ClubApi.ReportResult.STALE) {
                            // A withdrawal may have shifted every following page.
                            failed(new ClubApi.Changed());
                        } else {
                            message("Η αποστολή της αναφοράς δεν επιβεβαιώθηκε. Δοκίμασε ξανά.");
                        }
                    });
                }).create());
    }

    private void options(ClubApi.Card card) {
        if (busy || token == null || !items.contains(card)) return;
        if (!card.reportable()) { block(card); return; }
        if (card.authorId == null) { report(card); return; }
        int current = revision;
        showPostDialog(new AlertDialog.Builder(this).setTitle(card.headline)
                .setItems(new String[]{"Αναφορά ανάρτησης", "Αποκλεισμός χρήστη"}, (d, index) -> {
                    if (dialog != d || revision != current || busy || !items.contains(card)) return;
                    if (index == 0) report(card); else block(card);
                }).setNegativeButton("Κλείσιμο", null).create());
    }

    private void toggle(ClubApi.Card card, Mark mark, boolean enable) {
        if (!resumed || busy || token == null || !items.contains(card)
                || !card.post.allows(mark, enable, enabled("posts"))) return;
        if (mark != Mark.REPOST || !enable) { submitMark(card, mark, enable); return; }
        int current = revision;
        showPostDialog(new AlertDialog.Builder(this).setTitle("Αναδημοσίευση ανάρτησης;")
                .setMessage("Η δημόσια ανάρτηση από " + card.headline +
                        " μπορεί να εμφανιστεί στη ροή όσων σε ακολουθούν.")
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αναδημοσίευση", (d, which) -> {
                    if (dialog == d && revision == current) submitMark(card, mark, true);
                }).create());
    }

    private void submitMark(ClubApi.Card card, Mark mark, boolean enable) {
        String session = token;
        int channel = selected;
        Object scope = feedScope;
        boolean posts = enabled("posts");
        FeedPolicy.Post post = card.post;
        if (!resumed || busy || session == null || channel == 0 || !items.contains(card)
                || !post.allows(mark, enable, posts)) return;
        perform(() -> {
            if (scope != feedScope || !session.equals(vault.restore())) throw new ClubApi.Denied();
            try {
                ClubApi.Card result = ClubApi.mark(post, mark, enable, posts, session);
                if (!session.equals(vault.restore())) throw new ClubApi.Denied();
                return result;
            } catch (ClubApi.SessionExpired | ClubApi.Denied | ClubApi.Limited | ClubApi.Changed error) {
                throw error;
            } catch (Exception unknown) {
                // A write may have succeeded before its response was lost.
                if (channel == mark.collection) throw new ClubApi.Changed();
                throw unknown;
            }
        }, receipt -> {
            if (!FeedPolicy.sameView(scope, feedScope, channel, selected, session, token)
                    || !items.contains(card) || card.revision != post.revision) return;
            // A removal shifts every following offset. Never continue paging the old collection.
            if (!receipt.post.belongs(channel)) { load(channel); return; }
            receipt.retainPosition(card);
            items.set(items.indexOf(card), receipt);
            adapter.notifyDataSetChanged();
            if (mark == Mark.SAVE)
                message(enable ? "Η ανάρτηση αποθηκεύτηκε." : "Η ανάρτηση αφαιρέθηκε από τα αποθηκευμένα.");
            else message(enable ? "Η ανάρτηση αναδημοσιεύτηκε." : "Η αναδημοσίευση αφαιρέθηκε.");
        });
    }

    private void block(ClubApi.Card card) {
        if (busy || token == null || card.authorId == null || !items.contains(card)) return;
        dialog = new AlertDialog.Builder(this).setTitle("Αποκλεισμός χρήστη").setMessage(card.headline)
                .setNegativeButton("Ακύρωση", null)
                .setPositiveButton("Αποκλεισμός", (d, which) -> {
                    if (token == null || !items.contains(card)) return;
                    String session = token;
                    perform(() -> ClubApi.block(card, session), updated -> {
                        if (updated) load(selected);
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

    private void clips() {
        if (busy || token == null) return;
        int source = selected == TOPICS || selected == FeedPolicy.FOLLOWING ? selected : FeedPolicy.FOR_YOU;
        startActivityForResult(new Intent(this, VideoFeedActivity.class).putExtra("channel", source), 777);
    }

    private void member(String action, ClubApi.Card card) {
        if (busy || token == null) return;
        if (("compose".equals(action) && !enabled("posts")) || ("inbox".equals(action) && !enabled("messages"))
                || ("stories".equals(action) && !enabled("stories"))) return;
        if (card != null && !items.contains(card)) return;
        if ("video".equals(action)) {
            if (card == null || !card.clip()) return;
            if (selected == FeedPolicy.FOR_YOU || selected == FeedPolicy.FOLLOWING || selected == TOPICS) {
                startActivityForResult(VideoFeedActivity.select(this, selected, card), 777);
                return;
            }
        }
        if ("comments".equals(action) && (card == null || !card.discussion())) return;
        if ("share".equals(action) && (card == null || !card.shareable || !enabled("messages"))) return;
        // The discovery activity can stop this one and clear its private rows
        // before it returns a followed topic or tag.
        if ("discover".equals(action)) discoveryPlace = visibleRoot();
        Intent intent = new Intent(this, CommunityActivity.class).setAction(action);
        if (card != null) {
            intent.putExtra("post", card.id).putExtra("revision", card.revision);
            if ("video".equals(action)) intent.putExtra("path", card.videoPath);
            if ("author".equals(action)) intent.putExtra("author", card.authorId);
        }
        startActivityForResult(intent, 777);
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        alerts.permissionResult(code, permissions, results);
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != 777) return;
        Place beforeDiscovery = discoveryPlace;
        discoveryPlace = null;
        if (resultCode == RESULT_OK && data != null && token != null) {
            int target = data.getIntExtra("channel", -1);
            String tag = data.getStringExtra("tag");
            if (target != TOPICS && target != TAG || (target == TAG) != (tag != null)
                    || tag != null && !tag.equals(DiscoveryPolicy.tag(tag))) return;
            // onStart may have already queued a reload of the previous private channel.
            revision++;
            busy = false;
            resumePrivate = false;
            currentTag = tag;
            load(target, false, beforeDiscovery);
        } else if (resultCode == RESULT_FIRST_USER) {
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

    private RippleDrawable pill(int color) {
        GradientDrawable background = new GradientDrawable();
        background.setColor(color);
        background.setCornerRadius(dp(18));
        return new RippleDrawable(ColorStateList.valueOf(0x3370ff28), background, null);
    }

    private boolean readyToNavigate() {
        return resumed && !busy && contentAfterLaunch == null && menuDialog == null
                && (dialog == null || !dialog.isShowing()) && (changeDialog == null || !changeDialog.isShowing())
                && !isDestroyed() && !isFinishing();
    }

    private void returnToFeed() {
        if (!readyToNavigate()) return;
        if (selected >= SAVED) load(route.root());
        else timeline.setSelection(0);
    }

    // Only collections and topic feeds consume Back. Activity and dialog windows
    // retain their own back handling, including the account replacement prompt.
    @android.annotation.SuppressLint("GestureBackNavigation")
    @Override public void onBackPressed() {
        if (selected >= SAVED) returnToFeed();
        else super.onBackPressed();
    }

    private void syncChannelBack() {
        if (Build.VERSION.SDK_INT < 33) return;
        if (resumed && token != null && selected >= SAVED) {
            if (removeChannelBack == null) removeChannelBack = BackApi33.register(this);
        } else if (removeChannelBack != null) {
            removeChannelBack.run();
            removeChannelBack = null;
        }
    }

    @android.annotation.TargetApi(33)
    private static final class BackApi33 {
        static Runnable register(FootVersActivity host) {
            android.window.OnBackInvokedDispatcher dispatcher = host.getOnBackInvokedDispatcher();
            android.window.OnBackInvokedCallback callback = () -> {
                if (host.selected >= SAVED) host.returnToFeed();
            };
            dispatcher.registerOnBackInvokedCallback(android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, callback);
            return () -> dispatcher.unregisterOnBackInvokedCallback(callback);
        }
    }

    private List<FeedDestination> visibleDestinations() {
        return FeedDestination.dock(token != null, enabled("posts"), enabled("messages"));
    }

    private void updateDock() {
        List<FeedDestination> next = visibleDestinations();
        boolean nested = selected >= SAVED;
        // A busy change should neither rebuild the buttons nor reset a manual scroll.
        // A changed scope still invalidates every old click listener.
        if (dockScope != feedScope || dock.nested != nested || !destinations.equals(next)) {
            dock.nested = nested;
            dockScope = feedScope;
            destinations = next;
            dock.row.removeAllViews();
            for (FeedDestination item : next) dock.row.addView(new DockItem(item, nested), -2, -1);
        }
        for (int i = 0; i < dock.row.getChildCount(); i++) dock.row.getChildAt(i).setEnabled(!busy);
    }

    private final class DockRail extends HorizontalScrollView {
        final LinearLayout row = group(LinearLayout.HORIZONTAL);
        boolean nested;
        private FeedDestination.DockWindow previous;

        DockRail() {
            super(FootVersActivity.this);
            setBackgroundColor(SURFACE);
            setScrollbarFadingEnabled(false);
            setScrollBarStyle(SCROLLBARS_INSIDE_OVERLAY);
            setScrollBarSize(dp(3));
            if (Build.VERSION.SDK_INT >= 29) {
                GradientDrawable thumb = new GradientDrawable();
                thumb.setCornerRadius(dp(2));
                thumb.setColor(FEED_ACCENT);
                setHorizontalScrollbarThumbDrawable(thumb);
            }
            setPadding(dp(4), dp(2), dp(4), dp(5));
            addView(row, -2, -2);
        }

        private FeedDestination.DockFit fit(int available, boolean inline) {
            int[] natural = new int[row.getChildCount()];
            for (int i = 0; i < natural.length; i++)
                natural[i] = ((DockItem) row.getChildAt(i)).naturalWidth(inline);
            return FeedDestination.fitDock(natural, available, dp(48));
        }

        @Override protected void onMeasure(int widthSpec, int heightSpec) {
            int available = Math.max(0, MeasureSpec.getSize(widthSpec) - getPaddingLeft() - getPaddingRight());
            boolean inline = getResources().getConfiguration().screenHeightDp < 480;
            FeedDestination.DockFit fit = fit(available, inline);
            if (inline && fit.overflow()) {
                inline = false;
                fit = fit(available, false);
            }
            for (int i = 0; i < row.getChildCount(); i++) {
                DockItem button = (DockItem) row.getChildAt(i);
                if (button.arrange(fit.widths()[i], inline)) row.forceLayout();
            }
            if (isHorizontalScrollBarEnabled() != fit.overflow()) setHorizontalScrollBarEnabled(fit.overflow());
            super.onMeasure(widthSpec, heightSpec);
        }

        @Override protected void onLayout(boolean changed, int l, int t, int r, int b) {
            super.onLayout(changed, l, t, r, b);
            int viewport = r - l - getPaddingLeft() - getPaddingRight();
            if (viewport <= 0 || row.getChildCount() == 0) return;
            FeedDestination.DockWindow current = new FeedDestination.DockWindow(
                    viewport, b - t, row.getWidth(), row.getHeight(), nested, destinations);
            if (current.equals(previous)) return;
            previous = current;
            // Keep hardware-keyboard focus visible. Touch navigation starts at Feed or Back.
            View target = isInTouchMode() ? null : row.getFocusedChild();
            if (target == null) target = row.getChildAt(0);
            scrollTo(current.reveal(getScrollX(), target.getLeft(), target.getRight()), 0);
        }
    }

    private final class DockItem extends LinearLayout {
        private final TextView caption;
        private final int iconWidth = dp(40), gap = dp(6);

        @Override public CharSequence getAccessibilityClassName() { return Button.class.getName(); }

        DockItem(FeedDestination item, boolean nested) {
            super(FootVersActivity.this);
            int symbol = switch (item) {
                case FEED -> nested ? R.drawable.feed_back : R.drawable.feed_home;
                case WORLD -> R.drawable.feed_world;
                case CREATE -> R.drawable.feed_add;
                case INBOX -> R.drawable.feed_inbox;
                case PROFILE, SIGN_IN -> R.drawable.feed_profile;
                case STADIUM -> R.drawable.feed_pitch;
            };
            String name = switch (item) {
                case FEED -> nested ? item.caption(true) : "Feed · Αρχή ροής";
                case WORLD -> "Χάρτης 3D · Λεμεσός";
                case CREATE -> "Νέα ανάρτηση";
                case STADIUM -> "Περιήγηση στο γήπεδο";
                default -> item.label;
            };
            boolean active = item.active(nested);
            setGravity(Gravity.CENTER);
            setBackgroundResource(android.R.drawable.list_selector_background);
            setPadding(dp(4), dp(4), dp(4), dp(4));
            setSelected(active);
            setContentDescription(name);
            setTooltipText(name);
            setFocusable(true);
            setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_YES);

            ImageView icon = new ImageView(FootVersActivity.this);
            icon.setImageResource(symbol);
            icon.setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
            icon.setColorFilter(item == FeedDestination.CREATE ? INK : active ? FEED_ACCENT : WHITE);
            if (active || item == FeedDestination.CREATE) {
                GradientDrawable badge = new GradientDrawable();
                badge.setCornerRadius(dp(14));
                badge.setColor(active ? 0x2070ff28 : FEED_ACCENT);
                if (active) badge.setStroke(dp(1), FEED_ACCENT);
                icon.setBackground(badge);
            }
            icon.setPadding(dp(8), dp(2), dp(8), dp(2));
            addView(icon, iconWidth, dp(28));
            addView(new View(FootVersActivity.this), gap, dp(3));
            caption = text(item.caption(nested), 12, active ? FEED_ACCENT : WHITE, Typeface.BOLD);
            caption.setSingleLine();
            caption.setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
            addView(caption, -2, -2);

            Object source = feedScope;
            setOnClickListener(v -> {
                if (!readyToNavigate() || source != feedScope || !v.isAttachedToWindow()
                        || !visibleDestinations().contains(item)) return;
                switch (item) {
                    case FEED -> returnToFeed();
                    case WORLD -> member("world", null);
                    case CREATE -> member("compose", null);
                    case INBOX -> member("inbox", null);
                    case PROFILE -> member("profile", null);
                    case STADIUM -> guestStadium();
                    case SIGN_IN -> chooseLogin();
                }
            });
        }

        int naturalWidth(boolean inline) {
            int free = MeasureSpec.makeMeasureSpec(0, MeasureSpec.UNSPECIFIED);
            caption.measure(free, free);
            int title = caption.getMeasuredWidth();
            return getPaddingLeft() + getPaddingRight() +
                    (inline ? iconWidth + gap + title : Math.max(iconWidth, title));
        }

        boolean arrange(int width, boolean inline) {
            int orientation = inline ? HORIZONTAL : VERTICAL;
            if (getLayoutParams().width == width && getOrientation() == orientation) return false;
            getLayoutParams().width = width;
            setOrientation(orientation);
            setMinimumHeight(dp(inline ? 48 : 56));
            forceLayout();
            return true;
        }
    }

    private void guestStadium() {
        if (token != null || !readyToNavigate()) return;
        ScrollView scroll = new ScrollView(this);
        LinearLayout scene = group(LinearLayout.VERTICAL);
        buildStadium(scene);
        scroll.addView(scene, -1, -2);
        menuDialog = new AlertDialog.Builder(this).setTitle("Εικονικό γήπεδο · 3D").setView(scroll)
                .setNegativeButton("Κλείσιμο", null).create();
        menuDialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        menuDialog.setOnDismissListener(closed -> {
            if (closed == menuDialog) menuDialog = null;
        });
        menuDialog.show();
    }

    private void closeMenu() {
        AlertDialog current = menuDialog;
        menuDialog = null;
        if (current != null) current.dismiss();
    }

    private TextView section(LinearLayout parent, Group group) {
        String title = switch (group) {
            case COMMUNITY -> "Κοινότητα";
            case COLLECTIONS -> "Οι συλλογές μου";
            case ACCOUNT -> "Λογαριασμός";
            case APP -> "FootVers · έκδοση " + BuildConfig.VERSION_NAME;
        };
        TextView heading = text(title, 14, GOLD, Typeface.BOLD);
        heading.setPadding(dp(16), dp(16), dp(16), dp(4));
        heading.setAccessibilityHeading(true);
        parent.addView(heading, -1, -2);
        return heading;
    }

    private void chooseTool(Tool tool) {
        switch (tool) {
            case DISCOVER -> member("discover", null);
            case ACTIVITY -> member("activity", null);
            case VIDEOS -> clips();
            case PAGES -> member("pages", null);
            case INBOX -> member("inbox", null);
            case STORIES -> member("stories", null);
            case WORLD -> member("world", null);
            case PREDICTIONS -> member("predictions", null);
            case SAVED, REPOSTS, TOPICS -> {
                if (tool.collection() != selected) load(tool.collection());
            }
            case PROFILE -> member("profile", null);
            case SCANS -> member("scans", null);
            case ALERTS -> alerts.open(token, enabled("messages"), destination -> {
                if ("activity".equals(destination) || ("inbox".equals(destination) && enabled("messages")))
                    member(destination, null);
            });
            case SIGN_IN -> chooseLogin();
            case UPDATES -> updates.checkNow();
            case SIGN_OUT -> logout();
        }
    }

    private Button menuRow(LinearLayout parent, Tool tool) {
        AlertDialog shown = menuDialog;
        String actor = token;
        int current = revision, channel = selected;
        Object source = feedScope;
        Button row = button(tool.title, v -> {
            if (shown != menuDialog || !shown.isShowing() || !v.isShown() || !v.isAttachedToWindow()) return;
            closeMenu();
            if (!readyToNavigate() || current != revision
                    || !FeedPolicy.sameView(source, feedScope, channel, selected, actor, token)
                    || !tool.available(token != null, enabled("stories"), enabled("messages"))) return;
            chooseTool(tool);
        });
        row.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
        row.setSingleLine(false);
        row.setPadding(dp(16), dp(8), dp(16), dp(8));
        row.setTextColor(tool == Tool.SIGN_OUT ? 0xffff9187 : WHITE);
        row.setTextSize(16);
        if (tool.collection() == selected) {
            row.setSelected(true);
            row.setTextColor(FEED_ACCENT);
            row.setBackground(pill(0x2070ff28));
            row.setTypeface(Typeface.DEFAULT_BOLD);
            row.setText(tool.title + "   ✓");
            row.setContentDescription(tool.title);
        }
        parent.addView(row, -1, -2);
        return row;
    }

    private static String collectionLabel(int tab) {
        return switch (tab) {
            case SAVED -> Tool.SAVED.title;
            case REPOSTS -> Tool.REPOSTS.title;
            case TOPICS -> Tool.TOPICS.title;
            default -> "";
        };
    }

    private EditText addFinder(LinearLayout body) {
        LinearLayout field = group(LinearLayout.HORIZONTAL);
        field.setBackground(pill(0xff232323));
        field.setPadding(dp(12), 0, dp(4), 0);
        EditText query = new EditText(this);
        query.setHint("Αναζήτηση στο μενού");
        query.setSingleLine();
        query.setSaveEnabled(false);
        query.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        query.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        query.setImeOptions(EditorInfo.IME_ACTION_DONE | EditorInfo.IME_FLAG_NO_PERSONALIZED_LEARNING
                | EditorInfo.IME_FLAG_NO_EXTRACT_UI);
        query.setOnEditorActionListener((entry, action, event) -> {
            if (event != null && event.getKeyCode() != KeyEvent.KEYCODE_ENTER
                    && event.getKeyCode() != KeyEvent.KEYCODE_NUMPAD_ENTER) return false;
            getSystemService(InputMethodManager.class).hideSoftInputFromWindow(entry.getWindowToken(), 0);
            return true;
        });
        query.setTextColor(WHITE);
        query.setHintTextColor(0xffc7c7c7);
        query.setTextSize(16);
        query.setMinHeight(dp(48));
        query.setBackground(null);
        query.setCompoundDrawablesWithIntrinsicBounds(R.drawable.feed_search, 0, 0, 0);
        query.setCompoundDrawableTintList(ColorStateList.valueOf(FEED_ACCENT));
        query.setCompoundDrawablePadding(dp(8));
        field.addView(query, new LinearLayout.LayoutParams(0, -2, 1));
        Button clear = button("×", v -> query.setText(""));
        clear.setTextSize(22);
        clear.setContentDescription("Καθαρισμός αναζήτησης");
        clear.setTooltipText("Καθαρισμός αναζήτησης");
        field.addView(clear, dp(48), -2);
        guide(() -> clear.setVisibility(query.length() > 0 ? View.VISIBLE : View.GONE), query);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1, -2);
        params.setMargins(dp(12), dp(8), dp(12), dp(4));
        body.addView(field, params);
        return query;
    }

    private void menuContents(LinearLayout rows, ScrollView scroll, boolean collectionsOnly, EditText query) {
        EnumMap<Group, TextView> headings = new EnumMap<>(Group.class);
        EnumMap<Tool, Button> choices = new EnumMap<>(Tool.class);
        for (Tool tool : Tool.menu(token != null, collectionsOnly, enabled("stories"), enabled("messages"), "")) {
            if (!collectionsOnly && !headings.containsKey(tool.group))
                headings.put(tool.group, section(rows, tool.group));
            choices.put(tool, menuRow(rows, tool));
        }
        if (query == null) return;
        TextView empty = text("", 16, WHITE, Typeface.NORMAL);
        empty.setPadding(dp(18), dp(24), dp(18), dp(24));
        empty.setGravity(Gravity.CENTER);
        empty.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        rows.addView(empty, -1, -2);
        // Keep the text field, focus and row identities stable while filtering.
        guide(() -> {
            List<Tool> results = Tool.menu(token != null, false, enabled("stories"), enabled("messages"),
                    query.getText().toString());
            EnumSet<Group> groups = EnumSet.noneOf(Group.class);
            for (Tool tool : results) groups.add(tool.group);
            choices.forEach((tool, view) -> view.setVisibility(results.contains(tool) ? View.VISIBLE : View.GONE));
            headings.forEach((group, view) -> view.setVisibility(groups.contains(group) ? View.VISIBLE : View.GONE));
            empty.setVisibility(results.isEmpty() ? View.VISIBLE : View.GONE);
            empty.setText(results.isEmpty() ? "Δεν βρέθηκαν επιλογές.\nΔοκίμασε άλλη λέξη ή καθάρισε την αναζήτηση." : "");
            scroll.scrollTo(0, 0);
        }, query);
    }

    private void openMenu(boolean collectionsOnly) {
        if (!menu.isEnabled() || !readyToNavigate() || collectionsOnly && token == null) return;
        String name = collectionsOnly ? "Συλλογές" : "Μενού";
        // A separate focus-taking window interrupts ad exposure, without detaching the
        // feed or its Play update notice. Dismissal alone never fetches a new feed.
        LinearLayout title = group(LinearLayout.HORIZONTAL);
        title.setBackgroundColor(INK);
        title.setPadding(dp(12), dp(8), dp(8), dp(8));
        title.addView(logo(), dp(48), dp(48));
        TextView heading = text(name, 20, WHITE, Typeface.BOLD);
        heading.setPadding(dp(8), 0, 0, 0);
        heading.setAccessibilityHeading(true);
        title.addView(heading, new LinearLayout.LayoutParams(0, -2, 1));
        Button close = button("Κλείσιμο", v -> closeMenu());
        close.setMaxWidth(dp(112));
        title.addView(close);
        ScrollView scroll = new ScrollView(this);
        scroll.setAccessibilityPaneTitle(name + " FootVers");
        LinearLayout rows = group(LinearLayout.VERTICAL);
        rows.setBackgroundColor(SURFACE);
        rows.setPadding(0, 0, 0, dp(12));
        scroll.addView(rows, -1, -2);
        LinearLayout body = group(LinearLayout.VERTICAL);
        body.setBackgroundColor(SURFACE);
        EditText query = token != null && !collectionsOnly ? addFinder(body) : null;
        body.addView(scroll, new LinearLayout.LayoutParams(-1, -2, 1));
        menuDialog = new AlertDialog.Builder(this).setCustomTitle(title).setView(body).create();
        menuDialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        if (query != null) menuDialog.getWindow().setSoftInputMode(
                WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_HIDDEN | WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        menuDialog.setOnDismissListener(closed -> {
            if (closed == menuDialog) menuDialog = null;
        });
        menuContents(rows, scroll, collectionsOnly, query);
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
        TextView club = text("powered by\nΛΕΥΤΕΡΙΑ FC", 12, GOLD, Typeface.NORMAL);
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
        refresh = shortcut(R.drawable.feed_refresh, "Ανανέωση ροής", v -> {
            if (readyToNavigate()) load(selected);
        });
        top.addView(refresh, dp(48), dp(48));
        discover = shortcut(R.drawable.feed_search, "Εξερεύνηση", v -> {
            if (readyToNavigate()) member("discover", null);
        });
        top.addView(discover, dp(48), dp(48));
        activity = shortcut(R.drawable.feed_activity, "Δραστηριότητα", v -> {
            if (readyToNavigate()) member("activity", null);
        });
        top.addView(activity, dp(48), dp(48));
        menu = shortcut(R.drawable.feed_menu, "Μενού FootVers", v -> openMenu(false));
        top.addView(menu, dp(48), dp(48));
        root.addView(top, -1, -2);

        channels = new HorizontalScrollView(this);
        channels.setFillViewport(true);
        channels.setHorizontalScrollBarEnabled(false);
        LinearLayout choices = group(LinearLayout.HORIZONTAL);
        choices.setPadding(dp(6), 0, dp(6), dp(6));
        for (int i = 0; i < tabs.length; i++) {
            int tab = i;
            tabs[i] = button(TABS[i], v -> { if (readyToNavigate()) load(tab); });
            tabs[i].setTextSize(14);
            choices.addView(tabs[i], new LinearLayout.LayoutParams(-2, -2, 1));
        }
        videos = button("Βίντεο", v -> { if (readyToNavigate()) clips(); });
        videos.setTextSize(14);
        videos.setTextColor(WHITE);
        videos.setContentDescription("Βίντεο σε πλήρη οθόνη");
        choices.addView(videos, new LinearLayout.LayoutParams(-2, -2, 1));
        channels.addView(choices, -1, -2);
        LinearLayout channelBar = group(LinearLayout.HORIZONTAL);
        channelBar.addView(channels, new LinearLayout.LayoutParams(0, -2, 1));
        detail = group(LinearLayout.HORIZONTAL);
        back = shortcut(R.drawable.feed_back, "Επιστροφή στη ροή", v -> returnToFeed());
        detail.addView(back, dp(48), dp(48));
        collectionTitle = text("", 18, WHITE, Typeface.BOLD);
        collectionTitle.setSingleLine(true);
        collectionTitle.setEllipsize(android.text.TextUtils.TruncateAt.END);
        collectionTitle.setAccessibilityHeading(true);
        detail.addView(collectionTitle, new LinearLayout.LayoutParams(0, -2, 1));
        detailVideos = shortcut(R.drawable.feed_clips, "Βίντεο σε πλήρη οθόνη", v -> {
            if (readyToNavigate()) clips();
        });
        detail.addView(detailVideos, dp(48), dp(48));
        channelBar.addView(detail, new LinearLayout.LayoutParams(0, -2, 1));
        collections = button("▾", v -> { if (v.isShown() && v.isEnabled()) openMenu(true); });
        collections.setTextColor(FEED_ACCENT);
        collections.setTextSize(14);
        collections.setTypeface(Typeface.DEFAULT_BOLD);
        collections.setBackground(pill(0x2070ff28));
        collections.setSingleLine();
        collections.setCompoundDrawablesWithIntrinsicBounds(R.drawable.feed_bookmark, 0, 0, 0);
        collections.setCompoundDrawableTintList(ColorStateList.valueOf(FEED_ACCENT));
        collections.setContentDescription("Συλλογές · Αποθηκευμένα, αναδημοσιεύσεις και θέματα");
        collections.setTooltipText("Συλλογές");
        String label = "Συλλογές ▾";
        float full = dp(340) + collections.getPaint().measureText(label);
        channelBar.addOnLayoutChangeListener((v, l, t, r, b, ol, ot, or, ob) -> {
            String title = r - l >= full ? label : "▾";
            if (!title.contentEquals(collections.getText())) collections.setText(title);
        });
        LinearLayout.LayoutParams slot = new LinearLayout.LayoutParams(-2, -2);
        slot.setMargins(dp(4), 0, dp(8), dp(6));
        channelBar.addView(collections, slot);
        root.addView(channelBar, -1, -2);
        updates.attach(root);
        notice = text("", 15, GOLD, Typeface.NORMAL);
        notice.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        notice.setPadding(dp(16), dp(8), dp(16), dp(8));
        root.addView(notice);
        // This is session recovery only. Failed feed reads have their own scoped action.
        retry = button("Έλεγχος σύνδεσης", v -> {
            if (!readyToNavigate() || token != null || !v.isShown()) return;
            if (challengedPhone != null) chooseLogin();
            else restore(SystemClock.elapsedRealtime() + 5_000, true);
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
        footer = group(LinearLayout.VERTICAL);
        footer.setPadding(0, 0, 0, dp(12));
        timeline.addFooterView(footer, null, false);
        timeline.setItemsCanFocus(true);
        timeline.setAdapter(adapter);
        timeline.setRecyclerListener(row -> {
            if (row instanceof FeedRow feed) feed.release();
        });
        timeline.setOnScrollListener(new AbsListView.OnScrollListener() {
            @Override public void onScrollStateChanged(AbsListView view, int state) {
                if (state == SCROLL_STATE_TOUCH_SCROLL) {
                    interaction++;
                    scrolling = true;
                } else if (state == SCROLL_STATE_IDLE) scrolling = false;
            }

            @Override public void onScroll(AbsListView view, int first, int visible, int total) {
                // Both the list header and the footer are outside the post array.
                int last = first + visible - 1 - timeline.getHeaderViewsCount();
                if (scrolling && feedRead == Read.READY && paging.nearEnd(last, items.size())) appendPage();
            }
        });
        root.addView(timeline, new LinearLayout.LayoutParams(-1, 0, 1));
        dock = new DockRail();
        root.addView(dock, -1, -2);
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
            FeedRow row = recycled instanceof FeedRow existing ? existing : new FeedRow();
            row.bind(getItem(position));
            return row;
        }
    }

    private final class FeedRow extends LinearLayout {
        private ClubApi.Card bound;
        private FeedPhotos gallery;
        private Button reaction;

        FeedRow() {
            super(FootVersActivity.this);
            setOrientation(VERTICAL);
            GradientDrawable panel = new GradientDrawable();
            panel.setColor(SURFACE);
            panel.setCornerRadius(dp(16));
            setBackground(panel);
            setPadding(dp(16), dp(16), dp(16), dp(6));
            setSaveFromParentEnabled(false);
        }

        void release() {
            if (gallery != null) gallery.cancel();
            gallery = null;
            reaction = null;
            bound = null;
            removeAllViews();
        }

        void bind(ClubApi.Card card) {
            if (bound == card) { if (card.member) label(card); return; }
            release();
            bound = card;
            LinearLayout heading = group(HORIZONTAL);
            TextView title = text(card.headline, 18, card.member ? GOLD : WHITE, Typeface.BOLD);
            title.setAccessibilityHeading(true);
            if (card.discussion() && (card.own || card.authorId != null)) {
                title.setEnabled(true);
                title.setFocusable(true);
                title.setMinHeight(dp(48));
                title.setGravity(Gravity.CENTER_VERTICAL);
                title.setText(card.headline + "  ›");
                title.setContentDescription("Προφίλ · " + card.headline);
                title.setOnClickListener(v -> member(card.own ? "profile" : "author", card));
            }
            heading.addView(title, new LayoutParams(0, -2, 1));
            if (card.authorId != null || card.reportable()) {
                Button options = button("•••", v -> options(card));
                String hint = card.authorId != null && card.reportable() ? "Αναφορά ή αποκλεισμός"
                        : card.authorId != null ? "Αποκλεισμός χρήστη" : "Αναφορά ανάρτησης";
                options.setContentDescription(hint);
                options.setTooltipText(hint);
                heading.addView(options);
            }
            addView(heading);
            if (card.cover != null) {
                Object scope = feedScope;
                String session = token;
                int channel = selected, version = card.revision;
                gallery = new FeedPhotos(FootVersActivity.this, card, card.member ? session : null, photos,
                        () -> !isDestroyed() && !isFinishing() && bound == card && version == card.revision
                                && FeedPolicy.sameView(scope, feedScope, channel, selected, session, token)
                                && items.contains(card));
                addView(gallery, -1, -2);
            } else if (card.photosUnavailable) {
                addView(text("Οι φωτογραφίες δεν είναι διαθέσιμες.", 15, WHITE, Typeface.NORMAL));
            }
            if (!card.body.isEmpty()) {
                TextView body = text(card.body, 16, WHITE, Typeface.NORMAL);
                body.setPadding(0, dp(12), 0, dp(8));
                addView(body);
            }
            if (!card.member) return;
            if (card.clip()) addView(button("Αναπαραγωγή βίντεο", v -> member("video", card)));
            LinearLayout actions = group(HORIZONTAL);
            reaction = button("", v -> like(card));
            reaction.setSingleLine(true);
            reaction.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            label(card);
            actions.addView(reaction, new LayoutParams(0, -2, 1));
            if (card.discussion())
                icon(actions, R.drawable.feed_comment, "Σχόλια", false, () -> member("comments", card));
            if (card.post.saved != null && card.post.allows(Mark.SAVE, !card.post.saved, enabled("posts")))
                icon(actions, card.post.saved ? R.drawable.feed_bookmarked : R.drawable.feed_bookmark,
                        card.post.saved ? "Αφαίρεση από τα αποθηκευμένα" : "Αποθήκευση ανάρτησης",
                        card.post.saved, () -> toggle(card, Mark.SAVE, !card.post.saved));
            if (card.post.reposted != null && card.post.allows(Mark.REPOST, !card.post.reposted, enabled("posts")))
                icon(actions, R.drawable.feed_repost,
                        card.post.reposted ? "Αφαίρεση αναδημοσίευσης" : "Αναδημοσίευση",
                        card.post.reposted, () -> toggle(card, Mark.REPOST, !card.post.reposted));
            if (card.shareable && enabled("messages"))
                icon(actions, R.drawable.feed_share, "Αποστολή σε φίλο", false, () -> member("share", card));
            addView(actions, -1, -2);
        }

        private void icon(LinearLayout actions, int drawable, String label, boolean active, Runnable action) {
            ImageButton icon = shortcut(drawable, label, v -> action.run());
            icon.setSelected(active);
            icon.setColorFilter(active ? FEED_ACCENT : WHITE);
            actions.addView(icon, dp(48), dp(48));
        }

        private void label(ClubApi.Card card) {
            reaction.setEnabled(enabled("posts"));
            reaction.setText((card.liked ? "♥ " : "♡ ") + card.likes);
            reaction.setTextColor(card.liked ? GOLD : WHITE);
            reaction.setContentDescription((card.liked ? "Αφαίρεση Μου αρέσει, " : "Μου αρέσει, ") + card.likes);
        }
    }
}
