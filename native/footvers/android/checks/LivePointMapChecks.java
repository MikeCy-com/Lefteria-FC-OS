package cy.lefteria.footvers;

import java.nio.ByteBuffer;
import java.nio.FloatBuffer;
import java.util.Arrays;

public final class LivePointMapChecks {
    private static void check(boolean value) {
        if (!value) throw new AssertionError();
    }
    private static void near(float value, float expected) {
        if (!(Math.abs(value - expected) < 0.0001f)) throw new AssertionError(value + " vs " + expected);
    }
    private static float[] translation(float x, float y, float z) {
        return new float[]{1,0,0,0, 0,1,0,0, 0,0,1,0, x,y,z,1};
    }

    public static void main(String[] args) {
        LivePointMap cloud = new LivePointMap();
        var lens = new LivePointMap.Lens(100, 160, 160, 120, 320, 240);
        float[] eye = translation(0,0,0);
        // Pixel stride, padded rows, nonzero origins and little-endian millimetres.
        var raw = ByteBuffer.allocate(32);
        raw.position(2);
        raw.put(18, (byte) 0xd0).put(19, (byte) 0x07);
        check(new LivePointMap.Plane(raw, 12, 4).millimetres(1,1) == 2000);
        ByteBuffer y = ByteBuffer.allocate(24), uv = ByteBuffer.allocate(16);
        y.put(20, (byte) 82);
        uv.put(6, (byte) 90).put(7, (byte) 240);
        var color = new LivePointMap.Color(new LivePointMap.Plane(y, 6, 1),
                new LivePointMap.Plane(uv, 4, 2), new LivePointMap.Plane(uv.duplicate().position(1), 4, 2));
        int red = color.rgb(2, 3);
        check((red >> 16) >= 254 && (red & 0xff) <= 2 && ((red >> 8) & 255) <= 2);

        // A two-metre observation from a camera translated 1 m right of the anchor.
        check(cloud.depth(210, 80, 2000, 128, lens, null, translation(1,0,0)));
        float[] a = cloud.snapshot(2400);
        check(a.length == 6);
        near(a[0], 2); near(a[1], .5f); near(a[2], -2);
        // A second viewpoint and a shifted AR world give the same physical point.
        check(cloud.depth(160, 80, 2000, 255, lens, null, translation(2,0,0)));
        check(cloud.feature(12,.5f,-2,.9f,lens,null,translation(-11,0,0),translation(-10,0,0)));
        check(cloud.size() == 1 && Arrays.equals(a, cloud.snapshot(1)));
        check(cloud.depth(161,80,2000,150,lens,null,translation(2,0,0)));
        near(cloud.snapshot(1)[0], 2.005f);
        near(a[0], 2);
        float[] quarter = {0,0,-1,0, 0,1,0,0, 1,0,0,0, 0,0,0,1};
        check(cloud.depth(160,120,2000,255,lens,null,quarter));
        near(cloud.snapshot(2)[6], -2);
        check(!cloud.depth(0,0,999,127,lens,null,eye));
        check(!cloud.depth(0,0,0,255,lens,null,eye));
        check(!cloud.depth(0,0,65535,255,lens,null,eye));
        check(!cloud.depth(-.1f,0,500,255,lens,null,eye));
        check(!cloud.depth(320,0,500,255,lens,null,eye));
        check(!cloud.depth(Float.NaN,0,500,255,lens,null,eye));
        check(!cloud.depth(160,120,500,255,lens,null,translation(Float.NaN,0,0)));
        check(!cloud.feature(0,0,-2,.39f,lens,null,eye,eye));
        check(!cloud.feature(0,0,2,1,lens,null,eye,eye));
        check(!cloud.feature(-5,0,-2,1,lens,null,eye,eye));
        check(!cloud.feature(0,0,-2,Float.NaN,lens,null,eye,eye));
        check(cloud.size() == 2);
        cloud.clear();
        check(cloud.size() == 0 && cloud.snapshot(5).length == 0);

        // More than two full rings of distinct voxels. Repeating the newest view must still fuse.
        for (int i = 0; i < 40_000; i++) {
            float[] transform = translation((i % 200) * .1f, i / 200 * .1f, 0);
            check(cloud.depth(160,120,2000,255,lens,null,transform));
            check(cloud.depth(160,120,2000,255,lens,null,transform));
            check(cloud.size() == Math.min(i + 1, LivePointMap.CAPACITY));
        }
        check(cloud.snapshot(2400).length == 2400 * 6);
        FloatBuffer output = FloatBuffer.allocate(LivePointMap.CAPACITY * 6);
        cloud.write(output);
        check(output.remaining() == LivePointMap.CAPACITY * 6);
        cloud.clear();
        cloud.write(output);
        check(output.remaining() == 0);
        check(cloud.depth(2,3,2000,255,new LivePointMap.Lens(1,1,2,3,4,4),color,eye));
        float[] newest = cloud.snapshot(1);
        near(newest[0],0); near(newest[2],-2); near(newest[3],1);
        // The current depth grid may create a surface only from neighbouring observations.
        LiveDepthSurface patch = new LiveDepthSurface();
        long t = 500_000_000L;
        for (int pass = 0; pass < 4; pass++) {
            patch.begin(2, 2);
            for (int i = 0; i < 4; i++) {
                int mm = pass == 1 && (i % 2 == 0) ? 3000 : 2000;
                int quality = pass == 2 && i == 1 ? 12 : 205;
                float u = 160 + (i % 2) * (pass == 3 ? 100 : 3);
                cloud.depth(u,120 + i / 2 * 3,mm,quality,lens,null,eye,patch,i);
            }
            patch.finish(t, 1, null, null);
            check(patch.indices.remaining() == (pass == 0 ? 6 : 0));
            check(patch.visible(t) == (pass == 0));
            check(!patch.visible(t - 1) && !patch.visible(t + 400_000_000L));
        }
        // The middle pixel is absent from the decimated grid, but must still support the triangle.
        ByteBuffer millimetres = ByteBuffer.allocate(18).order(java.nio.ByteOrder.LITTLE_ENDIAN);
        ByteBuffer quality = ByteBuffer.allocate(9);
        for (int pass = 0; pass < 3; pass++) {
            patch.begin(2, 2);
            for (int i = 0; i < 9; i++) {
                millimetres.putShort(i*2, (short) (pass == 1 && i == 4 ? 4000 : 2000));
                quality.put(i, (byte) (pass == 2 && i == 4 ? 0 : 190));
            }
            for (int i = 0; i < 4; i++) patch.sample(i, 2, i%2*.03f, i/2*.03f, -2, 0xffffff);
            patch.finish(t, 2, new LivePointMap.Plane(millimetres, 6, 2), new LivePointMap.Plane(quality, 3, 1));
            check(patch.visible(t) == (pass == 0));
        }
        patch.clear();
        check(!patch.visible(t));
        System.out.println("Live projection, colour, voxel fusion, cap, surfaces, depth edges and reset passed");
    }
}
