package cy.lefteria.footvers;

import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.View;

import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;

import static cy.lefteria.footvers.CommunityActivity.GOLD;
import static cy.lefteria.footvers.CommunityActivity.INK;
import static cy.lefteria.footvers.CommunityActivity.SURFACE;
import static cy.lefteria.footvers.CommunityActivity.WHITE;

/** North-up projection with a local scale bar. No tile requests, history, screenshots or provider keys. */
final class WorldMap extends View {
    private static final double RADIUS = 6_378_137;
    private static final class Marker {
        final double lat, lon;
        final String text;
        final int color;
        final WorldCatalog.Page page;
        final long until;
        float x, y;

        Marker(double lat, double lon, String text, int color, WorldCatalog.Page page, long until) {
            this.lat = lat;
            this.lon = lon;
            this.text = text;
            this.color = color;
            this.page = page;
            this.until = until;
        }

        boolean current() {
            return page == null ? SystemClock.elapsedRealtime() < until : page.live("listing", page.clock.current()) != null;
        }
    }

    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final CommunityActivity host;
    private final List<Marker> venues = new ArrayList<>();
    private final Consumer<WorldCatalog.Page> select;
    private Marker self, peer;
    private WorldCatalog.Page focus;
    private float downX, downY;
    private double zoom = 1;

    WorldMap(CommunityActivity host, List<WorldCatalog.Page> pages, Consumer<WorldCatalog.Page> select) {
        super(host);
        this.host = host;
        this.select = select;
        setSaveEnabled(false);
        setBackgroundColor(SURFACE);
        setContentDescription(select == null ? "Ιδιωτικός χάρτης φίλων" : "Χάρτης χορηγούμενων χώρων. Επιλογή και από τη λίστα.");
        setImportantForAutofill(IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        setClickable(select != null);
        for (WorldCatalog.Page page : pages) {
            venues.add(new Marker(page.lat, page.lon, String.valueOf(venues.size() + 1), GOLD, page, Long.MAX_VALUE));
        }
    }

    void focus(WorldCatalog.Page venue) {
        focus = venue;
        zoom = venue == null ? 1 : 4;
        invalidate();
    }

    void zoom(double ratio) {
        zoom = Math.max(1, Math.min(256, zoom * ratio));
        invalidate();
    }

    void self(double lat, double lon, long until) {
        self = new Marker(lat, lon, "Ε", WHITE, null, until);
        invalidate();
    }
    void peer(double lat, double lon, long until) {
        peer = new Marker(lat, lon, "Φ", GOLD, null, until);
        invalidate();
    }
    void clearPeer() { peer = null; invalidate(); }
    void clearPrivate() { self = null; clearPeer(); }

    // Center on a local meridian, avoiding a long arc across the date line.
    private double east(double longitude, double origin) {
        return RADIUS * Math.toRadians(Math.IEEEremainder(longitude - origin, 360));
    }

    private double north(double lat) {
        return RADIUS * Math.log(Math.tan(Math.PI / 4 + Math.toRadians(Math.max(-85.051, Math.min(85.051, lat))) / 2));
    }

    @Override protected void onDraw(Canvas canvas) {
        super.onDraw(canvas);
        float w = getWidth(), h = getHeight(), pad = host.dp(30);
        if (w <= 2 * pad || h <= 2 * pad) return;
        ArrayList<Marker> points = new ArrayList<>();
        for (Marker venue : venues) if (venue.current()) points.add(venue);
        if (self != null && self.current()) {
            points.add(self);
            if (peer != null && peer.current()) points.add(peer);
        }
        if (points.isEmpty()) return;
        double meridian = points.get(0).lon;
        double left = 0, right = 0, bottom = Double.MAX_VALUE, top = -Double.MAX_VALUE;
        for (Marker point : points) {
            double x = east(point.lon, meridian), y = north(point.lat);
            left = Math.min(left, x); right = Math.max(right, x);
            bottom = Math.min(bottom, y); top = Math.max(top, y);
        }
        double centerX = focus == null ? (left + right) / 2 : east(focus.lon, meridian);
        double centerY = focus == null ? (bottom + top) / 2 : north(focus.lat);
        double floor = select == null ? 500 : 4000;
        double scale = zoom * Math.min((w - 2 * pad) / Math.max(floor, right - left),
                (h - 2 * pad) / Math.max(floor, top - bottom));
        double pixelsPerMeter = scale * Math.cosh(centerY / RADIUS);
        double distance = Math.pow(10, Math.floor(Math.log10(w / 3 / pixelsPerMeter)));
        if (distance * 5 * pixelsPerMeter < w / 3) distance *= 5;
        else if (distance * 2 * pixelsPerMeter < w / 3) distance *= 2;
        float step = (float) (distance * pixelsPerMeter);
        brush.setColor(WHITE);
        brush.setAlpha(25);
        brush.setStrokeWidth(1);
        for (float x = w / 2 % step; x < w; x += step) canvas.drawLine(x, 0, x, h, brush);
        for (float y = h / 2 % step; y < h; y += step) canvas.drawLine(0, y, w, y, brush);
        brush.setColor(WHITE);
        brush.setTypeface(Typeface.DEFAULT_BOLD);
        brush.setTextSize(host.dp(11));
        brush.setTextAlign(Paint.Align.LEFT);
        canvas.drawText("↑ Β", host.dp(10), host.dp(17), brush);
        brush.setStrokeWidth(host.dp(2));
        canvas.drawLine(host.dp(12), h - host.dp(10), host.dp(12) + step, h - host.dp(10), brush);
        String unit = distance >= 1000 ? Math.round(distance / 1000) + " χλμ." : Math.round(distance) + " μ.";
        canvas.drawText("≈ " + unit, host.dp(12), h - host.dp(17), brush);
        brush.setTextAlign(Paint.Align.CENTER);
        for (Marker point : points) {
            point.x = (float) (w / 2 + (east(point.lon, meridian) - centerX) * scale);
            point.y = (float) (h / 2 - (north(point.lat) - centerY) * scale);
            if (point.page == null || point.page != focus) drawMarker(canvas, point);
        }
        if (focus != null) for (Marker point : points) if (point.page == focus) drawMarker(canvas, point);
    }

    private void drawMarker(Canvas canvas, Marker point) {
        brush.setColor(point.page != null && point.page == focus ? WHITE : point.color);
        brush.setAlpha(55);
        canvas.drawCircle(point.x, point.y, host.dp(21), brush);
        brush.setAlpha(255);
        canvas.drawCircle(point.x, point.y, host.dp(14), brush);
        brush.setColor(INK);
        canvas.drawText(point.text, point.x, point.y - (brush.ascent() + brush.descent()) / 2, brush);
    }

    @Override public boolean onTouchEvent(MotionEvent event) {
        if (select == null) return false;
        if (event.getActionMasked() == MotionEvent.ACTION_DOWN) {
            downX = event.getX();
            downY = event.getY();
        } else if (event.getActionMasked() == MotionEvent.ACTION_UP
                && Math.hypot(event.getX() - downX, event.getY() - downY) < host.dp(12)) {
            Marker best = null;
            double radius = host.dp(24);
            for (Marker item : venues) {
                double d = Math.hypot(item.x - downX, item.y - downY);
                if (d < radius && item.current()) { radius = d; best = item; }
            }
            if (best != null) {
                performClick();
                select.accept(best.page);
            }
        }
        return true;
    }

    @Override public boolean performClick() {
        super.performClick();
        return true;
    }
}
