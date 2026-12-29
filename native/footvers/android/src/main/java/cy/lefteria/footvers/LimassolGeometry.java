package cy.lefteria.footvers;

import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;

/** Local east, north, up in metres. Only the attributed, public Tsirion cutout is accepted. */
final class LimassolGeometry {
    static final double LAT = 34.7013, LON = 33.023, NORTH = 110940, EAST = 91620, BOUND = 700;
    static final int STRIDE = 16;
    static final int UV_STRIDE = 4;
    static double east(double longitude) { return (longitude - LON) * EAST; }
    static double north(double latitude) { return (latitude - LAT) * NORTH; }
    static boolean contains(double latitude, double longitude) {
        return Math.abs(east(longitude)) <= BOUND && Math.abs(north(latitude)) <= BOUND;
    }

    private static void fill(InputStream stream, ByteBuffer out) throws IOException {
        byte[] source = new byte[Math.min(out.remaining(), 32768)];
        while (out.hasRemaining()) {
            int read = stream.read(source, 0, Math.min(source.length, out.remaining()));
            if (read <= 0) throw new EOFException();
            out.put(source, 0, read);
        }
        out.flip();
    }

    static ByteBuffer read(InputStream stream) throws IOException {
        ByteBuffer header = ByteBuffer.allocate(48).order(ByteOrder.LITTLE_ENDIAN);
        fill(stream, header);
        if (header.get() != 'F' || header.get() != 'V' || header.get() != 'W' || header.get() != '1')
            throw new IOException();
        int count = header.getInt();
        if (count < 3 || count > 600000 || count % 3 != 0
                || header.getDouble() != LAT || header.getDouble() != LON || header.getDouble() != NORTH
                || header.getDouble() != EAST || header.getDouble() != BOUND) throw new IOException();
        ByteBuffer mesh = ByteBuffer.allocateDirect(count * STRIDE).order(ByteOrder.LITTLE_ENDIAN);
        fill(stream, mesh);
        if (stream.read() != -1) throw new IOException();
        for (int i = 0; i < mesh.limit(); i += STRIDE) {
            float x = mesh.getFloat(i), y = mesh.getFloat(i + 4), z = mesh.getFloat(i + 8);
            if (!(Math.abs(x) <= BOUND + 1 && Math.abs(y) <= BOUND + 1 && z >= -2 && z <= 160)
                    || (mesh.get(i + 15) & 255) != 255) throw new IOException();
        }
        return mesh;
    }

    static ByteBuffer coordinates(InputStream stream, int vertices) throws IOException {
        ByteBuffer header = ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN);
        fill(stream, header);
        if (header.get() != 'F' || header.get() != 'V' || header.get() != 'U' || header.get() != '1'
                || vertices < 3 || vertices > 600000 || vertices % 3 != 0 || header.getInt() != vertices)
            throw new IOException();
        ByteBuffer uv = ByteBuffer.allocateDirect(vertices * UV_STRIDE).order(ByteOrder.LITTLE_ENDIAN);
        fill(stream, uv);
        if (stream.read() != -1) throw new IOException();
        return uv;
    }

    // Include headroom for the transient decode and a full GPU mip chain.
    static int atlasSize(int maximum, boolean lowRam, long heap, long available) {
        long mib = 1024L * 1024;
        if (maximum >= 4096 && !lowRam && heap >= 96 * mib && available >= 360 * mib) return 4096;
        if (maximum >= 2048 && heap >= 32 * mib && available >= 96 * mib) return 2048;
        return 0;
    }

    /** One projection for the GPU scene, native pins and touch picking. */
    static final class Camera {
        private static final double SOUTH_EAST = Math.toRadians(35);
        double x = -11, y = -39, span = 335, angle = SOUTH_EAST;
        boolean flat;
        boolean touchline;
        private double pitch() { return touchline ? Math.asin(10. / 68.) : Math.toRadians(42); }

        void pitchView() {
            flat = false;
            touchline = true;
            angle = -Math.atan2(45., 50.);
            center(-7, -25, 50);
        }

        private double distance() { return span * 1.36; }

        void center(double east, double north, double metres) {
            if (!Double.isFinite(east) || !Double.isFinite(north) || !Double.isFinite(metres)) return;
            x = Math.max(-BOUND, Math.min(BOUND, east));
            y = Math.max(-BOUND, Math.min(BOUND, north));
            span = Math.max(touchline ? 50 : 75, Math.min(1360, metres));
        }

        void reset() { reset(1, 1); }

        void reset(int width, int height) {
            touchline = false;
            angle = flat ? 0 : SOUTH_EAST;
            center(-11, -39, Math.max(335, Math.min(640, 230.0 * width / Math.max(1, height))));
        }

        float[] matrix(int width, int height) {
            double right = Math.cos(angle), up = Math.sin(angle);
            double c = flat ? 1 : Math.sin(pitch()), s = flat ? 0 : Math.cos(pitch());
            double scale = 2 / span, vertical = scale * width / Math.max(1, height);
            double along = -up * x + right * y, side = right * x + up * y;
            double d = distance(), near = d * .08, far = d + 2000;
            double a = (far + near) / (far - near), b = -2 * near * far / (far - near);
            float[] m = new float[16];
            m[0] = (float)(right * scale);
            m[4] = (float)(up * scale);
            m[12] = (float)(-side * scale);
            m[1] = (float)(-up * c * vertical);
            m[5] = (float)(right * c * vertical);
            m[9] = (float)(s * vertical);
            m[13] = (float)(-along * c * vertical);
            if (flat) {
                m[10] = -.005f;
                m[15] = 1;
            } else {
                m[3] = (float)(-up * s / d);
                m[7] = (float)(right * s / d);
                m[11] = (float)(-c / d);
                m[15] = (float)(1 - along * s / d);
                m[2] = (float)(a * m[3]);
                m[6] = (float)(a * m[7]);
                m[10] = (float)(a * m[11]);
                m[14] = (float)(a * m[15] + b / d);
            }
            return m;
        }

        double[] ground(double px, double py, int w, int h) {
            double u = (px - w * .5) * span / w;
            double v = (h * .5 - py) * span / w;
            // Bound the pan when a gesture begins on the sky, where the
            // ray has no ground intersection. Preserve the inverse near focus.
            double forward = flat ? v : v / Math.max(touchline ? .09 : .25,
                    Math.sin(pitch()) - v * Math.cos(pitch()) / distance());
            double side = flat ? u : u * (1 + forward * Math.cos(pitch()) / distance());
            return new double[]{x + Math.cos(angle) * side - Math.sin(angle) * forward,
                    y + Math.sin(angle) * side + Math.cos(angle) * forward};
        }

        // Preserve the actual point below the fingers while zooming and orbiting.
        void gesture(double ax, double ay, double bx, double by, int w, int h, double zoom, double turn) {
            if (w < 1 || h < 1 || !Double.isFinite(zoom) || zoom <= 0 || !Double.isFinite(turn)) return;
            double[] before = ground(ax, ay, w, h);
            center(x, y, span / zoom);
            angle = Math.IEEEremainder(angle + turn, Math.PI * 2);
            double[] after = ground(bx, by, w, h);
            center(x + before[0] - after[0], y + before[1] - after[1], span);
        }
    }
}
