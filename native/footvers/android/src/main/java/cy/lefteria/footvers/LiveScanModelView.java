package cy.lefteria.footvers;

import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.text.TextPaint;
import android.view.MotionEvent;
import android.view.View;

import static android.os.SystemClock.elapsedRealtimeNanos;

/** Independent orbit camera on the measured AR points. No scene capture or export. */
final class LiveScanModelView extends View {
    private final LiveScanAccess access;
    private final Paint point = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint label = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final float density;
    private float[] data;
    private float cx, cy, cz, radius;
    private float yaw, tilt, lastX, lastY;

    LiveScanModelView(CommunityActivity page, LiveScanAccess access) {
        super(page);
        this.access = access;
        density = getResources().getDisplayMetrics().density;
        setBackgroundColor(0xff11191d);
        setSaveEnabled(false);
        setClickable(true);
        setContentDescription("Τοπικό μοντέλο 3D. Σύρε για περιστροφή ή χρησιμοποίησε τα κουμπιά.");
        label.setTextSize(13 * getResources().getDisplayMetrics().scaledDensity);
        label.setColor(CommunityActivity.GOLD);
        reset();
    }

    void reset() { yaw = -.38f; tilt = .24f; invalidate(); }
    void turn(int direction) { yaw += direction * .35f; invalidate(); }

    void display(float[] sample) {
        if (sample == data) return;
        data = sample;
        cx = cy = cz = radius = 0;
        if (sample != null) {
            float x0 = sample[0], y0 = sample[1], z0 = sample[2], x1 = x0, y1 = y0, z1 = z0;
            for (int i = 6; i < sample.length; i += 6) {
                x0 = Math.min(x0, sample[i]); x1 = Math.max(x1, sample[i]);
                y0 = Math.min(y0, sample[i+1]); y1 = Math.max(y1, sample[i+1]);
                z0 = Math.min(z0, sample[i+2]); z1 = Math.max(z1, sample[i+2]);
            }
            cx = (x0 + x1) / 2;
            cy = (y0 + y1) / 2;
            cz = (z0 + z1) / 2;
            radius = Math.max(.02f, (float) Math.hypot(Math.hypot(x1-x0, y1-y0), z1-z0) / 2);
        }
        invalidate();
    }

    @Override protected void onDraw(Canvas canvas) {
        int w = getWidth(), h = getHeight();
        canvas.drawText("3D", 10 * density, 19 * density, label);
        if (data == null || !access.showing(data, elapsedRealtimeNanos())) return;
        float c = (float) Math.cos(yaw), s = (float) Math.sin(yaw);
        float a = (float) Math.cos(tilt), b = (float) Math.sin(tilt);
        float fit = .46f * Math.min(w, h) / radius;
        // A fixed screen-space camera distance relative to the measured bounding sphere.
        for (int i = 0; i < data.length; i += 6) {
            float x = data[i] - cx, y = data[i+1] - cy, z = data[i+2] - cz;
            float across = c*x + s*z, depth = c*z - s*x;
            float vertical = a*y - b*depth, toward = a*depth + b*y;
            float perspective = 1 / (1 - .24f * toward / radius);
            float light = .81f + .17f * toward / radius;
            point.setColor(Color.rgb(.12f + light * .86f * data[i+3],
                    .12f + light * .86f * data[i+4], .12f + light * .86f * data[i+5]));
            canvas.drawCircle(w/2f + across * fit * perspective, h/2f - vertical * fit * perspective,
                    density * 1.18f * perspective, point);
        }
    }

    @Override public boolean onTouchEvent(MotionEvent event) {
        float x = event.getX(), y = event.getY();
        switch (event.getActionMasked()) {
            case MotionEvent.ACTION_DOWN -> getParent().requestDisallowInterceptTouchEvent(true);
            case MotionEvent.ACTION_MOVE -> {
                yaw += (x - lastX) / (75 * density);
                tilt = Math.max(-1.5f, Math.min(1.5f, tilt + (y - lastY) / (75 * density)));
                invalidate();
            }
            case MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> getParent().requestDisallowInterceptTouchEvent(false);
        }
        lastX = x;
        lastY = y;
        return true;
    }
}
