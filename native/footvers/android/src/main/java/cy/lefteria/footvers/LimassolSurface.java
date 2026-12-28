package cy.lefteria.footvers;

import android.app.ActivityManager;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.ColorSpace;
import android.opengl.GLES20;
import android.opengl.GLSurfaceView;
import android.opengl.GLUtils;

import java.io.IOException;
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
    private int uvBuffer, texture, textured, texturedTransform;
    private boolean ready;
    private int skyProgram, skyTexture, skyMatrix;
    private final ByteBuffer skyCorners = ByteBuffer.allocateDirect(6);

    LimassolSurface(Context context, Runnable loaded, Runnable failed) {
        super(context);
        skyCorners.put(new byte[]{-1,-1,3,-1,-1,3});
        skyCorners.rewind();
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
        if (result[0] == 0) {
            GLES20.glDeleteShader(shader);
            throw new IllegalStateException();
        }
        return shader;
    }

    private static int link(boolean mapped) {
        // Keep UV precision above a single atlas texel on capable ES2 devices.
        int[] bits = new int[1];
        GLES20.glGetShaderPrecisionFormat(GLES20.GL_FRAGMENT_SHADER, GLES20.GL_HIGH_FLOAT,
                new int[2], 0, bits, 0);
        String uv = mapped ? "varying " + (bits[0] > 0 ? "highp" : "mediump") + " vec2 coord;" : "";
        String declarations = "varying lowp vec4 shade;" + uv;
        int position = shader(GLES20.GL_VERTEX_SHADER,
                "uniform mat4 camera; attribute vec3 point; attribute vec4 pigment;" + declarations
                + (mapped ? "attribute vec2 uv;" : "")
                + "void main(){ gl_Position=camera*vec4(point,1.0); shade=pigment;"
                + (mapped ? " coord=uv;" : "") + "}");
        int color = shader(GLES20.GL_FRAGMENT_SHADER,
                "precision mediump float;" + declarations + (mapped ? "uniform sampler2D atlas;" : "")
                // Camera.matrix normalizes clip w by the distance to the focal point.
                // Its reciprocal is available per pixel, including across large ground
                // triangles. The overhead view has w=1 and stays crisp at every zoom.
                + "void main(){ vec4 surface=shade" + (mapped ? "*texture2D(atlas,coord)" : "") + ";"
                + "float haze=smoothstep(1.08,3.55,1.0/max(.2,gl_FragCoord.w));"
                + "gl_FragColor=vec4(mix(surface.rgb,vec3(.76,.815,.85),haze),surface.a); }");
        return bind(position, color, mapped);
    }

    private static int bind(int position, int color, boolean mapped) {
        int program = GLES20.glCreateProgram();
        GLES20.glAttachShader(program, position);
        GLES20.glAttachShader(program, color);
        GLES20.glBindAttribLocation(program, 0, "point");
        GLES20.glBindAttribLocation(program, 1, "pigment");
        if (mapped) GLES20.glBindAttribLocation(program, 2, "uv");
        GLES20.glLinkProgram(program);
        GLES20.glDeleteShader(position);
        GLES20.glDeleteShader(color);
        int[] result = new int[1];
        GLES20.glGetProgramiv(program, GLES20.GL_LINK_STATUS, result, 0);
        if (result[0] == 0) {
            GLES20.glDeleteProgram(program);
            throw new IllegalStateException();
        }
        return program;
    }

    private int atlasSize() {
        ActivityManager manager = getContext().getSystemService(ActivityManager.class);
        if (manager == null) return 0;
        ActivityManager.MemoryInfo info = new ActivityManager.MemoryInfo();
        manager.getMemoryInfo(info);
        if (info.lowMemory) return 0;
        int[] limit = new int[1];
        GLES20.glGetIntegerv(GLES20.GL_MAX_TEXTURE_SIZE, limit, 0);
        Runtime vm = Runtime.getRuntime();
        return LimassolGeometry.atlasSize(limit[0], manager.isLowRamDevice(),
                vm.maxMemory() - vm.totalMemory() + vm.freeMemory(), info.availMem);
    }

    private void loadAtlas(int size, ByteBuffer coordinates) throws IOException {
        BitmapFactory.Options options = new BitmapFactory.Options();
        options.inJustDecodeBounds = true;
        try (InputStream input = getContext().getAssets().open("limassol.jpg")) {
            BitmapFactory.decodeStream(input, null, options);
        }
        if (options.outWidth != 4096 || options.outHeight != 4096 || !"image/jpeg".equals(options.outMimeType))
            throw new IOException();
        options.inJustDecodeBounds = false;
        options.inScaled = false;
        options.inSampleSize = 4096 / size;
        options.inPreferredConfig = Bitmap.Config.ARGB_8888;
        options.inPreferredColorSpace = ColorSpace.get(ColorSpace.Named.SRGB);
        int[] name = new int[1];
        GLES20.glGenTextures(1, name, 0);
        texture = name[0];
        GLES20.glActiveTexture(GLES20.GL_TEXTURE0);
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, texture);
        GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_CLAMP_TO_EDGE);
        GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_WRAP_T, GLES20.GL_CLAMP_TO_EDGE);
        GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR_MIPMAP_LINEAR);
        GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR);
        try (InputStream input = getContext().getAssets().open("limassol.jpg")) {
            Bitmap pixels = BitmapFactory.decodeStream(input, null, options);
            if (pixels == null) throw new IOException();
            try {
                if (pixels.getWidth() != size || pixels.getHeight() != size) throw new IOException();
                // FVU1 V=0 is the first JPEG row. Bitmap upload preserves that row order.
                GLUtils.texImage2D(GLES20.GL_TEXTURE_2D, 0, pixels, 0);
            } finally { pixels.recycle(); }
        }
        GLES20.glGenerateMipmap(GLES20.GL_TEXTURE_2D);
        GLES20.glGenBuffers(1, name, 0);
        uvBuffer = name[0];
        GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, uvBuffer);
        GLES20.glBufferData(GLES20.GL_ARRAY_BUFFER, coordinates.remaining(), coordinates, GLES20.GL_STATIC_DRAW);
        textured = link(true);
        texturedTransform = GLES20.glGetUniformLocation(textured, "camera");
        int sampler = GLES20.glGetUniformLocation(textured, "atlas");
        GLES20.glUseProgram(textured);
        GLES20.glUniform1i(sampler, 0);
        if (texture == 0 || uvBuffer == 0 || texturedTransform < 0 || sampler < 0
                || GLES20.glGetError() != GLES20.GL_NO_ERROR) throw new IOException();
    }

    // The panoramic sky is optional. Only shade pixels beyond the last
    // building, with no camera translation and no scene or marker depth writes.
    private void prepareSky() {
        if (textured == 0) return;
        try {
            BitmapFactory.Options options = new BitmapFactory.Options();
            options.inJustDecodeBounds = true;
            try (InputStream stream = getContext().getAssets().open("sky.jpg")) {
                BitmapFactory.decodeStream(stream, null, options);
            }
            if (options.outWidth != 2048 || options.outHeight != 1024
                    || !"image/jpeg".equals(options.outMimeType)) return;
            options.inScaled = false;
            options.inJustDecodeBounds = false;
            options.inSampleSize = atlasSize() >= 4096 ? 1 : 2;
            try (InputStream stream = getContext().getAssets().open("sky.jpg")) {
                Bitmap bitmap = BitmapFactory.decodeStream(stream, null, options);
                if (bitmap == null) return;
                try {
                    int[] name = new int[1];
                    GLES20.glGenTextures(1, name, 0);
                    skyTexture = name[0];
                    if (skyTexture == 0) throw new IOException();
                    GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, skyTexture);
                    GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_WRAP_T, GLES20.GL_CLAMP_TO_EDGE);
                    GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_LINEAR);
                    GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, GLES20.GL_TEXTURE_MAG_FILTER, GLES20.GL_LINEAR);
                    GLUtils.texImage2D(GLES20.GL_TEXTURE_2D, 0, bitmap, 0);
                } finally { bitmap.recycle(); }
            }
            int position = shader(GLES20.GL_VERTEX_SHADER,
                    "attribute vec2 point; uniform mat4 camera; varying mediump vec3 ray;"
                    + "void main(){ vec3 x=vec3(camera[0].x,camera[1].x,camera[2].x);"
                    + "vec3 y=vec3(camera[0].y,camera[1].y,camera[2].y);"
                    + "vec3 z=vec3(camera[0].w,camera[1].w,camera[2].w);"
                    + "ray=normalize(z)+length(z)*(point.x*x/dot(x,x)+point.y*y/dot(y,y));"
                    + "gl_Position=vec4(point,1.,1.); }");
            int color = shader(GLES20.GL_FRAGMENT_SHADER,
                    "precision mediump float; varying mediump vec3 ray; uniform sampler2D dome;"
                    + "void main(){ vec3 d=normalize(ray);"
                    + "vec2 st=vec2(0.5+atan(d.x,d.y)*0.15915494,0.5-asin(clamp(d.z,-1.,1.))*0.31830989);"
                    + "gl_FragColor=texture2D(dome,st); }");
            skyProgram = bind(position, color, false);
            skyMatrix = GLES20.glGetUniformLocation(skyProgram, "camera");
            int sampler = GLES20.glGetUniformLocation(skyProgram, "dome");
            if (skyMatrix < 0 || sampler < 0) throw new IOException();
            GLES20.glUseProgram(skyProgram);
            GLES20.glUniform1i(sampler, 0);
            if (GLES20.glGetError() != GLES20.GL_NO_ERROR) throw new IOException();
        } catch (Exception | OutOfMemoryError unavailable) {
            discardSky();
        } finally {
            GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, texture);
        }
    }

    private void discardSky() {
        if (skyTexture != 0) GLES20.glDeleteTextures(1, new int[]{skyTexture}, 0);
        if (skyProgram != 0) GLES20.glDeleteProgram(skyProgram);
        skyTexture = skyProgram = 0;
        for (int i = 0; i < 8 && GLES20.glGetError() != GLES20.GL_NO_ERROR; i++) { /* optional sky */ }
    }

    private void drawSky(float[] camera) {
        if (skyProgram == 0 || camera[11] == 0) return;
        GLES20.glUseProgram(skyProgram);
        GLES20.glUniformMatrix4fv(skyMatrix, 1, false, camera, 0);
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, skyTexture);
        GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, 0);
        GLES20.glDisableVertexAttribArray(1);
        GLES20.glDisableVertexAttribArray(2);
        GLES20.glVertexAttribPointer(0, 2, GLES20.GL_BYTE, false, 0, skyCorners);
        GLES20.glDepthMask(false);
        GLES20.glDrawArrays(GLES20.GL_TRIANGLES, 0, 3);
        GLES20.glDepthMask(true);
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, texture);
        if (GLES20.glGetError() != GLES20.GL_NO_ERROR) discardSky();
    }

    private void plain() {
        discardSky();
        GLES20.glUseProgram(program);
        GLES20.glDisableVertexAttribArray(2);
        if (textured != 0) GLES20.glDeleteProgram(textured);
        if (texture != 0) GLES20.glDeleteTextures(1, new int[]{texture}, 0);
        if (uvBuffer != 0) GLES20.glDeleteBuffers(1, new int[]{uvBuffer}, 0);
        textured = texture = uvBuffer = 0;
        for (int i = 0; i < 8 && GLES20.glGetError() != GLES20.GL_NO_ERROR; i++) { /* optional resources */ }
    }

    private void optionalMaterials() {
        try (InputStream uv = getContext().getAssets().open("limassol.fvu")) {
            int size = atlasSize();
            if (size == 0) return;
            ByteBuffer coordinates = LimassolGeometry.coordinates(uv, vertices);
            for (; size >= 2048; size /= 2) {
                try {
                    loadAtlas(size, coordinates);
                    return;
                } catch (Exception | OutOfMemoryError unavailable) { plain(); }
            }
        } catch (Exception | OutOfMemoryError unavailable) { plain(); }
    }

    @Override public void onSurfaceCreated(GL10 unused, EGLConfig config) {
        ready = false;
        vertices = 0;
        skyProgram = skyTexture = 0;
        texture = uvBuffer = textured = 0;
        try (InputStream input = getContext().getAssets().open("limassol.fvw")) {
            ByteBuffer data = LimassolGeometry.read(input);
            program = link(false);
            int[] result = new int[1];
            transform = GLES20.glGetUniformLocation(program, "camera");
            if (transform < 0) throw new IllegalStateException();
            GLES20.glGenBuffers(1, result, 0);
            buffer = result[0];
            GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, buffer);
            GLES20.glBufferData(GLES20.GL_ARRAY_BUFFER, data.remaining(), data, GLES20.GL_STATIC_DRAW);
            GLES20.glDisable(GLES20.GL_CULL_FACE);
            GLES20.glEnable(GLES20.GL_DEPTH_TEST);
            GLES20.glDepthFunc(GLES20.GL_LEQUAL);
            GLES20.glClearColor(.76f, .815f, .85f, 1);
            if (GLES20.glGetError() != GLES20.GL_NO_ERROR) throw new IllegalStateException();
            vertices = data.remaining() / LimassolGeometry.STRIDE;
            optionalMaterials();
            prepareSky();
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
        boolean mapped = textured != 0;
        GLES20.glUseProgram(mapped ? textured : program);
        GLES20.glUniformMatrix4fv(mapped ? texturedTransform : transform, 1, false, camera, 0);
        GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, buffer);
        GLES20.glEnableVertexAttribArray(0);
        GLES20.glEnableVertexAttribArray(1);
        GLES20.glVertexAttribPointer(0, 3, GLES20.GL_FLOAT, false, LimassolGeometry.STRIDE, 0);
        GLES20.glVertexAttribPointer(1, 4, GLES20.GL_UNSIGNED_BYTE, true, LimassolGeometry.STRIDE, 12);
        if (mapped) {
            GLES20.glBindBuffer(GLES20.GL_ARRAY_BUFFER, uvBuffer);
            GLES20.glEnableVertexAttribArray(2);
            GLES20.glVertexAttribPointer(2, 2, GLES20.GL_UNSIGNED_SHORT, true, LimassolGeometry.UV_STRIDE, 0);
        }
        GLES20.glDrawArrays(GLES20.GL_TRIANGLES, 0, vertices);
        if (!ready) {
            int error = GLES20.glGetError();
            if (error != GLES20.GL_NO_ERROR && mapped) {
                plain();
                requestRender();
                return;
            }
            ready = true;
            if (error == GLES20.GL_NO_ERROR) post(loaded);
            else post(failed);
        }
        if (mapped) drawSky(camera);
    }
}
