package cy.lefteria.footvers;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.Typeface;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ProgressBar;
import android.widget.TextView;

import java.util.concurrent.Future;
import java.util.concurrent.RejectedExecutionException;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.function.BooleanSupplier;

/** One selected image per row. The card retains only its ordinal when recycled. */
final class FeedPhotos extends LinearLayout {
    private final Activity host;
    private final ClubApi.Card card;
    private final String session;
    private final ThreadPoolExecutor photos;
    private final BooleanSupplier bound;
    private final ImageView picture;
    private final Button earlier, later, retry;
    private final TextView counter;
    private final ProgressBar loading;
    private Future<?> download;
    private volatile int generation;

    FeedPhotos(Activity host, ClubApi.Card card, String session, ThreadPoolExecutor photos, BooleanSupplier bound) {
        super(host);
        this.host = host;
        this.card = card;
        this.session = session;
        this.photos = photos;
        this.bound = bound;
        setOrientation(VERTICAL);
        setSaveFromParentEnabled(false);
        setPadding(0, dp(10), 0, 0);
        FrameLayout stage = new FrameLayout(host);
        picture = new ImageView(host);
        picture.setScaleType(ImageView.ScaleType.FIT_CENTER);
        stage.addView(picture, -1, -1);
        loading = new ProgressBar(host);
        stage.addView(loading, new FrameLayout.LayoutParams(dp(32), dp(32), Gravity.CENTER));
        retry = action("Νέα προσπάθεια", "Δοκίμασε ξανά να φορτώσεις την εικόνα", this::load);
        stage.addView(retry, new FrameLayout.LayoutParams(-2, -2, Gravity.CENTER));
        int width = Math.max(168, getResources().getConfiguration().screenWidthDp - 56);
        int height = card.videoPath == null && card.member ? width : width * 9 / 16;
        addView(stage, -1, dp(Math.min(420, height)));
        LinearLayout nav = new LinearLayout(host);
        nav.setGravity(Gravity.CENTER);
        earlier = action("‹", "Προηγούμενη φωτογραφία", () -> step(-1));
        later = action("›", "Επόμενη φωτογραφία", () -> step(1));
        counter = new TextView(host);
        counter.setGravity(Gravity.CENTER);
        counter.setTextSize(15);
        counter.setTextColor(0xffffffff);
        counter.setAccessibilityLiveRegion(ACCESSIBILITY_LIVE_REGION_POLITE);
        nav.addView(earlier, dp(56), dp(48));
        nav.addView(counter, new LayoutParams(0, -2, 1));
        nav.addView(later, dp(56), dp(48));
        if (card.slots.length > 1) {
            addView(nav, -1, -2);
            picture.setOnClickListener(v -> step(card.photo + 1 == card.slots.length ? -card.photo : 1));
            picture.setOnTouchListener(new Swipe());
        }
        load();
    }

    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }

    private Button action(String title, String label, Runnable task) {
        Button button = new Button(host);
        button.setAllCaps(false);
        button.setText(title);
        button.setTextSize(title.length() == 1 ? 28 : 15);
        button.setTypeface(Typeface.DEFAULT_BOLD);
        button.setTextColor(0xfff6bb38);
        button.setContentDescription(label);
        button.setTooltipText(label);
        button.setBackgroundResource(android.R.drawable.list_selector_background);
        button.setMinHeight(dp(48));
        button.setPadding(dp(6), 0, dp(6), 0);
        button.setOnClickListener(v -> task.run());
        return button;
    }

    private void step(int direction) {
        int position = card.photo + direction;
        if (!bound.getAsBoolean() || position < 0 || position >= card.slots.length) return;
        card.photo = position;
        load();
    }

    void cancel() {
        generation++;
        if (download != null) {
            download.cancel(true);
            photos.remove((Runnable) download);
            download = null;
        }
        picture.setImageDrawable(null);
    }

    private void load() {
        if (!bound.getAsBoolean()) return;
        cancel();
        int request = generation, index = card.photo;
        String path = card.image();
        String label = card.videoPath != null ? "Προεπισκόπηση βίντεο" : "Φωτογραφία";
        if (card.slots.length > 1) {
            label += " " + (index + 1) + " από " + card.slots.length;
            counter.setText((index + 1) + " / " + card.slots.length);
            counter.setContentDescription(label);
            earlier.setEnabled(index > 0);
            later.setEnabled(index + 1 < card.slots.length);
            earlier.setAlpha(earlier.isEnabled() ? 1f : .45f);
            later.setAlpha(later.isEnabled() ? 1f : .45f);
        }
        picture.setContentDescription(label + " · " + card.headline);
        loading.setVisibility(VISIBLE);
        retry.setVisibility(GONE);
        try {
            download = photos.submit(() -> {
                Bitmap result = null;
                try {
                    if (generation != request) return;
                    result = ClubApi.cover(path, session);
                    if (session != null && !session.equals(new SessionVault(host).restore())) result = null;
                } catch (Exception unavailable) { result = null; }
                Bitmap photo = result;
                host.runOnUiThread(() -> {
                    if (request != generation || !bound.getAsBoolean() || index != card.photo
                            || !path.equals(card.image())) return;
                    loading.setVisibility(GONE);
                    if (photo != null) picture.setImageBitmap(photo);
                    else retry.setVisibility(VISIBLE);
                });
            });
        } catch (RejectedExecutionException full) {
            loading.setVisibility(GONE);
            retry.setVisibility(VISIBLE);
        }
    }

    /** Claim only an intentional horizontal drag. Vertical motion stays with the list. */
    private final class Swipe implements OnTouchListener {
        private final int slop = ViewConfiguration.get(host).getScaledTouchSlop();
        private float startX, startY;
        private boolean horizontal;

        @Override public boolean onTouch(View view, MotionEvent event) {
            float dx = event.getX() - startX, dy = event.getY() - startY;
            switch (event.getActionMasked()) {
                case MotionEvent.ACTION_DOWN -> {
                    startX = event.getX();
                    startY = event.getY();
                    horizontal = false;
                }
                case MotionEvent.ACTION_MOVE -> {
                    if (!horizontal && Math.abs(dx) > slop && Math.abs(dx) > 2 * Math.abs(dy)) {
                        horizontal = true;
                        view.getParent().requestDisallowInterceptTouchEvent(true);
                    }
                }
                case MotionEvent.ACTION_UP -> {
                    if (horizontal && Math.abs(dx) > Math.max(slop, dp(32))) step(dx > 0 ? -1 : 1);
                    else if (!horizontal && Math.abs(dx) < slop && Math.abs(dy) < slop) view.performClick();
                }
            }
            return true;
        }
    }
}
