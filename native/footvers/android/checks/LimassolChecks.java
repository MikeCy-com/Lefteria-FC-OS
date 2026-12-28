package cy.lefteria.footvers;

import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Arrays;

/** Portable checks use the real bundled geometry, no server, accounts or device. */
public final class LimassolChecks {
    private static void expect(boolean ok) {
        if (!ok) throw new AssertionError();
    }
    private static void close(double a, double b) { expect(Math.abs(a - b) < .001); }

    private interface Operation { void run() throws IOException; }
    private static void rejects(Operation operation) {
        try { operation.run(); throw new AssertionError("Invalid input accepted"); }
        catch (IOException expected) {}
    }

    private static void geometry(Path asset) throws IOException {
        byte[] bytes = Files.readAllBytes(asset);
        ByteBuffer data = LimassolGeometry.read(new ByteArrayInputStream(bytes));
        expect(data.isDirect() && data.remaining() == bytes.length - 48 && data.remaining() % 48 == 0);
        int faces = data.remaining() / 48;
        expect(faces > 1000);
        byte[] sample = Arrays.copyOf(bytes, 96);
        ByteBuffer b = ByteBuffer.wrap(sample).order(ByteOrder.LITTLE_ENDIAN);
        b.putInt(4, 3);
        expect(LimassolGeometry.read(new ByteArrayInputStream(sample)).remaining() == 48);
        rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample, 0, 95)));
        rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(Arrays.copyOf(sample, 97))));
        for (int count : new int[]{0, -3, 4, 600003}) {
            b.putInt(4, count);
            rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample)));
        }
        b.putInt(4, 3);
        b.putDouble(8, 0);
        rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample)));
        b.putDouble(8, LimassolGeometry.LAT);
        for (float x : new float[]{Float.POSITIVE_INFINITY, Float.NaN, 702, -702}) {
            b.putFloat(48, x);
            rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample)));
        }
        b.putFloat(48, 0);
        b.putFloat(56, 161);
        rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample)));
        b.putFloat(56, 0);
        b.put(63, (byte) 0);
        rejects(() -> LimassolGeometry.read(new ByteArrayInputStream(sample)));
        expect(LimassolGeometry.contains(34.7013, 33.023));
        expect(!LimassolGeometry.contains(34.71, 33.023));
        expect(!LimassolGeometry.contains(34.7013, 33.031));
        expect(!LimassolGeometry.contains(Double.NaN, 33.023));
        System.out.println("Validated Tsirion FVW1, " + faces + " triangles");
    }

    private static void projection() {
        for (boolean flat : new boolean[]{true, false}) {
            LimassolGeometry.Camera view = new LimassolGeometry.Camera();
            view.flat = flat;
            int w = 812, h = 948;
            double[] initial = view.ground(w * .5, h * .5, w, h);
            close(initial[0], -11); close(initial[1], -39);
            double[] anchor = view.ground(520, 465, w, h);
            view.gesture(520, 465, 440, 540, w, h, 1.8, .37);
            double[] now = view.ground(440, 540, w, h);
            close(anchor[0], now[0]); close(anchor[1], now[1]);
            float[] m = view.matrix(w, h);
            double depth = m[3] * anchor[0] + m[7] * anchor[1] + m[15];
            close((1 + (m[0] * anchor[0] + m[4] * anchor[1] + m[12]) / depth) * w / 2, 440);
            close((1 - (m[1] * anchor[0] + m[5] * anchor[1] + m[13]) / depth) * h / 2, 540);
            view.center(9999, -9999, .2);
            close(view.x, 700); close(view.y, -700); close(view.span, 75);
            view.center(0, 0, 5000);
            close(view.span, 1360);
            view.reset();
            close(view.span, 500);
        }
    }

    private static void frames() throws IOException {
        rejects(() -> new ScanFrame(3839, 3000));
        rejects(() -> new ScanFrame(2160, 3839));
        rejects(() -> new ScanFrame(16000, 16000));
        ScanFrame landscape = new ScanFrame(4032, 3024);
        expect(landscape.scaledWidth == 3840 && landscape.scaledHeight == 2880);
        ScanFrame portrait = new ScanFrame(3024, 4032);
        expect(portrait.scaledWidth == 2880 && portrait.scaledHeight == 3840);
        // JPEG marker framing only. Confirm all APP/COM segments are discarded and
        // encoded image data, including escaped FF and restart markers, survives.
        byte[] markers = {-1,-40, -1,-31,0,4,34,35, -1,-30,0,3,44, -1,-2,0,4,24,25,
                -1,-64,0,8,8,8,112,15,0,3, -1,-38,0,2,1,-1,0,2,-1,-48,3,-1,-39};
        byte[] clean = landscape.clean(markers);
        expect(clean.length == markers.length - 17);
        expect(Arrays.equals(Arrays.copyOfRange(markers, 19, markers.length), Arrays.copyOfRange(clean, 2, clean.length)));
        rejects(() -> portrait.clean(markers));
        rejects(() -> landscape.clean(Arrays.copyOf(markers, markers.length - 1)));
        markers[5] = 100;
        rejects(() -> landscape.clean(markers));
    }

    public static void main(String[] args) throws IOException {
        geometry(Path.of(args.length > 0 ? args[0] : "../world/assets/limassol.fvw"));
        projection();
        frames();
        System.out.println("Limassol geometry, projection, 4K no-upscale and metadata checks passed");
    }
}
