package cy.lefteria.footvers;

import android.graphics.ImageFormat;
import android.media.Image;
import com.google.ar.core.CameraIntrinsics;
import com.google.ar.core.Coordinates2d;
import com.google.ar.core.Frame;
import com.google.ar.core.PointCloud;
import com.google.ar.core.Pose;
import com.google.ar.core.exceptions.NotYetAvailableException;
import java.nio.FloatBuffer;

/** Runs synchronously on the render thread. A frame never enters a capture queue. */
final class LiveFrameSampler {
    private final boolean depthSupported;
    private final float[] localFromCamera = new float[16], localFromWorld = new float[16],
            cameraFromWorld = new float[16];
    private long depthTime, featureTime;
    private int width, height, step;
    private float[] depthUV, imageXY;
    final LiveDepthSurface surface;

    LiveFrameSampler(boolean depthSupported) {
        this.depthSupported = depthSupported;
        this.surface = depthSupported ? new LiveDepthSurface() : null;
    }

    private long lastDepth;
    boolean withDepth(long stamp) { return lastDepth > 0 && stamp - lastDepth < 1_000_000_000L; }

    private static LivePointMap.Plane plane(Image.Plane value) {
        return new LivePointMap.Plane(value.getBuffer(), value.getRowStride(), value.getPixelStride());
    }

    private static Image cameraImage(Frame frame) {
        try { return frame.acquireCameraImage(); }
        catch (NotYetAvailableException waiting) { return null; }
    }

    boolean integrate(Frame frame, Pose camera, Pose inverseAnchor, CameraIntrinsics calibration, LivePointMap points) {
        int[] dimensions = calibration.getImageDimensions();
        float[] focal = calibration.getFocalLength(), principal = calibration.getPrincipalPoint();
        LivePointMap.Lens lens = new LivePointMap.Lens(focal[0], focal[1], principal[0], principal[1],
                dimensions[0], dimensions[1]);
        inverseAnchor.compose(camera).toMatrix(localFromCamera, 0);
        inverseAnchor.toMatrix(localFromWorld, 0);
        camera.inverse().toMatrix(cameraFromWorld, 0);

        try (Image image = cameraImage(frame)) {
            LivePointMap.Color color = null;
            if (image != null && image.getFormat() == ImageFormat.YUV_420_888 &&
                    image.getWidth() == lens.width() && image.getHeight() == lens.height()) {
                Image.Plane[] channels = image.getPlanes();
                color = new LivePointMap.Color(plane(channels[0]), plane(channels[1]), plane(channels[2]));
            }
            boolean measured = depthSupported && depth(frame, lens, color, points);
            if (measured) lastDepth = frame.getAndroidCameraTimestamp();
            try (PointCloud cloud = frame.acquirePointCloud()) {
                if (cloud.getTimestamp() <= featureTime) return measured;
                featureTime = cloud.getTimestamp();
                FloatBuffer xyz = cloud.getPoints();
                int stride = Math.max(1, (xyz.remaining() / 4 + 1023) / 1024) * 4;
                for (int p = xyz.position(); p + 3 < xyz.limit(); p += stride)
                    measured |= points.feature(xyz.get(p), xyz.get(p+1), xyz.get(p+2), xyz.get(p+3),
                            lens, color, cameraFromWorld, localFromWorld);
            }
            return measured;
        }
    }

    private boolean depth(Frame frame, LivePointMap.Lens lens, LivePointMap.Color color, LivePointMap points) {
        try (Image raw = frame.acquireRawDepthImage16Bits()) {
            // ARCore can reproject the same raw measurement across multiple camera frames.
            if (raw.getTimestamp() <= depthTime) return false;
            try (Image confidence = frame.acquireRawDepthConfidenceImage()) {
                if (confidence.getWidth() != raw.getWidth() || confidence.getHeight() != raw.getHeight()
                        || confidence.getTimestamp() != raw.getTimestamp()) return false;
                depthTime = raw.getTimestamp();
                if (raw.getWidth() != width || raw.getHeight() != height) grid(raw.getWidth(), raw.getHeight());
                // CPU camera and depth image can have different crops/aspect ratios.
                frame.transformCoordinates2d(Coordinates2d.TEXTURE_NORMALIZED, depthUV,
                        Coordinates2d.IMAGE_PIXELS, imageXY);
                LivePointMap.Plane mm = plane(raw.getPlanes()[0]), certainty = plane(confidence.getPlanes()[0]);
                boolean measured = false;
                surface.begin((width + step - 1) / step, (height + step - 1) / step);
                int p = 0;
                for (int y = 0; y < height; y += step) {
                    for (int x = 0; x < width; x += step, p += 2)
                        measured |= points.depth(imageXY[p], imageXY[p+1], mm.millimetres(x, y), certainty.at(x, y),
                                lens, color, localFromCamera, surface, p / 2);
                }
                surface.finish(frame.getAndroidCameraTimestamp(), step, mm, certainty);
                return measured;
            }
        } catch (NotYetAvailableException waiting) {
            return false; // Feature tracking continues during depth warm-up.
        }
    }

    private void grid(int w, int h) {
        width = w;
        height = h;
        step = (Math.max(w, h) + LiveDepthSurface.SIDE - 1) / LiveDepthSurface.SIDE;
        depthUV = new float[2 * ((w + step - 1) / step) * ((h + step - 1) / step)];
        imageXY = new float[depthUV.length];
        int i = 0;
        for (int y = 0; y < height; y += step) {
            for (int x = 0; x < width; x += step) {
                depthUV[i++] = (x + .5f) / width;
                depthUV[i++] = (y + .5f) / height;
            }
        }
    }

    void reset() {
        lastDepth = 0;
        if (surface != null) surface.clear();
        // Keep the high-water marks so old measurements cannot repopulate a cleared cloud.
        java.util.Arrays.fill(localFromCamera, 0);
        java.util.Arrays.fill(cameraFromWorld, 0);
        java.util.Arrays.fill(localFromWorld, 0);
    }
}
