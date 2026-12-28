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

    /** One projection for the GPU scene, native pins and touch picking. */
    static final class Camera {
        double x = -11, y = -39, span = 500, angle;
        boolean flat;
        private static final double COS = Math.cos(Math.toRadians(43)), SIN = Math.sin(Math.toRadians(43));
        private double distance() { return span * 1.36; }

        void center(double east, double north, double metres) {
            if (!Double.isFinite(east) || !Double.isFinite(north) || !Double.isFinite(metres)) return;
            x = Math.max(-BOUND, Math.min(BOUND, east));
            y = Math.max(-BOUND, Math.min(BOUND, north));
            span = Math.max(75, Math.min(1360, metres));
        }

        void reset() { angle = 0; center(-11, -39, 500); }

        float[] matrix(int width, int height) {
            double right = Math.cos(angle), up = Math.sin(angle);
            double c = flat ? 1 : COS, s = flat ? 0 : SIN;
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
            double forward = flat ? v : v / Math.max(.25, COS - v * SIN / distance());
            double side = flat ? u : u * (1 + forward * SIN / distance());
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
