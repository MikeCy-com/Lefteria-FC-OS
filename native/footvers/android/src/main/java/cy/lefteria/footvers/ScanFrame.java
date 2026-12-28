package cy.lefteria.footvers;

import java.io.ByteArrayOutputStream;
import java.io.IOException;

/** Limits shared by the picker, JPEG encoder and multipart-independent JSON writer. */
final class ScanFrame {
    static final int MAX_BYTES = 3 * 1024 * 1024;
    final int scaledWidth, scaledHeight, width, height;

    ScanFrame(int w, int h) throws IOException {
        width = w >= h ? 3840 : 2160;
        height = w >= h ? 2160 : 3840;
        if (w < width || h < height || w > 16384 || h > 16384 || (long) w * h > 100_000_000L)
            throw new IOException();
        double ratio = Math.max(width / (double) w, height / (double) h);
        scaledWidth = Math.max(width, (int) Math.round(w * ratio));
        scaledHeight = Math.max(height, (int) Math.round(h * ratio));
        if ((long) scaledWidth * scaledHeight > 16_000_000L) throw new IOException();
    }

    private static int u16(byte[] data, int index) {
        return ((data[index] & 255) << 8) | (data[index + 1] & 255);
    }

    /** Retain only encoded image data from a freshly compressed baseline JPEG.
     * Remove even the encoder's optional APP and COM segments, including ICC.
     */
    byte[] clean(byte[] data) throws IOException {
        if (data.length < 4 || u16(data, 0) != 0xffd8) throw new IOException();
        ByteArrayOutputStream image = new ByteArrayOutputStream(data.length);
        image.write(data, 0, 2);
        int start = 2;
        boolean size = false;
        while (start + 4 <= data.length) {
            if ((data[start] & 255) != 255) throw new IOException();
            int marker = data[start + 1] & 255;
            int length = u16(data, start + 2);
            int next = start + length + 2;
            if (length < 2 || next > data.length) throw new IOException();
            if (marker == 0xc0) {
                if (size || length < 8 || u16(data, start + 5) != height || u16(data, start + 7) != width)
                    throw new IOException();
                size = true;
            }
            if (marker == 0xda) {
                if (!size || next >= data.length - 2 || u16(data, data.length - 2) != 0xffd9) throw new IOException();
                // A baseline scan may contain escaped bytes or restart markers, never metadata.
                for (int i = next; i < data.length - 2; i++) {
                    if ((data[i] & 255) != 255) continue;
                    int code = data[++i] & 255;
                    if (code != 0 && (code < 0xd0 || code > 0xd7)) throw new IOException();
                }
                image.write(data, start, data.length - start);
                return image.toByteArray();
            }
            if (marker != 0xfe && (marker < 0xe0 || marker > 0xef)) {
                if (marker != 0xc0 && marker != 0xdb && marker != 0xc4 && marker != 0xdd)
                    throw new IOException();
                image.write(data, start, next - start);
            }
            start = next;
        }
        throw new IOException();
    }
}
