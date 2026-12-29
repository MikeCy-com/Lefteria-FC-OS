package cy.lefteria.footvers;

import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

/** Local projection and hit policy only. The map never records delivery events. */
final class BoardLayout {
    record Offer(UUID page, int pageRevision, UUID listing, int listingRevision, UUID ad,
                 int adRevision, UUID delivery, String copy, long until) {
        private static boolean present(UUID id) {
            return id != null && (id.getLeastSignificantBits() != 0 || id.getMostSignificantBits() != 0);
        }

        boolean current(long now) {
            return now < until && present(page) && present(listing) && present(ad) && !listing.equals(ad)
                    && present(delivery) && pageRevision > 0 && listingRevision > 0 && adRevision > 0
                    && copy != null && !copy.trim().isEmpty();
        }

        boolean matches(Offer current, long now) { return current(now) && equals(current); }
    }

    /** Step within this exact delivery snapshot. An obsolete selection cannot select a replacement. */
    static int step(List<Offer> offers, Offer selected, int direction, long now) {
        if (offers.isEmpty() || (direction != 1 && direction != -1)) return -1;
        int from = selected == null ? (direction > 0 ? -1 : 0) : offers.indexOf(selected);
        if (selected != null && (from < 0 || !selected.current(now))) return -1;
        for (int i = 1; i <= offers.size(); i++) {
            int candidate = Math.floorMod(from + i * direction, offers.size());
            Offer offer = offers.get(candidate);
            if (offer != null && offer.current(now)) return candidate;
        }
        return -1;
    }

    record Box(float left, float top, float right, float bottom) {
        boolean covers(float x, float y) {
            return x >= left && x <= right && y >= top && y <= bottom;
        }
        boolean overlaps(Box b) {
            return left < b.right && right > b.left && top < b.bottom && bottom > b.top;
        }
        float centerX() { return (left + right) * .5f; }
        float centerY() { return (top + bottom) * .5f; }
    }

    private final ArrayList<Box> reserved = new ArrayList<>();
    private int width, height;
    private float scale;

    void start(int w, int h, float density) {
        width = w; height = h; scale = density;
        reserved.clear();
        // Keep the orientation indicator and its margin clear.
        reserved.add(new Box(w - 50 * scale, 0, w, 50 * scale));
    }

    /** Reserve both the label and its pointer. Hidden venues stay selectable from the list. */
    Box place(float x, float y, float w, float h, boolean board) {
        if (!(x >= 0 && x < width && y >= 0 && y < height)) return null;
        float gap = 5 * scale;
        if (w + 2 * gap > width || h < 48 * scale || w < 48 * scale) return null;
        for (int direction = -1; direction <= 1; direction += 2) {
            float cy = y + direction * (h * .5f + (board ? 19 : 6) * scale);
            if (cy < gap + h * .5f || cy + h * .5f + gap > height) continue;
            float left = Math.max(gap, Math.min(width - gap - w, x - w * .5f));
            Box space = new Box(Math.min(left, x) - gap, Math.min(cy - h * .5f, y) - gap,
                    Math.max(left + w, x) + gap, Math.max(cy + h * .5f, y) + gap);
            boolean occupied = false;
            for (Box other : reserved) if (space.overlaps(other)) { occupied = true; break; }
            if (occupied) continue;
            reserved.add(space);
            return new Box(left, cy - h * .5f, left + w, cy + h * .5f);
        }
        return null;
    }
}
