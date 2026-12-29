package cy.lefteria.footvers;

import android.graphics.Canvas;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.text.Layout;
import android.text.StaticLayout;
import android.text.TextPaint;
import android.text.TextUtils;

/** A camera-facing digital sign. No playback, animated content or paid-view observation. */
final class VenueBoard {
    private static final int GOLD = 0xfff9bd43, FRAME = 0xff13191e;
    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint text = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final TextPaint copy = new TextPaint(Paint.ANTI_ALIAS_FLAG);
    private final float scale;
    private final String sponsor, message;
    private StaticLayout lines;
    private LinearGradient surface;
    private String title;
    private int measured;

    VenueBoard(float density, String sponsor, String message) {
        this.scale = density;
        this.sponsor = sponsor.replace('\n', ' ').replace('\r', ' ').trim();
        this.message = message.replace('\n', ' ').replace('\r', ' ').trim();
        text.setTypeface(Typeface.DEFAULT_BOLD);
        copy.setColor(0xffe6eef5);
        copy.setTextSize(12.5f * density);
    }

    private void measure(int width, float height) {
        if (width == measured) return;
        measured = width;
        surface = new LinearGradient(0, 0, width * .8f, height,
                new int[]{0xff253b46, 0xff112332, 0xff0a131a}, null, Shader.TileMode.CLAMP);
        text.setTextSize(16 * scale);
        title = TextUtils.ellipsize(sponsor, text, width - 18 * scale, TextUtils.TruncateAt.END).toString();
        int column = Math.max(1, (int) (width - 18 * scale));
        lines = StaticLayout.Builder.obtain(message, 0, message.length(), copy, column)
                .setAlignment(Layout.Alignment.ALIGN_NORMAL).setIncludePad(false)
                .setMaxLines(2).setEllipsize(TextUtils.TruncateAt.END).build();
    }

    void draw(Canvas canvas, BoardLayout.Box box, float x, float y, boolean pressed) {
        float w = box.right() - box.left(), h = box.bottom() - box.top(), s = scale;
        measure((int) w, h);
        float attach = Math.max(box.left() + 14 * s, Math.min(box.right() - 14 * s, x));
        float edge = y > box.centerY() ? box.bottom() : box.top();
        brush.setColor(0x7004070a);
        canvas.drawOval(x - 9 * s, y - 3 * s, x + 9 * s, y + 3 * s, brush);
        brush.setStrokeWidth(5 * s);
        brush.setColor(FRAME);
        canvas.drawLine(attach, edge, x, y, brush);
        brush.setStrokeWidth(1.5f * s);
        brush.setColor(0xffafbbc0);
        canvas.drawLine(attach - s, edge, x - s, y, brush);
        brush.setColor(GOLD);
        canvas.drawCircle(x, y, 3 * s, brush);
        canvas.save();
        canvas.translate(box.left(), box.top());
        brush.setColor(0x80000000);
        canvas.drawRoundRect(2 * s, 3 * s, w + 2 * s, h + 4 * s, 6 * s, 6 * s, brush);
        brush.setColor(pressed ? 0xffffffff : GOLD);
        canvas.drawRoundRect(0, 0, w, h, 5 * s, 5 * s, brush);
        brush.setShader(surface);
        canvas.drawRoundRect(1.5f * s, 1.5f * s, w - 1.5f * s, h - 1.5f * s, 4 * s, 4 * s, brush);
        brush.setShader(null);
        // Lit edge, disclosure and navigation affordance remain distinct from sponsor text.
        brush.setColor(0x24469aba);
        for (float dy = 4 * s; dy < h - 3 * s; dy += 4 * s)
            canvas.drawRect(3 * s, dy, w - 3 * s, dy + .55f * s, brush);
        brush.setColor(GOLD);
        canvas.drawRoundRect(8 * s, 7 * s, 14 * s, 17 * s, s, s, brush);
        text.setColor(GOLD);
        text.setTextSize(10 * s);
        canvas.drawText("ΔΙΑΦΗΜΙΣΗ", 18 * s, 16 * s, text);
        brush.setStrokeWidth(2 * s);
        float tip = w - 10 * s;
        canvas.drawLine(tip - 5 * s, 7 * s, tip, 12 * s, brush);
        canvas.drawLine(tip, 12 * s, tip - 5 * s, 17 * s, brush);
        text.setColor(0xffffffff);
        text.setTextSize(16 * s);
        canvas.drawText(title, 9 * s, 36 * s, text);
        canvas.translate(9 * s, 41 * s);
        canvas.clipRect(0, 0, lines.getWidth(), h - 46 * s);
        lines.draw(canvas);
        canvas.restore();
    }
}
