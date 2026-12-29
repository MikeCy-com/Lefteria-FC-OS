package cy.lefteria.footvers;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.media.MediaPlayer;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageButton;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.VideoView;

import org.json.JSONObject;

import java.io.File;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.FeedPolicy.FOLLOWING;
import static cy.lefteria.footvers.FeedPolicy.FOR_YOU;
import static cy.lefteria.footvers.FeedPolicy.TOPICS;

/** One authenticated social clip. No external provider players, autoplay from a link or disk playlist. */
public final class VideoFeedActivity extends Activity {
    private static final int CHILD = 11;
    private static final int[] CHANNELS = {FOR_YOU, FOLLOWING, TOPICS};
    private static final String[] LABELS = {"Για εσένα", "Ακολουθείς", "Θέματα"};

    private final ExecutorService queue = Executors.newSingleThreadExecutor();
    private final Handler timer = new Handler(Looper.getMainLooper());
    private final List<ClubApi.Card> clips = new ArrayList<>();
    private final Button[] tabs = new Button[CHANNELS.length];
    private FrameLayout stage;
    private LinearLayout details, center, rail;
    private Button pause, sound;
    private AlertDialog dialog;
    private VideoView player;
    private MediaPlayer media;
    private File local;
    private SessionVault vault;
    private String session;
    private JSONObject settings;
    private Future<?> operation;
    private volatile int generation;
    private int channel, position = -1, next = -1, direction;
    private boolean foreground, paused, muted = true, writing;
    // Only opaque identifiers survive the round trip through comments, profile or the share picker.
    private Intent returningTo;

    static Intent select(Activity host, int channel, ClubApi.Card row) {
        return new Intent(host, VideoFeedActivity.class).putExtra("channel", channel)
                .putExtra("post", row.id).putExtra("revision", row.revision).putExtra("author", row.post.authorId)
                .putExtra("path", row.videoPath).putExtra("offset", row.sourceOffset);
    }

    private static final class Batch {
        final List<ClubApi.Card> items = new ArrayList<>();
        int next;
        JSONObject settings;
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        NativeMedia.prepare(this);
        vault = new SessionVault(this);
        try { session = vault.restore(); }
        catch (Exception unavailable) { finish(); return; }
        if (session == null || session.isEmpty()) { finish(); return; }
        channel = getIntent().getIntExtra("channel", FOR_YOU);
        if (channel != FOR_YOU && channel != FOLLOWING && channel != TOPICS) { finish(); return; }
        if (getIntent().hasExtra("post")) returningTo = getIntent();
        layout();
    }

    @Override protected void onResume() {
        super.onResume();
        if (isFinishing() || !sameAccount()) { finish(); return; }
        foreground = true;
        Intent selection = returningTo;
        returningTo = null;
        restart(channel, selection == null ? 0 : selection.getIntExtra("offset", 0), selection);
    }

    @Override public void onWindowFocusChanged(boolean focus) {
        super.onWindowFocusChanged(focus);
        playback();
    }

    @Override protected void onPause() {
        // Keep only the selection in memory. Resume fetches the source page
        // again and checks the author, revision and path before showing it.
        if (DiscoveryPolicy.rememberClip(foreground, isFinishing(), returningTo != null, position, clips.size())
                && sameAccount()) returningTo = select(this, channel, clips.get(position));
        foreground = false;
        muted = true;
        clear();
        super.onPause();
    }

    @Override protected void onDestroy() {
        clear();
        returningTo = null;
        queue.shutdownNow();
        super.onDestroy();
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == CHILD && resultCode == RESULT_FIRST_USER) {
            setResult(RESULT_FIRST_USER);
            finish();
        }
    }

    private void clear() {
        release();
        clips.clear();
        settings = null;
        position = next = -1;
    }

    private void release() {
        generation++;
        if (operation != null) operation.cancel(true);
        operation = null;
        timer.removeCallbacksAndMessages(null);
        writing = false;
        paused = false;
        if (dialog != null) { dialog.dismiss(); dialog = null; }
        media = null;
        if (player != null) {
            player.setOnPreparedListener(null);
            player.setOnErrorListener(null);
            player.stopPlayback();
            stage.removeView(player);
            player = null;
        }
        if (local != null) { local.delete(); local = null; }
        direction = 0;
        if (details != null) {
            for (LinearLayout layer : new LinearLayout[]{details, rail}) {
                layer.animate().cancel();
                layer.setTranslationY(0);
                layer.setAlpha(1f);
                layer.removeAllViews();
                layer.setVisibility(View.GONE);
            }
        }
        if (center != null) { center.removeAllViews(); center.setVisibility(View.GONE); }
    }

    private boolean sameAccount() {
        try { return session != null && session.equals(vault.restore()); }
        catch (Exception unavailable) { return false; }
    }

    private void check(int ticket) throws ClubApi.Denied {
        if (ticket != generation || Thread.currentThread().isInterrupted() || !sameAccount())
            throw new ClubApi.Denied();
    }

    private boolean active(int ticket) {
        return ticket == generation && foreground && !isFinishing() && !isDestroyed();
    }

    // Worker failures never resurrect a clip from a previous page, account or visit.
    private <T> void request(Callable<T> read, Consumer<T> accept) {
        int ticket = generation;
        operation = queue.submit(() -> {
            try {
                check(ticket);
                T result = read.call();
                runOnUiThread(() -> {
                    if (!active(ticket) || !sameAccount()) {
                        if (result instanceof File file) file.delete();
                        if (active(ticket)) { clear(); finish(); }
                        return;
                    }
                    operation = null;
                    accept.accept(result);
                });
            } catch (Exception failure) {
                runOnUiThread(() -> {
                    if (!active(ticket)) return;
                    operation = null;
                    if (!sameAccount()) { clear(); finish(); return; }
                    if (failure instanceof ClubApi.SessionExpired) {
                        clear(); vault.clear(); setResult(RESULT_FIRST_USER); finish(); return;
                    }
                    if (writing || failure instanceof ClubApi.Denied || failure instanceof ClubApi.Changed) {
                        clear();
                        status("Το βίντεο άλλαξε ή δεν είναι διαθέσιμο. Ανανέωσε τη ροή.", false);
                    } else status(failure instanceof ClubApi.Limited ? "Δοκίμασε ξανά λίγο αργότερα."
                            : "Δεν φορτώθηκε το βίντεο. Έλεγξε τη σύνδεσή σου.", false);
                });
            }
        });
    }

    private void restart(int source, int offset, Intent selected) {
        clear();
        channel = source;
        for (int i = 0; i < tabs.length; i++) {
            boolean current = channel == CHANNELS[i];
            tabs[i].setSelected(current);
            tabs[i].setTextColor(current ? GOLD : WHITE);
            tabs[i].setTypeface(current ? Typeface.DEFAULT_BOLD : Typeface.DEFAULT);
        }
        scan(offset, selected);
    }

    private void scan(int offset, Intent selected) {
        release();
        loading("Αναζήτηση βίντεο…");
        int ticket = generation, source = channel, first = clips.size();
        Map<String, ClubApi.Card> seen = new HashMap<>();
        for (ClubApi.Card row : clips) seen.put(row.id, row);
        request(() -> {
            Batch batch = new Batch();
            batch.settings = ClubApi.settings();
            batch.next = offset;
            int pages = 0;
            do {
                check(ticket);
                int start = batch.next;
                ClubApi.Page page = ClubApi.social(source, start, session);
                for (ClubApi.Card row : page.items) {
                    ClubApi.Card old = seen.putIfAbsent(row.id, row);
                    if (old != null && (!old.post.sameRevision(row.post)
                            || !java.util.Objects.equals(old.videoPath, row.videoPath))) throw new ClubApi.Changed();
                    if (old == null && row.clip()) batch.items.add(row);
                }
                batch.next = page.next;
                pages++;
            } while (DiscoveryPolicy.scanAgain(pages, !batch.items.isEmpty(), batch.next));
            return batch;
        }, batch -> {
            settings = batch.settings;
            next = batch.next;
            clips.addAll(batch.items);
            if (selected != null) {
                for (int i = first; i < clips.size(); i++) {
                    ClubApi.Card row = clips.get(i);
                    if (DiscoveryPolicy.selected(row.post, row.videoPath, selected.getStringExtra("post"),
                            selected.getIntExtra("revision", -1), selected.getStringExtra("path"),
                            selected.getStringExtra("author"))) { show(i); return; }
                }
                clear();
                status("Αυτό το βίντεο δεν είναι πια στην ίδια θέση.", false);
            } else if (first < clips.size()) show(first);
            else status(first == 0 ? "Δεν βρέθηκαν διαθέσιμα βίντεο εδώ." : "Δεν βρέθηκαν άλλα βίντεο.", true);
        });
    }

    private void show(int index) {
        if (!foreground || index < 0 || index >= clips.size()) return;
        release();
        direction = position < 0 ? 0 : Integer.compare(index, position);
        position = index;
        loading("Φόρτωση βίντεο…");
        ClubApi.Card entry = clips.get(index);
        int ticket = generation;
        // The metadata must still describe the identical regular post and ready asset on both sides
        // of a bounded transfer. Only the private file path ever reaches the platform decoder.
        request(() -> {
            ClubApi.currentClip(entry, session);
            check(ticket);
            return ReelDownload.verified(() -> NativeMedia.playback(this, entry.videoPath, session), () -> {
                check(ticket);
                ClubApi.Card latest = ClubApi.currentClip(entry, session);
                check(ticket);
                // Replace action signals with those from the final read on the UI thread.
                runOnUiThread(() -> { if (active(ticket)) clips.set(index, latest); });
            });
        }, file -> play(file, ticket));
    }

    private void play(File file, int ticket) {
        local = file;
        VideoView view = new VideoView(this);
        player = view;
        view.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        stage.addView(view, 0, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        view.setOnErrorListener((mp, code, extra) -> {
            if (active(ticket) && player == view) status("Αυτό το βίντεο δεν μπορεί να αναπαραχθεί.", false);
            return true;
        });
        view.setOnPreparedListener(mp -> {
            if (!active(ticket) || player != view) return;
            if (!sameAccount()) { clear(); finish(); return; }
            media = mp;
            mp.setLooping(true);
            center.setVisibility(View.GONE);
            controls();
            playback();
            monitor(ticket);
        });
        view.setVideoPath(file.getAbsolutePath());
    }

    private void monitor(int ticket) {
        timer.postDelayed(() -> {
            if (!active(ticket)) return;
            if (operation != null) { monitor(ticket); return; }
            ClubApi.Card entry = clips.get(position);
            request(() -> ClubApi.currentClip(entry, session), refreshed -> {
                clips.set(position, refreshed);
                controls();
                monitor(ticket);
            });
        }, 30_000);
    }

    private void playback() {
        if (player == null || media == null) return;
        float volume = muted ? 0f : 1f;
        media.setVolume(volume, volume);
        if (!paused && foreground && hasWindowFocus() && dialog == null && !isFinishing()) player.start();
        else player.pause();
    }

    private void move(int delta) {
        if (player == null || dialog != null || writing) return;
        if (position + delta == clips.size() && next > 0) scan(next, null);
        else show(position + delta);
    }

    private void child(String action) {
        if (writing || !foreground || !sameAccount()) return;
        ClubApi.Card row = clips.get(position);
        Intent intent = new Intent(this, CommunityActivity.class).setAction(action)
                .putExtra("post", row.id).putExtra("revision", row.revision);
        if ("author".equals(action)) intent.putExtra("author", row.authorId);
        returningTo = select(this, channel, row);
        clear();
        startActivityForResult(intent, CHILD);
    }

    private void change(boolean like) {
        if (operation != null || writing || player == null) return;
        ClubApi.Card row = clips.get(position);
        int ticket = generation;
        writing = true;
        request(() -> {
            ClubApi.Card current = ClubApi.currentClip(row, session);
            check(ticket);
            if (like) {
                if (current.liked != row.liked) throw new ClubApi.Changed();
                ClubApi.require("posts");
                check(ticket);
                JSONObject receipt = ClubApi.like(row, session);
                if (!Boolean.valueOf(!row.liked).equals(receipt.opt("liked")) || receipt.getLong("likes_count") < 0)
                    throw new ClubApi.Changed();
            } else {
                if (row.post.saved == null || !row.post.saved.equals(current.post.saved)) throw new ClubApi.Changed();
                ClubApi.Card receipt = ClubApi.mark(current.post, FeedPolicy.Mark.SAVE, !row.post.saved, false, session);
                if (!receipt.clip() || !row.videoPath.equals(receipt.videoPath)) throw new ClubApi.Changed();
            }
            check(ticket);
            ClubApi.Card latest = ClubApi.currentClip(row, session);
            if (like ? latest.liked == row.liked : !Boolean.valueOf(!row.post.saved).equals(latest.post.saved))
                throw new ClubApi.Changed();
            return latest;
        }, latest -> {
            writing = false;
            clips.set(position, latest);
            controls();
        });
    }

    private void report() {
        if (operation != null || writing || player == null) return;
        ClubApi.Card row = clips.get(position);
        if (!row.reportable()) return;
        int ticket = generation;
        ClubApi.ReportReason[] reasons = ClubApi.ReportReason.values();
        String[] labels = new String[reasons.length];
        for (int i = 0; i < labels.length; i++) labels[i] = reasons[i].label;
        prompt(new AlertDialog.Builder(this).setTitle("Αναφορά βίντεο")
                .setItems(labels, (window, which) -> {
                    if (!active(ticket)) return;
                    prompt(new AlertDialog.Builder(this).setMessage("Να σταλεί αναφορά για «" + labels[which] + "»;")
                            .setPositiveButton("Αναφορά", (d, i) -> {
                                if (!active(ticket) || writing || operation != null) return;
                                writing = true;
                                paused = true;
                                request(() -> {
                                    ClubApi.currentClip(row, session);
                                    check(ticket);
                                    return ClubApi.report(row, row.revision, reasons[which], session);
                                }, result -> {
                                    clear();
                                    status(result == ClubApi.ReportResult.ACCEPTED ? "Η αναφορά υποβλήθηκε."
                                            : "Η αναφορά δεν επιβεβαιώθηκε.", false);
                                });
                            }).setNegativeButton("Ακύρωση", null));
                }).setNegativeButton("Ακύρωση", null));
    }

    private void prompt(AlertDialog.Builder builder) {
        AlertDialog alert = builder.create();
        dialog = alert;
        playback();
        alert.getWindow().addFlags(WindowManager.LayoutParams.FLAG_SECURE);
        alert.setOnDismissListener(ignored -> {
            if (dialog == alert) { dialog = null; playback(); }
        });
        alert.show();
    }

    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }

    private TextView label(String value, int size, int tint) {
        TextView text = new TextView(this);
        text.setText(value);
        text.setTextColor(tint);
        text.setTextSize(size);
        text.setPadding(dp(8), dp(3), dp(8), dp(3));
        return text;
    }

    private Button button(String text, String description, Runnable action) {
        Button button = new Button(this);
        button.setAllCaps(false);
        button.setText(text);
        button.setTextSize(14);
        button.setTextColor(GOLD);
        button.setContentDescription(description);
        button.setTooltipText(description);
        button.setMinWidth(dp(48)); button.setMinimumWidth(dp(48));
        button.setMinHeight(dp(48)); button.setMinimumHeight(dp(48));
        button.setPadding(dp(3), 0, dp(3), 0);
        button.setBackgroundResource(android.R.drawable.list_selector_background);
        button.setOnClickListener(v -> { if (foreground) action.run(); });
        return button;
    }

    private void icon(LinearLayout row, int image, String description, boolean selected, Runnable action) {
        ImageButton button = new ImageButton(this);
        button.setImageResource(image);
        button.setColorFilter(selected ? GOLD : WHITE);
        button.setSelected(selected);
        button.setContentDescription(description);
        button.setTooltipText(description);
        button.setBackgroundResource(android.R.drawable.list_selector_background);
        button.setOnClickListener(v -> { if (foreground) action.run(); });
        row.addView(button, dp(48), dp(48));
    }

    private void layout() {
        stage = new FrameLayout(this);
        stage.setBackgroundColor(0xff000000);
        stage.setSaveFromParentEnabled(false);
        stage.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        if (Build.VERSION.SDK_INT >= 30) {
            stage.setImportantForContentCapture(View.IMPORTANT_FOR_CONTENT_CAPTURE_NO_EXCLUDE_DESCENDANTS);
            getWindow().setDecorFitsSystemWindows(false);
            stage.setOnApplyWindowInsetsListener((v, insets) -> {
                android.graphics.Insets edges = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout());
                v.setPadding(edges.left, edges.top, edges.right, edges.bottom);
                return insets;
            });
        }
        // Keep the gesture surface behind all controls. A tap also pauses, with a named button below.
        View gesture = new View(this);
        gesture.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        gesture.setOnClickListener(v -> { if (media != null) pause.performClick(); });
        gesture.setOnTouchListener(new View.OnTouchListener() {
            private float x, y;
            @Override public boolean onTouch(View view, MotionEvent event) {
                if (event.getActionMasked() == MotionEvent.ACTION_DOWN) { x = event.getX(); y = event.getY(); }
                else if (event.getActionMasked() == MotionEvent.ACTION_UP) {
                    float dy = event.getY() - y, dx = event.getX() - x;
                    if (Math.abs(dy) > dp(54) && Math.abs(dy) > Math.abs(dx)) move(dy < 0 ? 1 : -1);
                    else if (Math.max(Math.abs(dx), Math.abs(dy)) < dp(14)) view.performClick();
                }
                return true;
            }
        });
        stage.addView(gesture, -1, -1);
        LinearLayout bar = new LinearLayout(this);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        bar.setBackground(new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
                new int[]{0xdb000000, 0x66000000}));
        for (int i = 0; i < CHANNELS.length; i++) {
            int target = CHANNELS[i];
            tabs[i] = button(LABELS[i], "Βίντεο · " + LABELS[i], () -> restart(target, 0, null));
            bar.addView(tabs[i], new LinearLayout.LayoutParams(0, -2, 1));
        }
        Button close = button("×", "Κλείσιμο βίντεο", this::finish);
        close.setTextSize(26);
        bar.addView(close, dp(48), dp(48));
        stage.addView(bar, new FrameLayout.LayoutParams(-1, -2, Gravity.TOP));
        center = new LinearLayout(this);
        center.setOrientation(LinearLayout.VERTICAL);
        center.setGravity(Gravity.CENTER);
        center.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        stage.addView(center, new FrameLayout.LayoutParams(-1, -2, Gravity.CENTER));
        details = new LinearLayout(this);
        details.setOrientation(LinearLayout.VERTICAL);
        details.setPadding(dp(10), dp(14), dp(10), dp(4));
        details.setBackground(new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
                new int[]{0x22000000, 0xbc000000, 0xf0000000}));
        stage.addView(details, new FrameLayout.LayoutParams(-1, -2, Gravity.BOTTOM));
        rail = new LinearLayout(this);
        rail.setOrientation(LinearLayout.VERTICAL);
        rail.setGravity(Gravity.CENTER_HORIZONTAL);
        rail.setPadding(dp(4), dp(6), dp(4), dp(6));
        GradientDrawable shade = new GradientDrawable();
        shade.setColor(0x94000000);
        shade.setCornerRadius(dp(28));
        rail.setBackground(shade);
        FrameLayout.LayoutParams side = new FrameLayout.LayoutParams(dp(56), -2, Gravity.END | Gravity.BOTTOM);
        side.setMarginEnd(dp(10));
        side.bottomMargin = dp(76);
        stage.addView(rail, side);
        setContentView(stage);
    }

    private void loading(String message) {
        center.setVisibility(View.VISIBLE);
        center.addView(new ProgressBar(this), dp(36), dp(36));
        center.addView(label(message, 16, WHITE));
    }

    private void status(String message, boolean scanned) {
        release();
        center.setVisibility(View.VISIBLE);
        TextView text = label(message, 17, WHITE);
        text.setGravity(Gravity.CENTER);
        center.addView(text);
        if (scanned && next > 0)
            center.addView(button("Αναζήτησε κι άλλα", "Συνέχεια αναζήτησης για βίντεο", () -> scan(next, null)));
        if (!scanned && position >= 0)
            center.addView(button("Νέα προσπάθεια", "Δοκίμασε ξανά", () -> show(position)));
        if (!scanned && position >= 0 && (position + 1 < clips.size() || next > 0))
            center.addView(button("Επόμενο", "Επόμενο βίντεο", () -> {
                if (position + 1 < clips.size()) show(position + 1); else scan(next, null);
            }));
        if (scanned && !clips.isEmpty())
            center.addView(button("Προηγούμενο", "Τελευταίο βίντεο", () -> show(clips.size() - 1)));
        center.addView(button("Ανανέωση ροής", "Ανανέωση ροής βίντεο", () -> restart(channel, 0, null)));
    }

    private void controls() {
        ClubApi.Card row = clips.get(position);
        int width = stage.getWidth() - stage.getPaddingLeft() - stage.getPaddingRight();
        int height = stage.getHeight() - stage.getPaddingTop() - stage.getPaddingBottom();
        float density = getResources().getDisplayMetrics().density;
        boolean portrait = DiscoveryPolicy.portraitRail((int) (width / density), (int) (height / density));
        details.removeAllViews();
        details.setVisibility(View.VISIBLE);
        rail.removeAllViews();
        rail.setVisibility(portrait ? View.VISIBLE : View.GONE);
        LinearLayout identity = new LinearLayout(this);
        identity.setOrientation(LinearLayout.VERTICAL);
        LinearLayout.LayoutParams placement = new LinearLayout.LayoutParams(-1, -2);
        if (portrait) placement.setMarginEnd(dp(66));
        details.addView(identity, placement);
        TextView author = label(row.headline, 18, WHITE);
        author.setTypeface(Typeface.DEFAULT_BOLD);
        author.setSingleLine(true);
        author.setEllipsize(TextUtils.TruncateAt.END);
        author.setGravity(Gravity.CENTER_VERTICAL);
        if (row.own || row.authorId != null) {
            author.setText(row.headline + "  ›");
            author.setContentDescription("Προφίλ · " + row.headline);
            author.setMinHeight(dp(48));
            author.setOnClickListener(v -> child(row.own ? "profile" : "author"));
        }
        identity.addView(author);
        if (!row.body.isEmpty()) {
            TextView caption = label(row.body, 15, WHITE);
            caption.setMaxLines(portrait ? 3 : 1);
            caption.setEllipsize(TextUtils.TruncateAt.END);
            caption.setOnClickListener(v -> prompt(new AlertDialog.Builder(this).setTitle(row.headline)
                    .setMessage(row.body).setPositiveButton("Κλείσιμο", null)));
            identity.addView(caption);
        }
        LinearLayout actions = portrait ? rail : new LinearLayout(this);
        if (!portrait) actions.setGravity(Gravity.CENTER_VERTICAL);
        Button likes = button((row.liked ? "♥" : "♡") + (portrait ? "\n" : " ") + row.likes,
                (row.liked ? "Αφαίρεση αντίδρασης" : "Μου αρέσει") + " · " + row.likes, () -> change(true));
        likes.setEnabled(Boolean.TRUE.equals(settings.opt("posts")));
        likes.setTextColor(row.liked ? GOLD : WHITE);
        if (portrait) {
            likes.setMaxLines(2);
            likes.setGravity(Gravity.CENTER);
            likes.setAutoSizeTextTypeUniformWithConfiguration(10, 18, 1, android.util.TypedValue.COMPLEX_UNIT_SP);
            actions.addView(likes, dp(48), dp(56));
        } else {
            likes.setSingleLine(true);
            likes.setGravity(Gravity.START | Gravity.CENTER_VERTICAL);
            actions.addView(likes, new LinearLayout.LayoutParams(0, -2, 1));
        }
        icon(actions, R.drawable.feed_comment, "Σχόλια", false, () -> child("comments"));
        if (row.post.saved != null) icon(actions, row.post.saved ? R.drawable.feed_bookmarked : R.drawable.feed_bookmark,
                row.post.saved ? "Αφαίρεση από τα αποθηκευμένα" : "Αποθήκευση", row.post.saved, () -> change(false));
        if (row.shareable && Boolean.TRUE.equals(settings.opt("messages")))
            icon(actions, R.drawable.feed_share, "Αποστολή σε φίλο", false, () -> child("share"));
        if (row.reportable()) actions.addView(button("•••", "Αναφορά βίντεο", this::report), dp(48), dp(48));
        if (!portrait) details.addView(actions);
        LinearLayout nav = new LinearLayout(this);
        nav.setGravity(Gravity.CENTER_VERTICAL);
        Button previous = button("↑", "Προηγούμενο βίντεο", () -> move(-1));
        Button later = button("↓", "Επόμενο βίντεο", () -> move(1));
        previous.setEnabled(position > 0);
        later.setEnabled(position + 1 < clips.size() || next > 0);
        for (Button control : new Button[]{previous, later}) {
            control.setTextSize(24);
            control.setAlpha(control.isEnabled() ? 1f : .38f);
        }
        pause = button("", "", () -> { paused = !paused; labels(); playback(); });
        sound = button("", "", () -> { muted = !muted; labels(); playback(); });
        labels();
        nav.addView(previous, dp(48), dp(48));
        nav.addView(pause, new LinearLayout.LayoutParams(0, -2, 1));
        nav.addView(sound, new LinearLayout.LayoutParams(0, -2, 1));
        nav.addView(later, dp(48), dp(48));
        details.addView(nav, -1, dp(52));
        // Animate only newly authorized controls, never retain the previous frame or slide a SurfaceView.
        if (portrait && direction != 0 && android.animation.ValueAnimator.areAnimatorsEnabled()) {
            for (LinearLayout layer : new LinearLayout[]{details, rail}) {
                layer.setTranslationY(direction * dp(24));
                layer.setAlpha(.35f);
                layer.animate().translationY(0f).alpha(1f).setDuration(180).start();
            }
        }
        direction = 0;
    }

    private void labels() {
        pause.setText(paused ? "▶  Συνέχεια" : "Ⅱ  Παύση");
        sound.setText(muted ? "Ήχος" : "Σίγαση");
        pause.setContentDescription(paused ? "Συνέχεια βίντεο" : "Παύση βίντεο");
        sound.setContentDescription(muted ? "Ενεργοποίηση ήχου" : "Σίγαση");
        pause.setTooltipText(pause.getContentDescription());
        sound.setTooltipText(sound.getContentDescription());
    }
}
