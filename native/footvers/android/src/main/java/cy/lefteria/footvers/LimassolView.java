package cy.lefteria.footvers;

import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Paint;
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
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.WHITE;
import static cy.lefteria.footvers.LimassolGeometry.*;

/** Local geometry persists across catalogue refreshes. The two data modes never share an overlay. */
final class LimassolView extends FrameLayout {
    private final CommunityActivity page;
    private final Consumer<WorldCatalog.Page> select;
    private final Camera camera = new Camera();
    private final List<Pin> pins = new ArrayList<>();
    private final Overlay overlay;
    private final LimassolSurface city;
    private final TextView status;
    private WorldMap fallback;
    private Pin self, peer;
    private boolean failed, ready, outside;
    private float[] projection;
    private Button dimension;
    private LinearLayout tools;
    private final List<Button> movement = new ArrayList<>();

    private static final class Pin {
        final double lat, lon;
        final WorldCatalog.Page item;
        final long until;
        final String label;
        float px, py, radius;
        boolean drawn;
        Pin(double lat, double lon, String label, WorldCatalog.Page item, long until) {
            this.lat = lat; this.lon = lon; this.label = label; this.item = item; this.until = until;
        }
        boolean active() {
            return item == null ? SystemClock.elapsedRealtime() < until
                    : item.live("listing", item.clock.current()) != null;
        }
    }

    LimassolView(CommunityActivity page, Consumer<WorldCatalog.Page> select) {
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
        setVenues(Collections.emptyList());
    }

    private void unavailable() {
        if (failed) return;
        failed = true;
        removeView(city);
        updateMode();
    }

    void setVenues(List<WorldCatalog.Page> venues) {
        if (select == null && !venues.isEmpty()) throw new IllegalStateException();
        pins.clear();
        for (WorldCatalog.Page venue : venues) {
            if (venue.live("listing", venue.clock.current()) == null) continue;
            pins.add(new Pin(venue.lat, venue.lon, venue.name, venue, Long.MAX_VALUE));
        }
        if (fallback != null) removeView(fallback);
        fallback = new WorldMap(page, venues, select);
        fallback.flatOnly();
        addView(fallback, 1, new LayoutParams(-1, -1));
        outside = false;
        updateMode();
    }

    private void updateMode() {
        boolean flatMap = failed || outside;
        fallback.setVisibility(flatMap ? VISIBLE : GONE);
        overlay.setVisibility(!flatMap && ready ? VISIBLE : GONE);
        if (!failed) city.setVisibility(outside ? INVISIBLE : VISIBLE);
        String note = failed ? "Η τοπική σκηνή δεν φόρτωσε · σχηματικός χάρτης 2D"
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
        dimension = control("2D", "Κάτοψη", () -> { camera.flat = !camera.flat; updateMode(); });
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
        page.fields.addView(page.label("Λεμεσός · Τσίρειο · 1,4 × 1,4 χλμ. Τα ύψη είναι εκτιμήσεις.", 13, 0xffbdbdbd));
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
        camera.reset();
        if (select == null) centerFriends();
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
        else camera.center(east(item.lon), north(item.lat), 260);
        updateMode();
    }

    void self(double lat, double lon, long until) {
        if (select != null) return;
        self = new Pin(lat, lon, "Ε", null, until);
        fallback.self(lat, lon, until);
        centerFriends();
    }

    void peer(double lat, double lon, long until) {
        if (select != null || self == null || !self.active()) return;
        peer = new Pin(lat, lon, "Φ", null, until);
        fallback.peer(lat, lon, until);
        centerFriends();
    }

    void clearPeer() {
        peer = null;
        fallback.clearPeer();
        centerFriends();
    }

    void clearPrivate() {
        self = null; peer = null;
        fallback.clearPrivate();
        camera.reset();
        outside = false;
        updateMode();
    }

    private void centerFriends() {
        camera.angle = 0;
        if (self == null || !self.active()) { clearPrivate(); return; }
        Pin other = peer != null && peer.active() ? peer : self;
        outside = !contains(self.lat, self.lon) || !contains(other.lat, other.lon);
        double width = Math.hypot(east(other.lon) - east(self.lon), north(other.lat) - north(self.lat)) * 2.4;
        if (width > 1360) outside = true;
        if (!outside) camera.center(east((other.lon + self.lon) / 2), north((other.lat + self.lat) / 2),
                Math.max(220, width));
        updateMode();
    }

    @Override protected void onSizeChanged(int w, int h, int oldw, int oldh) {
        super.onSizeChanged(w, h, oldw, oldh);
        refresh();
    }

    private void refresh() {
        if (getWidth() <= 0 || getHeight() <= 0 || failed || outside) return;
        projection = camera.matrix(getWidth(), getHeight());
        city.update(projection);
        overlay.invalidate();
    }

    private final class Overlay extends View {
        private final TextPaint paint = new TextPaint(Paint.ANTI_ALIAS_FLAG);
        private final int slop = ViewConfiguration.get(page).getScaledTouchSlop();
        private float startX, startY, lastX, lastY;
        private double distance, direction;
        private boolean moved;
        private int fingers;

        Overlay() {
            super(page);
            setClickable(true);
            setContentDescription(select == null ? "Ιδιωτικός χάρτης δύο φίλων" :
                    "Τρισδιάστατος χάρτης Τσιρείου. Χρησιμοποίησε τα χειριστήρια ή τη λίστα χώρων.");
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
                    pin(canvas, self, WHITE);
                    if (peer != null && peer.active()) pin(canvas, peer, GOLD);
                }
            } else {
                for (Pin pin : pins) {
                    pin.drawn = false;
                    if (pin.active() && contains(pin.lat, pin.lon)) pin(canvas, pin, GOLD);
                }
            }
        }

        private void pin(Canvas canvas, Pin item, int color) {
            float[] m = projection;
            double e = east(item.lon), n = north(item.lat);
            double clip = m[3] * e + m[7] * n + m[15];
            if (clip < .08) return;
            float x = (float)((1 + (m[0] * e + m[4] * n + m[12]) / clip) * getWidth() / 2);
            float y = (float)((1 - (m[1] * e + m[5] * n + m[13]) / clip) * getHeight() / 2);
            if (x < 0 || x >= getWidth() || y < 0 || y >= getHeight()) return;
            item.drawn = true;
            item.px = x; item.py = y - page.dp(26);
            paint.setColor(color);
            paint.setStrokeWidth(page.dp(2));
            canvas.drawCircle(x, y, page.dp(4), paint);
            canvas.drawLine(x, y, x, item.py, paint);
            boolean venue = item.item != null;
            paint.setTextSize(page.dp(12));
            String label = venue ? TextUtils.ellipsize("Χορηγός · " + item.label, paint,
                    getWidth() * .54f, TextUtils.TruncateAt.END).toString() : item.label;
            float half = venue ? (paint.measureText(label) / 2 + page.dp(9)) : page.dp(15);
            item.radius = Math.max(page.dp(24), half);
            item.px = Math.max(half, Math.min(getWidth() - half, x));
            item.py = Math.max(page.dp(15), item.py);
            canvas.drawRoundRect(item.px - half, item.py - page.dp(14), item.px + half, item.py + page.dp(14),
                    page.dp(9), page.dp(9), paint);
            paint.setColor(INK);
            canvas.drawText(label, item.px, item.py - (paint.ascent() + paint.descent()) / 2, paint);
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
                    sample(e, false);
                }
                case MotionEvent.ACTION_POINTER_DOWN -> sample(e, false);
                case MotionEvent.ACTION_MOVE -> sample(e, true);
                case MotionEvent.ACTION_POINTER_UP -> { moved = true; fingers = 0; }
                case MotionEvent.ACTION_CANCEL, MotionEvent.ACTION_UP -> {
                    getParent().requestDisallowInterceptTouchEvent(false);
                    if (e.getActionMasked() != MotionEvent.ACTION_UP || moved || select == null) return true;
                    for (int i = pins.size() - 1; i >= 0; i--) {
                        Pin pin = pins.get(i);
                        if (!pin.drawn || !pin.active() || Math.abs(pin.py - e.getY()) > page.dp(24)
                                || Math.abs(pin.px - e.getX()) > pin.radius) continue;
                        performClick();
                        select.accept(pin.item);
                        break;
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
