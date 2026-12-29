package cy.lefteria.footvers;

import android.opengl.GLSurfaceView;
import android.opengl.Matrix;
import com.google.ar.core.Anchor;
import com.google.ar.core.Camera;
import com.google.ar.core.Coordinates2d;
import com.google.ar.core.Frame;
import com.google.ar.core.Pose;
import com.google.ar.core.Session;
import com.google.ar.core.TrackingState;
import com.google.ar.core.exceptions.CameraNotAvailableException;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.FloatBuffer;
import javax.microedition.khronos.egl.EGLConfig;
import javax.microedition.khronos.opengles.GL10;

import static android.opengl.GLES11Ext.GL_TEXTURE_EXTERNAL_OES;
import static android.opengl.GLES20.*;
import static android.os.SystemClock.elapsedRealtimeNanos;

/** Draw live video at display cadence. Fuse only new, location-qualified camera measurements. */
final class LiveScanRenderer implements GLSurfaceView.Renderer {
    interface Host {
        int rotation();
        boolean active(long nowNs);
        boolean located(long exposureNs, long nowNs);
        void frame(long exposureNs, boolean tracking, boolean located, int count, boolean withDepth);
        void model(float[] xyzrgb);
        void failed();
    }

    private static final long SECOND = 1_000_000_000L;
    private static final float[] EMPTY = new float[0];
    private final Host host;
    private final Session session;
    private final LivePointMap points = new LivePointMap();
    private final LiveFrameSampler sampler;
    private final FloatBuffer quad = floats(8), uv = floats(8), vertices = floats(LivePointMap.CAPACITY * 6);
    private final float[] view = new float[16], projection = new float[16], world = new float[16],
            viewProjection = new float[16], clip = new float[16];
    private Anchor anchor;
    private int width, height, rotation = -1, texture, video, cloud, matrix, radius, triangles;
    private long exposure, integrated, measured, preview;
    private boolean closed, transformUV;

    LiveScanRenderer(Session session, boolean depth, Host host) {
        this.session = session;
        this.host = host;
        sampler = new LiveFrameSampler(depth);
        quad.put(new float[]{-1,-1, 1,-1, -1,1, 1,1}).rewind();
    }

    @Override public void onSurfaceCreated(GL10 unused, EGLConfig config) {
        if (closed) return;
        try {
            glClearColor(0, 0, 0, 1);
            video = program("""
                    attribute vec2 position, data;
                    varying vec2 uv;
                    void main(){ uv=data; gl_Position=vec4(position,0.,1.); }
                    """, """
                    #extension GL_OES_EGL_image_external : require
                    precision mediump float;
                    uniform samplerExternalOES feed;
                    varying vec2 uv;
                    void main(){ gl_FragColor=texture2D(feed,uv); }
                    """);
            cloud = program("""
                    attribute vec3 position, data;
                    varying vec3 colour;
                    uniform mat4 clip;
                    uniform float radius;
                    void main(){
                        colour=data;
                        gl_Position=clip*vec4(position,1.);
                        gl_PointSize=clamp(radius/max(.25,gl_Position.w),3.,11.);
                    }
                    """, """
                    precision mediump float;
                    varying vec3 colour;
                    uniform bool surface;
                    void main(){
                        if(surface){
                            gl_FragColor=vec4(mix(colour,vec3(.965,.733,.220),.22),.45);
                            return;
                        }
                        float r=distance(gl_PointCoord,vec2(.5));
                        if(r>.5) discard;
                        vec3 edge=vec3(.965,.733,.220);
                        gl_FragColor=vec4(mix(colour,edge,.24+.76*smoothstep(.22,.38,r)),.86);
                    }
                    """);
            matrix = glGetUniformLocation(cloud, "clip");
            radius = glGetUniformLocation(cloud, "radius");
            triangles = glGetUniformLocation(cloud, "surface");
            int[] names = new int[1];
            glGenTextures(1, names, 0);
            texture = names[0];
            glActiveTexture(GL_TEXTURE0);
            glBindTexture(GL_TEXTURE_EXTERNAL_OES, texture);
            glTexParameteri(GL_TEXTURE_EXTERNAL_OES, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_EXTERNAL_OES, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_EXTERNAL_OES, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_EXTERNAL_OES, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
            glUseProgram(video);
            glUniform1i(glGetUniformLocation(video, "feed"), 0);
            if (texture == 0 || glGetError() != GL_NO_ERROR) throw new IllegalStateException();
            session.setCameraTextureName(texture);
            transformUV = true;
        } catch (RuntimeException | LinkageError error) { fail(); }
    }

    @Override public void onSurfaceChanged(GL10 unused, int w, int h) {
        glViewport(0, 0, w, h);
        width = w;
        height = h;
        rotation = -1;
    }

    @Override public void onDrawFrame(GL10 unused) {
        glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        if (closed || width <= 0 || height <= 0) return;
        try {
            if (!host.active(elapsedRealtimeNanos())) { reset(true); return; }
            int currentRotation = host.rotation();
            if (rotation != currentRotation) {
                rotation = currentRotation;
                session.setDisplayGeometry(rotation, width, height);
                transformUV = true;
            }
            render(session.update());
        } catch (CameraNotAvailableException | RuntimeException | LinkageError failure) { fail(); }
    }

    private void render(Frame frame) {
        if (frame.getTimestamp() == 0) return;
        long stamp = frame.getAndroidCameraTimestamp(), now = elapsedRealtimeNanos();
        if (stamp <= 0 || stamp < exposure || stamp > now || now - stamp > SECOND) { fail(); return; }
        Camera camera = frame.getCamera();
        boolean tracked = camera.getTrackingState() == TrackingState.TRACKING &&
                (anchor == null || anchor.getTrackingState() == TrackingState.TRACKING);
        boolean paired = host.located(stamp, now);
        boolean fresh = stamp > exposure;
        if (fresh && tracked && paired && stamp - integrated >= SECOND / 10) {
            Pose eye = camera.getPose();
            // The AR world may be corrected between frames. Store geometry relative to one local anchor.
            if (anchor == null) anchor = session.createAnchor(Pose.makeTranslation(eye.getTranslation()));
            integrated = stamp;
            if (sampler.integrate(frame, eye, anchor.getPose().inverse(), camera.getImageIntrinsics(), points)) {
                points.write(vertices);
                measured = stamp;
            }
            now = elapsedRealtimeNanos();
            paired = host.located(stamp, now);
        }
        boolean usable = tracked && paired && measured > 0 && now - measured <= SECOND;
        if (fresh) {
            exposure = stamp;
            host.frame(stamp, tracked, paired, usable ? points.size() : 0, usable && sampler.withDepth(stamp));
        }
        if (!host.active(now)) { reset(true); return; }
        if (!tracked || !paired || (measured > 0 && !usable)) reset(true);
        if (usable && fresh && stamp - preview >= SECOND / 4) {
            preview = stamp;
            host.model(points.snapshot(2400));
        }

        if (transformUV || frame.hasDisplayGeometryChanged()) {
            quad.rewind();
            uv.clear();
            frame.transformCoordinates2d(Coordinates2d.OPENGL_NORMALIZED_DEVICE_COORDINATES, quad,
                    Coordinates2d.TEXTURE_NORMALIZED, uv);
            quad.rewind();
            uv.rewind();
            transformUV = false;
        }
        glDisable(GL_DEPTH_TEST);
        glDisable(GL_BLEND);
        glUseProgram(video);
        glActiveTexture(GL_TEXTURE0);
        glBindTexture(GL_TEXTURE_EXTERNAL_OES, texture);
        glEnableVertexAttribArray(0);
        glEnableVertexAttribArray(1);
        glVertexAttribPointer(0, 2, GL_FLOAT, false, 0, quad);
        glVertexAttribPointer(1, 2, GL_FLOAT, false, 0, uv);
        glDrawArrays(GL_TRIANGLE_STRIP, 0, 4);
        if (usable) drawPoints(camera);
        glDisableVertexAttribArray(0);
        glDisableVertexAttribArray(1);
        if (glGetError() != GL_NO_ERROR) fail();
    }

    private void drawPoints(Camera camera) {
        camera.getViewMatrix(view, 0);
        camera.getProjectionMatrix(projection, 0, .05f, 60f);
        anchor.getPose().toMatrix(world, 0);
        Matrix.multiplyMM(viewProjection, 0, projection, 0, view, 0);
        Matrix.multiplyMM(clip, 0, viewProjection, 0, world, 0);
        glEnable(GL_DEPTH_TEST);
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        glUseProgram(cloud);
        glUniformMatrix4fv(matrix, 1, false, clip, 0);
        glUniform1f(radius, Math.min(width, height) * .023f);
        LiveDepthSurface surface = sampler.surface;
        if (surface != null && surface.visible(exposure)) {
            glUniform1i(triangles, 1);
            surface.vertices.position(0);
            glVertexAttribPointer(0, 3, GL_FLOAT, false, 24, surface.vertices);
            surface.vertices.position(3);
            glVertexAttribPointer(1, 3, GL_FLOAT, false, 24, surface.vertices);
            glEnable(GL_POLYGON_OFFSET_FILL);
            glPolygonOffset(1, 2);
            glDrawElements(GL_TRIANGLES, surface.indices.remaining(), GL_UNSIGNED_SHORT, surface.indices);
            glDisable(GL_POLYGON_OFFSET_FILL);
        }
        glUniform1i(triangles, 0);
        vertices.position(0);
        glVertexAttribPointer(0, 3, GL_FLOAT, false, 24, vertices);
        vertices.position(3);
        glVertexAttribPointer(1, 3, GL_FLOAT, false, 24, vertices);
        glDrawArrays(GL_POINTS, 0, points.size());
    }

    private void reset(boolean notify) {
        if (anchor == null && measured == 0) return;
        if (anchor != null) {
            try { anchor.detach(); } catch (RuntimeException ignored) {}
            anchor = null;
        }
        sampler.reset();
        measured = integrated = 0;
        points.clear();
        vertices.rewind();
        while (vertices.hasRemaining()) vertices.put(0);
        vertices.flip();
        if (notify && preview != 0) host.model(EMPTY);
        preview = 0;
    }

    private void fail() {
        if (closed) return;
        glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        reset(true);
        closed = true;
        host.failed();
    }

    // Invoked only after GLSurfaceView.onPause() has stopped the render thread.
    // The view owns the EGL context and destroys the external texture and programs on pause.
    void close() {
        closed = true;
        reset(false);
    }

    private static FloatBuffer floats(int n) {
        return ByteBuffer.allocateDirect(n * 4).order(ByteOrder.nativeOrder()).asFloatBuffer();
    }

    private static int shader(int kind, String source) {
        int id = glCreateShader(kind);
        glShaderSource(id, source);
        glCompileShader(id);
        int[] status = new int[1];
        glGetShaderiv(id, GL_COMPILE_STATUS, status, 0);
        if (status[0] == 0) throw new IllegalStateException();
        return id;
    }

    private static int program(String vertex, String fragment) {
        int id = glCreateProgram();
        int v = shader(GL_VERTEX_SHADER, vertex), f = shader(GL_FRAGMENT_SHADER, fragment);
        glAttachShader(id, v);
        glAttachShader(id, f);
        glBindAttribLocation(id, 0, "position");
        glBindAttribLocation(id, 1, "data");
        glLinkProgram(id);
        glDeleteShader(v);
        glDeleteShader(f);
        int[] status = new int[1];
        glGetProgramiv(id, GL_LINK_STATUS, status, 0);
        if (status[0] == 0) throw new IllegalStateException();
        return id;
    }
}
