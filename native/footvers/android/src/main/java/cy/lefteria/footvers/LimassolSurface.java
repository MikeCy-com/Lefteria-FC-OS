package cy.lefteria.footvers;

import android.content.Context;
import android.opengl.GLES20;
import android.opengl.GLSurfaceView;

import java.io.InputStream;
import java.nio.ByteBuffer;

import javax.microedition.khronos.egl.EGL10;
import javax.microedition.khronos.egl.EGLConfig;
import javax.microedition.khronos.opengles.GL10;

/** A single immutable public VBO. Markers stay in the separately cleared native overlay. */
final class LimassolSurface extends GLSurfaceView implements GLSurfaceView.Renderer {
    private final Runnable failed, loaded;
    private volatile float[] projection;
    private int program, vertices, transform, buffer;
    private boolean ready;

    LimassolSurface(Context context, Runnable loaded, Runnable failed) {
        super(context);
        this.loaded = loaded;
        this.failed = failed;
        setSecure(true);
        setEGLContextClientVersion(2);
        setEGLConfigChooser((egl, display) -> {
            // Prefer antialiased edges and a 24-bit depth buffer, then ordinary ES2.
            for (int[] quality : new int[][]{{24, 4}, {24, 0}, {16, 0}}) {
                int[] attributes = {
                        EGL10.EGL_RENDERABLE_TYPE, 4, EGL10.EGL_SURFACE_TYPE, EGL10.EGL_WINDOW_BIT,
                        EGL10.EGL_RED_SIZE, 8, EGL10.EGL_GREEN_SIZE, 8, EGL10.EGL_BLUE_SIZE, 8,
                        EGL10.EGL_DEPTH_SIZE, quality[0], EGL10.EGL_SAMPLES, quality[1], EGL10.EGL_NONE};
                int[] matches = new int[1];
                EGLConfig[] configurations = new EGLConfig[1];
                if (egl.eglChooseConfig(display, attributes, configurations, 1, matches) && matches[0] > 0)
                    return configurations[0];
            }
            return null;
        });
        setRenderer(this);
        setRenderMode(RENDERMODE_WHEN_DIRTY);
        setImportantForAccessibility(IMPORTANT_FOR_ACCESSIBILITY_NO);
    }

    void update(float[] matrix) {
        projection = matrix;
        requestRender();
    }

    private static int shader(int type, String source) {
        int shader = GLES20.glCreateShader(type);
        GLES20.glShaderSource(shader, source);
        GLES20.glCompileShader(shader);
        int[] result = new int[1];
        GLES20.glGetShaderiv(shader, GLES20.GL_COMPILE_STATUS, result, 0);
        if (result[0] == 0) throw new IllegalStateException();
        return shader;
    }

    @Override public void onSurfaceCreated(GL10 unused, EGLConfig config) {
        ready = false;
        vertices = 0;
        try (InputStream input = getContext().getAssets().open("limassol.fvw")) {
            ByteBuffer data = LimassolGeometry.read(input);
            int position = shader(GLES20.GL_VERTEX_SHADER,
                    "uniform mat4 camera; attribute vec3 point; attribute vec4 pigment; varying lowp vec4 shade;" +
                    " void main(){ gl_Position=camera*vec4(point,1.0); shade=pigment; }");
            int color = shader(GLES20.GL_FRAGMENT_SHADER,
                    "precision mediump float; varying lowp vec4 shade; void main(){ gl_FragColor=shade; }");
            program = GLES20.glCreateProgram();
            GLES20.glAttachShader(program, position);
            GLES20.glAttachShader(program, color);
            GLES20.glBindAttribLocation(program, 0, "point");
            GLES20.glBindAttribLocation(program, 1, "pigment");
            GLES20.glLinkProgram(program);
            GLES20.glDeleteShader(position);
            GLES20.glDeleteShader(color);
            int[] result = new int[1];
            GLES20.glGetProgramiv(program, GLES20.GL_LINK_STATUS, result, 0);
            transform = GLES20.glGetUniformLocation(program, "camera");
            if (result[0] == 0 || transform < 0) throw new IllegalStateException();
            GLES20.glGenBuffers(1, result, 0);
            buffer = result[0];
            GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, buffer);
            GLES20.glBufferData(GLES20.GL_ARRAY_BUFFER, data.remaining(), data, GLES20.GL_STATIC_DRAW);
            GLES20.glDisable(GLES20.GL_CULL_FACE);
            GLES20.glEnable(GLES20.GL_DEPTH_TEST);
            GLES20.glDepthFunc(GLES20.GL_LEQUAL);
            GLES20.glClearColor(.055f, .103f, .125f, 1);
            if (GLES20.glGetError() != GLES20.GL_NO_ERROR) throw new IllegalStateException();
            vertices = data.remaining() / LimassolGeometry.STRIDE;
        } catch (Exception | OutOfMemoryError unavailable) {
            vertices = 0;
            post(failed);
        }
    }

    @Override public void onSurfaceChanged(GL10 unused, int width, int height) {
        GLES20.glViewport(0, 0, width, height);
    }

    @Override public void onDrawFrame(GL10 unused) {
        float[] camera = projection;
        if (vertices == 0 || camera == null) return;
        GLES20.glClear(GLES20.GL_COLOR_BUFFER_BIT | GLES20.GL_DEPTH_BUFFER_BIT);
        GLES20.glUseProgram(program);
        GLES20.glUniformMatrix4fv(transform, 1, false, camera, 0);
        GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, buffer);
        GLES20.glEnableVertexAttribArray(0);
        GLES20.glEnableVertexAttribArray(1);
        GLES20.glVertexAttribPointer(0, 3, GLES20.GL_FLOAT, false, LimassolGeometry.STRIDE, 0);
        GLES20.glVertexAttribPointer(1, 4, GLES20.GL_UNSIGNED_BYTE, true, LimassolGeometry.STRIDE, 12);
        GLES20.glDrawArrays(GLES20.GL_TRIANGLES, 0, vertices);
        if (!ready) {
            ready = true;
            if (GLES20.glGetError() == GLES20.GL_NO_ERROR) post(loaded);
            else post(failed);
        }
    }
}
