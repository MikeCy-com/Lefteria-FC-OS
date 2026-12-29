package cy.lefteria.footvers;

import android.content.Context;
import android.graphics.Rect;
import android.os.SystemClock;
import android.view.View;
import android.view.ViewTreeObserver;

import org.json.JSONObject;

import java.util.UUID;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/** Short-lived observations only. Never count fetching, preloading or binding a row as a view. */
final class BusinessSignals {
    private static final ThreadPoolExecutor SEND = new ThreadPoolExecutor(0, 1, 5, TimeUnit.SECONDS,
            new ArrayBlockingQueue<>(16), new ThreadPoolExecutor.DiscardPolicy());
    private final UUID business, post, campaign, delivery;
    private final String token;
    private final long until;
    private boolean seen, opened;

    private BusinessSignals(UUID business, UUID post, UUID campaign, UUID delivery, String token, long until) {
        this.business = business;
        this.post = post;
        this.campaign = campaign;
        this.delivery = delivery;
        this.token = token;
        this.until = until;
    }

    static void visit(View view, UUID business, String token) {
        new BusinessSignals(business, null, null, null, token, Long.MAX_VALUE).watch(view, "visit");
    }

    static BusinessSignals post(UUID business, UUID post, String token) {
        return new BusinessSignals(business, post, null, null, token, Long.MAX_VALUE);
    }

    // The server resolves any boosted post from the campaign and delivery, never from a client-supplied post ID.
    static BusinessSignals paid(UUID business, UUID campaign, UUID delivery, String token, long until) {
        return new BusinessSignals(business, null, campaign, delivery, token, until);
    }

    void impression(View view) { watch(view, "impression"); }

    void click(View view) {
        if (opened || !view.isAttachedToWindow() || !view.hasWindowFocus() || !view.isShown()) return;
        opened = true;
        emit(view, "click");
    }

    private void emit(View view, String action) {
        long deadline = Math.min(until, SystemClock.elapsedRealtime() + 5_000L);
        Context app = view.getContext().getApplicationContext();
        SEND.execute(() -> {
            try {
                if (token == null || !token.equals(new SessionVault(app).restore())
                        || SystemClock.elapsedRealtime() >= deadline) return;
                JSONObject event = new JSONObject().put("business_id", business.toString()).put("action", action);
                if (post != null) event.put("post_id", post.toString());
                if (campaign != null) event.put("campaign_id", campaign.toString());
                if (delivery != null) event.put("delivery_id", delivery.toString());
                ClubApi.json(WorldCatalog.PATH + "/interaction", "POST", event, token);
            } catch (Exception unavailable) {
                // No retries or durable queue. Recording a signal must never block a fan action.
            }
        });
    }

    private void watch(View view, String action) {
        class Exposure implements View.OnAttachStateChangeListener, ViewTreeObserver.OnPreDrawListener,
                ViewTreeObserver.OnWindowFocusChangeListener, Runnable {
            final Rect shown = new Rect();
            boolean pending;

            private boolean visible() {
                if (seen || SystemClock.elapsedRealtime() >= until || !view.isAttachedToWindow()
                        || !view.isShown() || !view.hasWindowFocus() || view.getWindowVisibility() != View.VISIBLE
                        || !view.getGlobalVisibleRect(shown)) return false;
                long area = (long) view.getHeight() * view.getWidth();
                return area > 0 && 2L * shown.height() * shown.width() >= area;
            }

            @Override public boolean onPreDraw() {
                if (visible()) {
                    if (!pending) {
                        pending = true;
                        view.postDelayed(this, 750L);
                    }
                } else cancel();
                return true;
            }

            @Override public void onWindowFocusChanged(boolean focused) {
                if (focused) onPreDraw(); else cancel();
            }

            private void cancel() {
                if (pending) view.removeCallbacks(this);
                pending = false;
            }

            @Override public void run() {
                pending = false;
                if (!visible()) return;
                seen = true;
                onViewDetachedFromWindow(view);
                view.removeOnAttachStateChangeListener(this);
                emit(view, action);
            }

            @Override public void onViewAttachedToWindow(View target) {
                ViewTreeObserver tree = view.getViewTreeObserver();
                tree.addOnPreDrawListener(this);
                tree.addOnWindowFocusChangeListener(this);
            }

            @Override public void onViewDetachedFromWindow(View target) {
                cancel();
                ViewTreeObserver tree = view.getViewTreeObserver();
                if (tree.isAlive()) {
                    tree.removeOnPreDrawListener(this);
                    tree.removeOnWindowFocusChangeListener(this);
                }
            }
        }
        Exposure observer = new Exposure();
        view.addOnAttachStateChangeListener(observer);
        if (view.isAttachedToWindow()) observer.onViewAttachedToWindow(view);
        view.invalidate();
    }
}
