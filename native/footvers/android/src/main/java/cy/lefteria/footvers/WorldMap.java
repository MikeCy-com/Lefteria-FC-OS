package cy.lefteria.footvers;

import android.animation.ValueAnimator;
import android.graphics.Canvas;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.PointF;
import android.graphics.Shader;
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
import static cy.lefteria.footvers.FriendMapPolicy.Focus;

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
    private final FriendPins friends;
    private Focus lens = Focus.PAIR;
    private WorldCatalog.Page focus;
    private float downX, downY;
    private double zoom = 1;
    private boolean perspective = ValueAnimator.areAnimatorsEnabled();

    WorldMap(CommunityActivity host, List<WorldCatalog.Page> pages, Consumer<WorldCatalog.Page> select) {
        super(host);
        this.host = host;
        this.select = select;
        friends = new FriendPins(getResources().getDisplayMetrics().density);
        setFilterTouchesWhenObscured(true);
        setSaveEnabled(false);
        setBackgroundColor(SURFACE);
        if (select == null) setOnClickListener(view -> changeView());
        describe();
        setImportantForAutofill(IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        setClickable(true);
        for (WorldCatalog.Page page : pages) {
            venues.add(new Marker(page.lat, page.lon, String.valueOf(venues.size() + 1), GOLD, page, Long.MAX_VALUE));
        }
    }

    private String nextView() { return perspective ? "2D" : "3D"; }

    // Outside the local mesh this view only represents relative geographic positions.
    void flatOnly() {
        perspective = false;
        if (select == null) {
            setOnClickListener(null);
            setClickable(false);
            setContentDescription("Ιδιωτικός σχηματικός χάρτης φίλων");
        }
    }

    void changeView() {
        perspective = !perspective;
        describe();
        invalidate();
    }

    private void describe() {
        setContentDescription(select == null ? "Ιδιωτικός χάρτης φίλων. Πάτησε για " + nextView()
                : "Χάρτης χορηγούμενων χώρων. Επιλογή και από τη λίστα.");
    }

    // Tilt the metric plane only. Limit depth beyond the near edge so distant
    // points behind the camera can never reappear on the other side.
    private float depth(float y, float h) {
        return perspective ? 1 / Math.max(.45f, 1 - .5f * (y / h - .5f)) : 1;
    }

    private float screenX(float x, float y, float w, float h) {
        return perspective ? w / 2 + (x - w / 2) * .76f * depth(y, h) : x;
    }

    private float screenY(float y, float h) {
        return perspective ? .54f * h + (y - h / 2) * .66f * depth(y, h) : y;
    }

    void focus(WorldCatalog.Page venue) {
        if (venue != null && venue.live("listing", venue.clock.current()) == null) venue = null;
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
    void peer(double lat, double lon, String initials, long until) {
        peer = new Marker(lat, lon, initials, GOLD, null, until);
        invalidate();
    }
    void focusFriends(Focus next) {
        if (select != null) return;
        lens = next;
        zoom = 1;
        invalidate();
    }
    void clearPeer() { peer = null; focusFriends(Focus.PAIR); }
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
        float w = getWidth(), h = getHeight();
        float pad = select == null ? Math.min(host.dp(58), Math.min(w, h) * .3f) : host.dp(30);
        if (w <= 2 * pad || h <= 2 * pad) return;
        ArrayList<Marker> points = new ArrayList<>();
        for (Marker venue : venues) if (venue.current()) points.add(venue);
        if (focus != null && focus.live("listing", focus.clock.current()) == null) {
            focus = null;
            zoom = 1;
        }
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
        if (select == null && lens != Focus.PAIR) {
            Marker anchor = lens == Focus.FRIEND && points.contains(peer) ? peer : self;
            centerX = east(anchor.lon, meridian);
            centerY = north(anchor.lat);
            scale = zoom * Math.min(w - 2 * pad, h - 2 * pad) / 220;
        }
        double pixelsPerMeter = scale * Math.cosh(centerY / RADIUS);
        double distance = Math.pow(10, Math.floor(Math.log10(w / 3 / pixelsPerMeter)));
        if (distance * 5 * pixelsPerMeter < w / 3) distance *= 5;
        else if (distance * 2 * pixelsPerMeter < w / 3) distance *= 2;
        float step = (float) (distance * pixelsPerMeter);
        brush.setColor(WHITE);
        brush.setAlpha(25);
        brush.setStrokeWidth(1);
        if (perspective) {
            brush.setShader(new LinearGradient(0, 0, 0, h, new int[]{INK, 0xff225247, 0xff102f28, INK},
                    new float[]{0, .13f, .32f, 1}, Shader.TileMode.CLAMP));
            brush.setAlpha(255);
            canvas.drawRect(0, 0, w, h, brush);
            brush.setShader(null);
            brush.setColor(0x55beffdf);
            float far = -.38f * h, near = 1.1f * h;
            float spacing = Math.max(host.dp(16), step);
            for (float dx = 0; dx <= w; dx += spacing) {
                for (int sign = -1; sign <= 1; sign += 2) {
                    float x = w / 2 + sign * dx;
                    canvas.drawLine(screenX(x, far, w, h), screenY(far, h),
                            screenX(x, near, w, h), screenY(near, h), brush);
                }
            }
            for (float y = h / 2 - (float)Math.floor((h / 2 - far) / spacing) * spacing; y <= near; y += spacing) {
                float sy = screenY(y, h);
                canvas.drawLine(0, sy, w, sy, brush);
            }
        } else {
            for (float x = w / 2 % step; x < w; x += step) canvas.drawLine(x, 0, x, h, brush);
            for (float y = h / 2 % step; y < h; y += step) canvas.drawLine(0, y, w, y, brush);
        }
        brush.setColor(WHITE);
        brush.setTypeface(Typeface.DEFAULT_BOLD);
        brush.setTextSize(host.dp(11));
        brush.setTextAlign(Paint.Align.LEFT);
        canvas.drawText("↑ Β", host.dp(10), host.dp(17), brush);
        brush.setStrokeWidth(host.dp(2));
        if (!perspective) {
            canvas.drawLine(host.dp(12), h - host.dp(10), host.dp(12) + step, h - host.dp(10), brush);
            String unit = distance >= 1000 ? Math.round(distance / 1000) + " χλμ." : Math.round(distance) + " μ.";
            canvas.drawText("≈ " + unit, host.dp(12), h - host.dp(17), brush);
        }
        if (select == null && isClickable()) {
            brush.setTextAlign(Paint.Align.RIGHT);
            canvas.drawText("Πάτησε για " + nextView(), w - host.dp(10), host.dp(17), brush);
        }
        brush.setTextAlign(Paint.Align.CENTER);
        for (Marker point : points) {
            float x = (float) (w / 2 + (east(point.lon, meridian) - centerX) * scale);
            float y = (float) (h / 2 - (north(point.lat) - centerY) * scale);
            point.x = screenX(x, y, w, h);
            point.y = screenY(y, h) - (perspective ? host.dp(18) : 0);
            if (point.page != null && point.page != focus) drawMarker(canvas, point);
        }
        if (select == null && self != null && self.current()) {
            boolean live = points.contains(peer) && peer.current();
            friends.draw(canvas, getWidth(), visible(self), live ? visible(peer) : null, live ? peer.text : "");
        }
        if (focus != null) for (Marker point : points) if (point.page == focus) drawMarker(canvas, point);
    }

    private PointF visible(Marker point) {
        return point.x >= 0 && point.x < getWidth() && point.y >= 0 && point.y < getHeight()
                ? new PointF(point.x, point.y) : null;
    }

    private void drawMarker(Canvas canvas, Marker point) {
        brush.setColor(point.page != null && point.page == focus ? WHITE : point.color);
        if (perspective) {
            canvas.drawLine(point.x, point.y, point.x, point.y + host.dp(18), brush);
            canvas.drawOval(point.x - host.dp(6), point.y + host.dp(16),
                    point.x + host.dp(6), point.y + host.dp(20), brush);
        }
        brush.setAlpha(55);
        canvas.drawCircle(point.x, point.y, host.dp(21), brush);
        brush.setAlpha(255);
        canvas.drawCircle(point.x, point.y, host.dp(14), brush);
        brush.setColor(INK);
        canvas.drawText(point.text, point.x, point.y - (brush.ascent() + brush.descent()) / 2, brush);
    }

    @Override public boolean onTouchEvent(MotionEvent event) {
        if (select == null) return super.onTouchEvent(event);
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
