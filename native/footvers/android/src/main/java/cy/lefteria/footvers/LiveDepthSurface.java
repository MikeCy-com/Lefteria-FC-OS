package cy.lefteria.footvers;

import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.FloatBuffer;
import java.nio.ShortBuffer;
import java.util.Arrays;

/** Short-lived triangles in the most recent depth grid. Never join separate frames. */
final class LiveDepthSurface {
    static final int SIDE = 80;
    private static final int LIMIT = SIDE * SIDE;
    private final float[] depth = new float[LIMIT];
    final FloatBuffer vertices = ByteBuffer.allocateDirect(LIMIT * 6 * 4)
            .order(ByteOrder.nativeOrder()).asFloatBuffer();
    final ShortBuffer indices = ByteBuffer.allocateDirect(LIMIT * 6 * 2)
            .order(ByteOrder.nativeOrder()).asShortBuffer();
    private int width, height;
    private long timestamp;

    LiveDepthSurface() { indices.limit(0); }

    void begin(int columns, int rows) {
        if (columns <= 0 || columns > SIDE || rows <= 0 || rows > SIDE) throw new IllegalArgumentException();
        Arrays.fill(depth, 0);
        indices.clear();
        vertices.clear();
        width = columns;
        height = rows;
        timestamp = 0;
    }

    void sample(int i, float metres, float x, float y, float z, int rgb) {
        depth[i] = metres;
        vertices.position(i * 6);
        vertices.put(x).put(y).put(z).put(((rgb >> 16) & 255) / 255f)
                .put(((rgb >> 8) & 255) / 255f).put((rgb & 255) / 255f);
    }

    void finish(long stamp, int step, LivePointMap.Plane raw, LivePointMap.Plane confidence) {
        for (int row = 1; row < height; row++) {
            for (int col = 1; col < width; col++) {
                int d = row * width + col, c = d - 1, b = d - width, a = b - 1;
                // Require a complete measured quad. No triangles across holes or sharp depth steps.
                if (depth[a] == 0 || depth[b] == 0 || depth[c] == 0 || depth[d] == 0) continue;
                if (step > 1 && !supported(a, (col-1)*step, (row-1)*step, step, raw, confidence)) continue;
                triangle(a, b, c);
                triangle(c, b, d);
            }
        }
        vertices.rewind();
        indices.flip();
        timestamp = stamp;
    }

    // A downsampled grid can otherwise span a hole or an object between its four corners.
    private boolean supported(int a, int x, int y, int step, LivePointMap.Plane raw, LivePointMap.Plane confidence) {
        float tl = depth[a], tr = depth[a+1], bl = depth[a+width], br = depth[a+width+1];
        for (int dy = 0; dy <= step; dy++) {
            for (int dx = 0; dx <= step; dx++) {
                if (confidence.at(x+dx, y+dy) < 128) return false;
                float z = raw.millimetres(x+dx, y+dy) * .001f;
                float u = (float) dx / step, v = (float) dy / step;
                float expected = dx + dy <= step
                        ? tl + u*(tr-tl) + v*(bl-tl)
                        : br + (1-u)*(bl-br) + (1-v)*(tr-br);
                if (Math.abs(z - expected) > Math.min(.05f, expected * .025f)) return false;
            }
        }
        return true;
    }

    private void triangle(int a, int b, int c) {
        float near = Math.min(depth[a], Math.min(depth[b], depth[c]));
        float far = Math.max(depth[a], Math.max(depth[b], depth[c]));
        if (far - near > .03f + near * .04f) return;
        float limit = Math.min(.35f, .05f + near * .07f);
        if (shortEdge(a, b, limit) && shortEdge(b, c, limit) && shortEdge(c, a, limit))
            indices.put((short) a).put((short) b).put((short) c);
    }

    private boolean shortEdge(int a, int b, float limit) {
        int i = a * 6, j = b * 6;
        float x = vertices.get(i) - vertices.get(j);
        float y = vertices.get(i+1) - vertices.get(j+1);
        float z = vertices.get(i+2) - vertices.get(j+2);
        return x*x + y*y + z*z <= limit*limit;
    }

    boolean visible(long stamp) {
        return timestamp > 0 && stamp >= timestamp && stamp - timestamp < 400_000_000L && indices.hasRemaining();
    }

    void clear() {
        timestamp = 0;
        indices.limit(0);
        Arrays.fill(depth, 0);
        vertices.clear();
        while (vertices.hasRemaining()) vertices.put(0);
        vertices.rewind();
    }
}
