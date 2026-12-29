package cy.lefteria.footvers;

import java.nio.ByteBuffer;
import java.nio.FloatBuffer;
import java.util.Arrays;

/** Bounded, anchor-relative 5 cm voxels. All camera buffers are borrowed for one update only. */
final class LivePointMap {
    static final int CAPACITY = 16_384;
    private static final int FALLBACK = 0xf6bb38;
    private final float[] vertices = new float[CAPACITY * 6];
    private final long[] keys = new long[CAPACITY];
    private final int[] heads = new int[CAPACITY], next = new int[CAPACITY];
    private final byte[] samples = new byte[CAPACITY];
    private int size, cursor;

    LivePointMap() { Arrays.fill(heads, -1); }

    int size() { return size; }

    void clear() {
        if (size > 0) {
            Arrays.fill(heads, -1);
            Arrays.fill(vertices, 0, size * 6, 0);
            Arrays.fill(keys, 0, size, 0);
            Arrays.fill(samples, 0, size, (byte) 0);
            size = cursor = 0;
        }
    }

    void write(FloatBuffer buffer) {
        buffer.clear();
        buffer.put(vertices, 0, size * 6);
        buffer.flip();
    }

    float[] snapshot(int limit) {
        int n = Math.min(size, limit);
        float[] result = new float[n * 6];
        for (int i = 0; i < n; i++)
            System.arraycopy(vertices, (i * size / n) * 6, result, i * 6, 6);
        return result;
    }

    // Row and pixel strides differ across devices, including interleaved U/V.
    record Plane(ByteBuffer bytes, int row, int pixel) {
        int at(int x, int y) { return bytes.get(bytes.position() + y * row + x * pixel) & 255; }
        int millimetres(int x, int y) {
            int p = bytes.position() + y * row + x * pixel;
            return (bytes.get(p) & 255) | ((bytes.get(p + 1) & 255) << 8);
        }
    }

    record Color(Plane y, Plane u, Plane v) {
        private static int channel(int x) { return Math.max(0, Math.min(255, (x + 128) >> 8)); }
        int rgb(int x, int row) {
            int light = 298 * (y.at(x, row) - 16);
            int blue = u.at(x / 2, row / 2) - 128, red = v.at(x / 2, row / 2) - 128;
            return (channel(light + 409 * red) << 16) |
                    (channel(light - 100 * blue - 208 * red) << 8) | channel(light + 516 * blue);
        }
    }

    record Lens(float fx, float fy, float cx, float cy, int width, int height) {
        boolean inside(float u, float v) {
            return fx > 0 && fy > 0 && u >= 0 && v >= 0 && u < width && v < height;
        }
    }

    // Depth is distance along the optical axis. CPU pixels point down, AR camera Y points up.
    boolean depth(float u, float v, int mm, int confidence, Lens lens, Color color, float[] localFromCamera) {
        return depth(u, v, mm, confidence, lens, color, localFromCamera, null, 0);
    }

    boolean depth(float u, float v, int mm, int confidence, Lens lens, Color color,
                  float[] localFromCamera, LiveDepthSurface patch, int index) {
        if (confidence < 128 || mm < 250 || mm > 20_000 || !lens.inside(u, v)) return false;
        float z = mm * .001f;
        return add((u - lens.cx) * z / lens.fx, (lens.cy - v) * z / lens.fy, -z,
                localFromCamera, color == null ? FALLBACK : color.rgb((int) u, (int) v), patch, index);
    }

    // Input feature coordinates are in AR world space. Only retain points visible from this camera.
    boolean feature(float x, float y, float z, float confidence, Lens lens, Color color,
                    float[] cameraFromWorld, float[] localFromWorld) {
        if (!(confidence >= .4f && confidence <= 1)) return false;
        float forward = -transform(cameraFromWorld, 2, x, y, z);
        if (!(forward >= .25f && forward <= 30)) return false;
        float u = lens.cx + lens.fx * transform(cameraFromWorld, 0, x, y, z) / forward;
        float v = lens.cy - lens.fy * transform(cameraFromWorld, 1, x, y, z) / forward;
        if (!lens.inside(u, v)) return false;
        return add(x, y, z, localFromWorld, color == null ? FALLBACK : color.rgb((int) u, (int) v), null, 0);
    }

    private static float transform(float[] m, int i, float x, float y, float z) {
        return m[i] * x + m[i+4] * y + m[i+8] * z + m[i+12];
    }

    private static long cell(float m) { return (long) Math.floor(m * 20) & 0xffffL; }
    private static int bucket(long key) {
        return (int) ((key * 0x9E3779B97F4A7C15L) >>> 50);
    }

    // Primitive bucket chains keep the GL thread allocation-free per point.
    private boolean add(float a, float b, float c, float[] m, int rgb, LiveDepthSurface patch, int gridIndex) {
        float x = transform(m, 0, a, b, c), y = transform(m, 1, a, b, c), z = transform(m, 2, a, b, c);
        if (!(Math.abs(x) < 1024 && Math.abs(y) < 1024 && Math.abs(z) < 1024)) return false;
        if (patch != null) patch.sample(gridIndex, -c, x, y, z, rgb);
        long key = cell(x) << 32 | cell(y) << 16 | cell(z);
        int h = bucket(key);
        int index = heads[h];
        while (index >= 0 && keys[index] != key) index = next[index];
        if (index < 0) {
            index = cursor;
            cursor = (cursor + 1) % CAPACITY;
            if (size < CAPACITY) size++;
            else {
                int old = bucket(keys[index]);
                int previous = heads[old];
                if (previous == index) heads[old] = next[index];
                else {
                    while (next[previous] != index) previous = next[previous];
                    next[previous] = next[index];
                }
            }
            next[index] = heads[h];
            heads[h] = index;
            keys[index] = key;
            samples[index] = 0;
        }
        // Equal weights initially, then a short moving average for changing colours.
        if (samples[index] < 8) samples[index]++;
        float weight = 1f / samples[index];
        int p = index * 6;
        blend(p, x, weight); blend(p + 1, y, weight); blend(p + 2, z, weight);
        blend(p + 3, ((rgb >> 16) & 255) / 255f, weight);
        blend(p + 4, ((rgb >> 8) & 255) / 255f, weight);
        blend(p + 5, (rgb & 255) / 255f, weight);
        return true;
    }

    private void blend(int i, float value, float weight) {
        vertices[i] = weight == 1 ? value : vertices[i] + weight * (value - vertices[i]);
    }
}
