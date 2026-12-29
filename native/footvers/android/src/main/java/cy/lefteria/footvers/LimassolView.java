package cy.lefteria.footvers;

import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.PointF;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.SystemClock;
import android.text.TextPaint;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.TextView;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;
import java.util.Set;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.LimassolGeometry.*;
import static cy.lefteria.footvers.FriendMapPolicy.Focus;

/** Local geometry persists across catalogue refreshes. The two data modes never share an overlay. */
final class LimassolView extends FrameLayout {
    private final CommunityActivity page;
    interface Selection { void choose(WorldCatalog.Page item, BoardLayout.Offer board); }
    private final Selection select;
    private final Camera camera = new Camera();
    private final List<Pin> pins = new ArrayList<>();
    private final Overlay overlay;
    private final LimassolSurface city;
    private final TextView status;
    private WorldMap fallback;
    private Pin self, peer;
    private Focus lens = Focus.PAIR;
    private View preview;
    private BoardLayout.Offer highlighted;
    private int mapHeight;
    private boolean failed, ready, outside, positioned;
    private float[] projection;
    private Button dimension, pitch;
    private LinearLayout tools;
    private final List<Button> movement = new ArrayList<>();

    private static final class Pin {
        final double lat, lon;
        final WorldCatalog.Page item;
        final long until;
        final String label;
        final BoardLayout.Offer offer;
        VenueBoard sign;
        BoardLayout.Box target;
        Pin(double lat, double lon, String label, WorldCatalog.Page item, long until) {
            this.lat = lat; this.lon = lon; this.label = label; this.item = item; this.until = until;
            offer = null;
            sign = null;
        }
        Pin(WorldCatalog.Page item, BoardLayout.Offer offer) {
            this.lat = item.lat; this.lon = item.lon; this.label = item.name; this.item = item;
            this.until = Long.MAX_VALUE;
            this.offer = offer;
        }
        boolean active() {
            return item == null ? SystemClock.elapsedRealtime() < until
                    : offer != null ? offer.matches(item.board(), SystemClock.elapsedRealtime())
                    : item.live("listing", item.clock.current()) != null;
        }
    }

    LimassolView(CommunityActivity page, Selection select) {
        super(page);
        this.page = page;
        this.select = select;
        setSaveFromParentEnabled(false);
        setImportantForAutofill(IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        setBackgroundColor(0xff0e1b21);
        city = new LimassolSurface(page, () -> {
            if (!failed) { ready = true; updateMode(); }
        }, this::unavailable);
        addView(city, -1, -1);
        overlay = new Overlay();
        addView(overlay, -1, -1);
        status = page.label("Φόρτωση Τσιρείου…", 13, WHITE);
        status.setBackgroundColor(0xeb0e1519);
        status.setGravity(Gravity.CENTER);
        status.setAccessibilityLiveRegion(ACCESSIBILITY_LIVE_REGION_POLITE);
        addView(status, new LayoutParams(-1, -2, Gravity.BOTTOM));
        setVenues(Collections.emptyList(), Collections.emptySet());
    }

    private void unavailable() {
        if (failed) return;
        failed = true;
        removeView(city);
        updateMode();
    }

    void setVenues(List<WorldCatalog.Page> venues, Set<WorldCatalog.Page> promoted) {
        if (select == null && (!venues.isEmpty() || !promoted.isEmpty())) throw new IllegalStateException();
        overlay.pressed = null;
        pins.clear();
        for (WorldCatalog.Page venue : venues) {
            if (venue.live("listing", venue.clock.current()) == null) continue;
            BoardLayout.Offer offer = promoted.contains(venue) ? venue.board() : null;
            pins.add(new Pin(venue, offer));
        }
        if (fallback != null) removeView(fallback);
        fallback = new WorldMap(page, venues, select == null ? null : venue ->
                select.choose(venue, promoted.contains(venue) ? venue.board() : null));
        fallback.flatOnly();
        addView(fallback, 1, new LayoutParams(-1, -1));
        outside = false;
        updateMode();
    }

    void preview(View panel, BoardLayout.Offer board) {
        if (select == null) return;
        if (preview != null) removeView(preview);
        if (mapHeight == 0) mapHeight = getLayoutParams().height;
        preview = panel;
        if (pitch != null) pitch.setVisibility(panel == null ? VISIBLE : GONE);
        highlighted = board;
        overlay.pressed = null;
        overlay.invalidate();
        ((LayoutParams) status.getLayoutParams()).gravity = panel == null ? Gravity.BOTTOM : Gravity.TOP;
        if (panel == null) {
            getLayoutParams().height = mapHeight;
            requestLayout();
            return;
        }
        // Keep the focused anchor clear of the tray even with enlarged text.
        panel.addOnLayoutChangeListener((view, left, top, right, bottom, l, t, r, b) -> {
            if (preview != view) return;
            int height = Math.max(mapHeight, 2 * (bottom - top) + page.dp(98));
            if (getLayoutParams().height != height) {
                getLayoutParams().height = height;
                requestLayout();
            }
        });
        addView(panel, new LayoutParams(-1, -2, Gravity.BOTTOM));
    }

    private void updateMode() {
        boolean flatMap = failed || outside;
        fallback.setVisibility(flatMap ? VISIBLE : GONE);
        overlay.setVisibility(!flatMap && ready ? VISIBLE : GONE);
        if (!failed) city.setVisibility(outside ? INVISIBLE : VISIBLE);
        String note = failed ? "Η τοπική σκηνή δεν φόρτωσε · σχηματικός χάρτης 2D"
                : outside && select == null ? "Σχηματικός χάρτης 2D"
                : outside ? "Εκτός Τσιρείου · σχηματικός χάρτης 2D"
                : !ready ? "Φόρτωση Τσιρείου…" : "";
        status.setText(note);
        status.setVisibility(note.isEmpty() ? GONE : VISIBLE);
        if (dimension != null) {
            dimension.setText(camera.flat ? "3D" : "2D");
            dimension.setContentDescription(camera.flat ? "Τρισδιάστατη προβολή" : "Κάτοψη");
            dimension.setEnabled(!flatMap);
            for (Button control : movement) control.setEnabled(!flatMap);
        }
        refresh();
    }

    void addTools() {
        tools = new LinearLayout(page);
        tools.setGravity(Gravity.CENTER_VERTICAL);
        dimension = control("2D", "Κάτοψη", () -> {
            camera.flat = !camera.flat;
            if (select == null && self != null) centerFriends();
            else updateMode();
        });
        control("−", "Σμίκρυνση", () -> zoom(.67));
        control("+", "Μεγέθυνση", () -> zoom(1.5));
        movement.add(control("↶", "Περιστροφή αριστερά", () -> turn(-1)));
        movement.add(control("↷", "Περιστροφή δεξιά", () -> turn(1)));
        page.fields.addView(tools, -1, -2);
        tools = new LinearLayout(page);
        tools.setGravity(Gravity.CENTER_VERTICAL);
        movement.add(control("←", "Μετακίνηση αριστερά", () -> move(-1, 0)));
        movement.add(control("↑", "Μετακίνηση προς τα πάνω", () -> move(0, -1)));
        control("◎", select == null ? "Εστίαση στις θέσεις" : "Επιστροφή στο Τσίρειο", this::reset);
        movement.add(control("↓", "Μετακίνηση προς τα κάτω", () -> move(0, 1)));
        movement.add(control("→", "Μετακίνηση δεξιά", () -> move(1, 0)));
        page.fields.addView(tools, -1, -2);
        if (select != null) {
            tools = new LinearLayout(page);
            pitch = control("Θέα από το γήπεδο", "Θέα από το γήπεδο του Τσιρείου", () -> {
                if (failed || preview != null) return;
                outside = false;
                fallback.focus(null);
                camera.pitchView();
                updateMode();
            });
            pitch.setTextSize(15);
            movement.add(pitch);
            page.fields.addView(tools, -1, -2);
        }
        TextView source = page.label("© OpenStreetMap contributors · ODbL", 14, GOLD);
        source.setGravity(Gravity.CENTER);
        source.setMinHeight(page.dp(48));
        source.setFocusable(true);
        source.setContentDescription("© OpenStreetMap contributors · ODbL · Πληροφορίες άδειας");
        source.setOnClickListener(v -> {
            if (select == null) {
                page.message("Άδεια ODbL · www.openstreetmap.org/copyright");
                return;
            }
            try {
                page.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://www.openstreetmap.org/copyright")));
            } catch (RuntimeException unavailable) {
                page.message("Άδεια ODbL · www.openstreetmap.org/copyright");
            }
        });
        page.fields.addView(source, page.fields.indexOfChild(this) + 1, new LinearLayout.LayoutParams(-1, -2));
        page.fields.addView(page.label("Λεμεσός · Τσίρειο · 1,4 × 1,4 χλμ. Τα ύψη και τα υλικά των κτιρίων είναι ενδεικτικά.", 13, 0xffbdbdbd));
        updateMode();
    }

    private Button control(String label, String name, Runnable action) {
        Button b = new Button(page);
        b.setText(label);
        b.setAllCaps(false);
        b.setMinHeight(page.dp(48));
        b.setPadding(0, 0, 0, 0);
        b.setTextColor(GOLD);
        b.setTextSize(17);
        b.setContentDescription(name);
        b.setTooltipText(name);
        b.setOnClickListener(v -> { if (isAttachedToWindow()) action.run(); });
        tools.addView(b, new LinearLayout.LayoutParams(0, -2, 1));
        return b;
    }

    private void reset() {
        camera.reset(getWidth(), getHeight());
        if (select == null) focusFriends(Focus.PAIR);
        else {
            outside = false;
            fallback.focus(null);
            updateMode();
        }
    }

    private void zoom(double factor) {
        if (failed || outside) { fallback.zoom(factor); return; }
        camera.center(camera.x, camera.y, camera.span / factor);
        refresh();
    }

    private void turn(int sign) {
        camera.angle = Math.IEEEremainder(camera.angle + sign * Math.PI / 8, 2 * Math.PI);
        refresh();
    }

    private void move(int dx, int dy) {
        double x = getWidth() * .5, y = getHeight() * .5;
        camera.gesture(x, y, x - dx * getWidth() * .18, y - dy * getHeight() * .18,
                getWidth(), getHeight(), 1, 0);
        refresh();
    }

    void focus(WorldCatalog.Page item) {
        if (select == null || item.live("listing", item.clock.current()) == null) return;
        outside = !contains(item.lat, item.lon);
        if (outside || failed) fallback.focus(item);
        else {
            camera.touchline = false;
            camera.center(east(item.lon), north(item.lat), 260);
        }
        updateMode();
    }

    void self(double lat, double lon, long until) {
        if (select != null) return;
        self = new Pin(lat, lon, "Ε", null, until);
        fallback.self(lat, lon, until);
        centerFriends();
    }

    void peer(double lat, double lon, String initials, long until) {
        if (select != null || self == null || !self.active() || SystemClock.elapsedRealtime() >= until) return;
        peer = new Pin(lat, lon, initials, null, until);
        fallback.peer(lat, lon, initials, until);
        centerFriends();
    }

    String separation() {
        if (select != null || self == null || !self.active() || peer == null || !peer.active()) return "";
        return FriendMapPolicy.distance(self.lat, self.lon, peer.lat, peer.lon);
    }

    void focusFriends(Focus next) {
        if (select != null || self == null || !self.active()) return;
        if (next != Focus.SELF && (peer == null || !peer.active())) return;
        lens = next;
        fallback.focusFriends(lens);
        centerFriends();
    }

    void clearPeer() {
        peer = null;
        lens = Focus.PAIR;
        fallback.clearPeer();
        centerFriends();
    }

    void clearPrivate() {
        self = null; peer = null;
        lens = Focus.PAIR;
        fallback.clearPrivate();
        camera.reset();
        outside = false;
        updateMode();
    }

    private void centerFriends() {
        if (self == null || !self.active()) { clearPrivate(); return; }
        Pin other = peer != null && peer.active() ? peer : self;
        Pin a = lens == Focus.FRIEND ? other : self;
        Pin b = lens == Focus.SELF ? self : other;
        double span = lens == Focus.PAIR ? FriendMapPolicy.pairSpan(east(b.lon) - east(a.lon),
                north(b.lat) - north(a.lat), getWidth(), getHeight(), page.dp(48)) : 150;
        boolean relative = !contains(a.lat, a.lon) || !contains(b.lat, b.lon) || span == 0;
        if (relative && !outside) fallback.focusFriends(lens);
        outside = relative;
        if (outside) {
            // The hidden GL camera must not keep an older peer's coordinates.
            camera.reset();
            projection = null;
            if (!failed) city.update(camera.matrix(Math.max(1, getWidth()), Math.max(1, getHeight())));
        } else {
            camera.angle = 0;
            camera.center(east((a.lon + b.lon) / 2), north((a.lat + b.lat) / 2), span);
        }
        updateMode();
    }

    @Override protected void onSizeChanged(int w, int h, int oldw, int oldh) {
        super.onSizeChanged(w, h, oldw, oldh);
        if (!positioned && w > 0 && h > 0) {
            positioned = true;
            if (select != null) camera.reset(w, h);
        }
        if (select == null && self != null && w > 0 && h > 0) {
            fallback.focusFriends(lens);
            centerFriends();
        } else refresh();
    }

    private void refresh() {
        if (getWidth() <= 0 || getHeight() <= 0 || failed || outside) return;
        projection = camera.matrix(getWidth(), getHeight());
        city.update(projection);
        overlay.invalidate();
    }

    private final class Overlay extends View {
        private final TextPaint paint = new TextPaint(Paint.ANTI_ALIAS_FLAG);
        private final BoardLayout slots = new BoardLayout();
        private final FriendPins friends = new FriendPins(getResources().getDisplayMetrics().density);
        private final int slop = ViewConfiguration.get(page).getScaledTouchSlop();
        private Pin pressed;
        private float startX, startY, lastX, lastY;
        private double distance, direction;
        private boolean moved;
        private int fingers;

        Overlay() {
            super(page);
            setClickable(true);
            setFilterTouchesWhenObscured(true);
            setContentDescription(select == null ? "Ιδιωτικός χάρτης δύο φίλων" :
                    "Τρισδιάστατος χάρτης Τσιρείου. Οι πινακίδες ανοίγουν και από τη λίστα χώρων.");
            paint.setTypeface(Typeface.DEFAULT_BOLD);
        }

        @Override protected void onDraw(Canvas canvas) {
            if (projection == null) return;
            int w = getWidth();
            paint.setColor(0xdb0d151c);
            float cx = w - page.dp(25), cy = page.dp(25);
            canvas.drawCircle(cx, cy, page.dp(18), paint);
            canvas.save();
            canvas.rotate((float)Math.toDegrees(camera.angle), cx, cy);
            paint.setTextSize(page.dp(13));
            paint.setTextAlign(Paint.Align.CENTER);
            paint.setColor(WHITE);
            canvas.drawText("Β", cx, cy + page.dp(5), paint);
            paint.setStrokeWidth(page.dp(2));
            paint.setColor(GOLD);
            canvas.drawLine(cx, cy - page.dp(15), cx, cy - page.dp(8), paint);
            canvas.restore();
            if (select == null) {
                if (self != null && self.active()) {
                    boolean live = peer != null && peer.active();
                    friends.draw(canvas, getWidth(), project(self), live ? project(peer) : null, live ? peer.label : "");
                }
            } else {
                slots.start(getWidth(), getHeight(), getResources().getDisplayMetrics().density);
                for (Pin pin : pins) {
                    pin.target = null;
                    if (pin.offer != null && pin.active() && contains(pin.lat, pin.lon)) pin(canvas, pin, GOLD);
                }
                for (Pin pin : pins)
                    if (pin.offer == null && pin.active() && contains(pin.lat, pin.lon)) pin(canvas, pin, GOLD);
            }
        }

        private PointF project(Pin item) {
            float[] m = projection;
            double e = east(item.lon), n = north(item.lat);
            double clip = m[3] * e + m[7] * n + m[15];
            if (clip < .08) return null;
            float x = (float)((1 + (m[0] * e + m[4] * n + m[12]) / clip) * getWidth() / 2);
            float y = (float)((1 - (m[1] * e + m[5] * n + m[13]) / clip) * getHeight() / 2);
            return x < 0 || x >= getWidth() || y < 0 || y >= getHeight() ? null : new PointF(x, y);
        }

        private void pin(Canvas canvas, Pin item, int color) {
            PointF point = project(item);
            if (point == null) return;
            float x = point.x, y = point.y;
            if (item.offer != null) {
                float width = Math.min(getWidth() - page.dp(12), Math.min(page.dp(194), Math.max(page.dp(150), getWidth() * .52f)));
                if (width < page.dp(144)) return;
                item.target = slots.place(x, y, width, page.dp(80), true);
                if (item.target != null) {
                    if (item.sign == null) item.sign = new VenueBoard(getResources().getDisplayMetrics().density,
                            item.label, item.offer.copy());
                    item.sign.draw(canvas, item.target, x, y, pressed == item || item.offer.equals(highlighted));
                }
                return;
            }
            paint.setTextSize(page.dp(12));
            String label = TextUtils.ellipsize("Χορηγός · " + item.label, paint,
                    getWidth() * .54f, TextUtils.TruncateAt.END).toString();
            float half = paint.measureText(label) / 2 + page.dp(9);
            float hit = (float) Math.ceil(getResources().getDisplayMetrics().density * 48);
            item.target = slots.place(x, y, Math.max(hit, half * 2), hit, false);
            if (item.target == null) return;
            float px = item.target.centerX(), py = item.target.centerY();
            paint.setColor(color);
            paint.setStrokeWidth(page.dp(2));
            canvas.drawCircle(x, y, page.dp(4), paint);
            canvas.drawLine(x, y, px, py, paint);
            canvas.drawRoundRect(px - half, py - page.dp(14), px + half, py + page.dp(14),
                    page.dp(9), page.dp(9), paint);
            paint.setColor(INK);
            canvas.drawText(label, px, py - (paint.ascent() + paint.descent()) / 2, paint);
        }

        private Pin hit(float x, float y) {
            if (select == null || !hasWindowFocus() || !isShown() || !isAttachedToWindow()) return null;
            for (Pin pin : pins) {
                if (pin.target != null && pin.target.covers(x, y) && pin.active()) return pin;
            }
            return null;
        }

        private void sample(MotionEvent e, boolean apply) {
            int count = Math.min(e.getPointerCount(), 2);
            float x = e.getX(), y = e.getY();
            double d = 0, angle = 0;
            if (count > 1) {
                double dx = e.getX(1) - x, dy = e.getY(1) - y;
                x += dx / 2; y += dy / 2;
                d = Math.hypot(dx, dy);
                angle = Math.atan2(dy, dx);
                moved = true;
            } else if (Math.hypot(x - startX, y - startY) > slop) moved = true;
            if (moved && pressed != null) { pressed = null; invalidate(); }
            if (apply && count == fingers && moved) {
                boolean paired = count == 2 && d > slop && distance > slop;
                camera.gesture(lastX, lastY, x, y, getWidth(), getHeight(),
                        paired ? d / distance : 1, paired ? angle - direction : 0);
                refresh();
            }
            fingers = count; lastX = x; lastY = y; distance = d; direction = angle;
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            switch (e.getActionMasked()) {
                case MotionEvent.ACTION_DOWN -> {
                    getParent().requestDisallowInterceptTouchEvent(true);
                    startX = e.getX(); startY = e.getY(); moved = false;
                    pressed = hit(startX, startY);
                    if (pressed != null) invalidate();
                    sample(e, false);
                }
                case MotionEvent.ACTION_POINTER_DOWN -> sample(e, false);
                case MotionEvent.ACTION_MOVE -> sample(e, true);
                case MotionEvent.ACTION_POINTER_UP -> { moved = true; fingers = 0; }
                case MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_UP -> {
                    getParent().requestDisallowInterceptTouchEvent(false);
                    Pin candidate = pressed;
                    pressed = null;
                    if (candidate == null) return true;
                    invalidate();
                    if (e.getActionMasked() == MotionEvent.ACTION_UP && !moved && select != null
                            && Math.hypot(e.getX() - startX, e.getY() - startY) <= slop
                            && candidate == hit(e.getX(), e.getY())) {
                        performClick();
                        select.choose(candidate.item, candidate.offer);
                    }
                }
            }
            return true;
        }

        @Override public boolean performClick() {
            super.performClick();
            return true;
        }
    }
}
