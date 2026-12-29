package cy.lefteria.footvers;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PointF;
import android.graphics.RadialGradient;
import android.graphics.Shader;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;

/** Local artwork in metres. Only the camera moves. No geographic data enters the scene. */
final class Stadium extends View {
    private static final String[] VIEWS = {"Στάδιο", "Γήπεδο", "Πόλη"};
    private static final int LIGHT = 0xffdcffeb, LIME = 0xff70ff28, GOLD = 0xfff6bb38;
    private static final int[] SIGNS = {-1, 1};
    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();
    private final int slop;
    private int preset;
    private double angle = -.45, startAngle, sin, cos, incline, horizontal, scale;
    private float startX, startY, cx, cy;
    private boolean rotating;

    Stadium(Context context) {
        super(context);
        slop = ViewConfiguration.get(context).getScaledTouchSlop();
        setSaveEnabled(false);
        setClickable(true);
        setContentDescription("Εικονικό γήπεδο. Σύρε οριζόντια για περιστροφή ή πάτησε για αλλαγή οπτικής.");
    }

    String viewName() { return VIEWS[preset]; }
    void elevate() { preset = (preset + 1) % VIEWS.length; invalidate(); }
    void turn(int direction) { angle += direction * Math.PI / 6; invalidate(); }

    @Override public boolean onTouchEvent(MotionEvent event) {
        float dx = event.getX() - startX;
        switch (event.getActionMasked()) {
            case MotionEvent.ACTION_DOWN -> {
                startX = event.getX(); startY = event.getY();
                startAngle = angle; rotating = false;
            }
            case MotionEvent.ACTION_MOVE -> {
                if (!rotating && Math.abs(dx) > slop && Math.abs(dx) > Math.abs(event.getY() - startY)) {
                    rotating = true;
                    getParent().requestDisallowInterceptTouchEvent(true);
                }
                if (rotating && ValueAnimator.areAnimatorsEnabled()) {
                    angle = startAngle + dx * Math.PI / Math.max(1, getWidth());
                    invalidate();
                }
            }
            case MotionEvent.ACTION_UP -> {
                if (rotating && !ValueAnimator.areAnimatorsEnabled()) turn(dx < 0 ? -1 : 1);
                if (!rotating && Math.hypot(dx, event.getY() - startY) < slop) performClick();
            }
        }
        return true;
    }

    @Override protected void onDraw(Canvas canvas) {
        float w = getWidth(), h = getHeight();
        if (w == 0 || h == 0) return;
        sin = Math.sin(angle); cos = Math.cos(angle);
        incline = preset == 1 ? .46 : preset == 2 ? .63 : .73;
        horizontal = Math.sqrt(1 - incline * incline);
        cx = w / 2; cy = h * (preset == 1 ? .62f : .52f);
        scale = preset == 1 ? Math.min(w / 141, h / 106)
                : preset == 2 ? Math.min(w / 302, h / 187) : Math.min(w / 209, h / 175);
        brush.setShader(new LinearGradient(0, 0, 0, h, new int[]{0xff060b17, 0xff16514c, 0xff08171b, 0xff030608},
                new float[]{0, .28f, .52f, 1}, Shader.TileMode.CLAMP));
        canvas.drawRect(0, 0, w, h, brush);
        brush.setShader(null);
        for (int i = 0; i < 80; i++) {
            brush.setColor(0x75ffffff);
            canvas.drawCircle((i * 43 % 101) * w / 101, (i * 37 % 83) * h / 316, .6f + i % 3 * .3f, brush);
        }
        city(canvas, false);
        PointF[] base = rim(1, 0), roof = rim(1, 16);
        polygon(canvas, 0xff0a2421, base);
        for (int side = 0; side < 8; side++) {
            int next = (side + 1) % 8;
            polygon(canvas, side % 2 == 0 ? 0xff162330 : 0xff253847,
                    base[side], base[next], roof[next], roof[side]);
            line(canvas, GOLD, .65, base[side], base[next]);
            for (int i = 0; i < 12; i++) {
                PointF p = mix(base[side], base[next], i / 12f);
                PointF q = mix(roof[side], roof[next], i / 12f);
                line(canvas, 0xff49626c, .6, p, q);
            }
        }
        field(canvas);
        stands(canvas);
        for (int x : SIGNS) for (int y : SIGNS) {
            PointF light = point(x * 66, y * 42, 34);
            line(canvas, 0xff8eafa6, 1.1, point(x * 66, y * 42, 15), light);
            float size = (float) scale;
            brush.setShader(new RadialGradient(light.x, light.y, 23 * size, 0xc3defff8, 0x00afffea, Shader.TileMode.CLAMP));
            canvas.drawCircle(light.x, light.y, 23 * size, brush);
            brush.setShader(null);
            brush.setColor(LIGHT);
            for (int j = -4; j <= 4; j++) canvas.drawCircle(light.x + j * size, light.y, .86f * size, brush);
        }
        if (preset == 2) city(canvas, true);
    }

    // Camera yaw and pitch around the centre spot. The focal length is 300 m.
    private PointF point(double x, double y, double z) {
        double near = x * sin - y * cos;
        double k = scale * 300 / (300 - near * horizontal - z * incline);
        return new PointF(cx + (float)((x * cos + y * sin) * k), cy + (float)((near * incline - z * horizontal) * k));
    }

    private PointF mix(PointF a, PointF b, float t) {
        return new PointF(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
    }

    private void polygon(Canvas c, int color, PointF... points) {
        path.rewind();
        path.moveTo(points[0].x, points[0].y);
        for (int i = 1; i < points.length; i++) path.lineTo(points[i].x, points[i].y);
        path.close(); brush.setColor(color); c.drawPath(path, brush);
    }

    private void line(Canvas c, int color, double width, PointF start, PointF end) {
        brush.setColor(color);
        brush.setStrokeWidth(Math.max(1, (float)(width * scale)));
        c.drawLine(start.x, start.y, end.x, end.y, brush);
    }

    private PointF[] rim(double level, double height) {
        double x = 58 + 20 * level, y = 40 + 18 * level, cut = 7 + 7 * level;
        return new PointF[]{point(-x + cut, y, height), point(x - cut, y, height),
                point(x, y - cut, height), point(x, -y + cut, height),
                point(x - cut, -y, height), point(-x + cut, -y, height),
                point(-x, -y + cut, height), point(-x, y - cut, height)};
    }

    private void stands(Canvas c) {
        PointF[] bottom = rim(0, 0);
        for (int tier = 1; tier <= 10; tier++) {
            PointF[] top = rim(tier * .1, tier * 1.6);
            for (int side = 0; side < 8; side++) {
                int next = (side + 1) % 8;
                polygon(c, tier % 2 == 0 ? 0xff233542 : 0xff14212c,
                        bottom[side], bottom[next], top[next], top[side]);
                if (tier == 1 || tier == 5 || tier == 10) {
                    line(c, tier == 5 ? GOLD : LIME, 1, top[side], top[next]);
                } else {
                    int count = side % 2 == 0 ? 48 : 9;
                    for (int i = 1; i < count; i++) {
                        PointF seat = mix(top[side], top[next], (float)i / count);
                        brush.setColor((i * 7 + tier * 3 + side) % 11 < 3 ? GOLD : 0xff82a2a3);
                        c.drawCircle(seat.x, seat.y, (float)(scale * .48), brush);
                    }
                }
            }
            bottom = top;
        }
    }

    private void field(Canvas c) {
        for (int i = 0; i < 14; i++) {
            double x = -52.5 + i * 7.5;
            polygon(c, i % 2 == 0 ? 0xff17834f : 0xff209858, point(x, -34, 0), point(x, 34, 0),
                    point(x + 7.5, 34, 0), point(x + 7.5, -34, 0));
        }
        line(c, LIGHT, .55, point(0, -34, 0), point(0, 34, 0));
        for (int sign : SIGNS) {
            double end = sign * 52.5;
            line(c, LIGHT, .65, point(end, -34, 0), point(end, 34, 0));
            line(c, LIGHT, .65, point(-52.5, sign * 34, 0), point(52.5, sign * 34, 0));
            for (int box = 0; box < 2; box++) {
                double x = sign * (box == 0 ? 36 : 47), span = box == 0 ? 20.16 : 9.16;
                line(c, LIGHT, .5, point(x, -span, 0), point(x, span, 0));
                for (int side : SIGNS) line(c, LIGHT, .5, point(end, side * span, 0), point(x, side * span, 0));
            }
            line(c, LIGHT, .85, point(end, -3.66, 2.44), point(end, 3.66, 2.44));
            for (int side : SIGNS) line(c, LIGHT, .7, point(end, side * 3.66, 0), point(end, side * 3.66, 2.44));
        }
        PointF previous = point(9.15, 0, 0);
        for (int i = 1; i <= 36; i++) {
            double a = i * Math.PI / 18;
            PointF next = point(9.15 * Math.cos(a), 9.15 * Math.sin(a), 0);
            line(c, LIGHT, .6, previous, next); previous = next;
        }
    }

    private void city(Canvas c, boolean front) {
        for (int i = 0; i < 48; i++) {
            double a = i * Math.PI / 24;
            double x = Math.cos(a) * 145, y = Math.sin(a) * 123;
            if ((x * sin - y * cos > 0) != front) continue;
            int height = 14 + i * 37 % 41;
            PointF left = point(x - 6, y, 0), right = point(x + 6, y, 0);
            PointF upper = point(x - 6, y, height), far = point(x + 6, y, height);
            polygon(c, 0xff172d37, left, right, far, upper);
            for (int j = 3; j < height; j += 5) {
                line(c, (i + j) % 4 == 0 ? 0xffdbad53 : 0xff35606a, 1,
                        point(x - 5, y, j), point(x + 5, y, j));
            }
            double side = cos >= 0 ? -10 : 10, edge = sin >= 0 ? 6 : -6;
            polygon(c, 0xff0d1e29, point(x + edge, y, 0), point(x + edge, y + side, 0),
                    point(x + edge, y + side, height), point(x + edge, y, height));
        }
    }
}
