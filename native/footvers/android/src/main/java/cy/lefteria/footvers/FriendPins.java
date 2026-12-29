package cy.lefteria.footvers;

import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.PointF;
import android.graphics.Typeface;

/** Common private overlay for the rendered district and schematic fallback. */
final class FriendPins {
    private final Paint brush = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final float scale;

    FriendPins(float density) {
        scale = density;
        brush.setTypeface(Typeface.DEFAULT_BOLD);
        brush.setTextAlign(Paint.Align.CENTER);
    }

    void draw(Canvas canvas, int width, PointF self, PointF friend, String initials) {
        if (width < 90 * scale) return;
        float ownX = self == null ? 0 : clamp(self.x, width);
        float friendX = friend == null ? 0 : clamp(friend.x, width);
        if (self != null && friend != null && Math.abs(labelY(self.y) - labelY(friend.y)) < 45 * scale) {
            FriendMapPolicy.Labels labels = FriendMapPolicy.labels(self.x, friend.x, width, scale);
            ownX = labels.self();
            friendX = labels.friend();
        }
        if (self != null) drawOne(canvas, self, ownX, "Ε", true);
        if (friend != null) drawOne(canvas, friend, friendX, initials, false);
    }

    private float clamp(float x, float width) {
        return Math.max(22 * scale, Math.min(width - 22 * scale, x));
    }

    private float labelY(float y) { return y < 60 * scale ? y + 35 * scale : y - 35 * scale; }

    private void drawOne(Canvas canvas, PointF anchor, float x, String text, boolean self) {
        int color = self ? 0xff81e5dc : CommunityActivity.GOLD;
        float y = labelY(anchor.y);
        float r = 18 * scale;
        brush.setColor(0xe509131a);
        brush.setStrokeWidth(5 * scale);
        canvas.drawLine(anchor.x, anchor.y, x, y, brush);
        canvas.drawCircle(anchor.x, anchor.y, 6 * scale, brush);
        brush.setColor(color);
        brush.setStrokeWidth(2 * scale);
        canvas.drawLine(anchor.x, anchor.y, x, y, brush);
        canvas.drawCircle(anchor.x, anchor.y, 4 * scale, brush);
        brush.setColor(0xf509131a);
        float rim = r + 2 * scale;
        if (self) canvas.drawCircle(x, y, rim, brush);
        else canvas.drawRoundRect(x-rim, y-rim, x+rim, y+rim, 10*scale, 10*scale, brush);
        brush.setColor(color);
        if (self) canvas.drawCircle(x, y, r, brush);
        else canvas.drawRoundRect(x-r, y-r, x+r, y+r, 8*scale, 8*scale, brush);
        brush.setColor(CommunityActivity.INK);
        brush.setTextSize((self ? 16 : 13) * scale);
        canvas.drawText(text, x, y - (brush.ascent() + brush.descent()) / 2, brush);
    }
}
