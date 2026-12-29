package cy.lefteria.footvers;

import android.content.ContentResolver;
import android.content.Context;
import android.media.MediaMetadataRetriever;
import android.net.Uri;
import org.json.JSONObject;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.util.UUID;

import javax.net.ssl.HttpsURLConnection;

/** Media never leaves the OS through a URL intent. The picker grants access to one document. */
final class NativeMedia {
    private static boolean prepared;

    // Run once before either activity can start a picker or playback.
    static synchronized void prepare(Context context) {
        if (prepared) return;
        File[] orphaned = context.getCacheDir().listFiles((dir, name) ->
                name.startsWith("fv-") && (name.endsWith(".mp4") || name.endsWith(".upload")));
        if (orphaned != null) for (File file : orphaned) if (file.isFile()) file.delete();
        prepared = true;
    }

    static boolean videosAllowed(String token) throws Exception {
        JSONObject reply = ClubApi.json(ClubApi.SOCIAL + "/capabilities", "GET", null, token);
        return reply.getBoolean("video_upload_enabled") && reply.getInt("max_video_bytes") == 52_428_800
                && reply.getInt("max_video_seconds") == 60;
    }

    static final class Upload {
        final File source;
        final boolean movie;
        final String mime;
        final UUID id = UUID.randomUUID();

        private Upload(File source, String mime, boolean movie) {
            this.source = source; this.mime = mime; this.movie = movie;
        }
        void discard() { source.delete(); }

        void write(HttpsURLConnection http) throws Exception {
            String boundary = "FootVers-" + id;
            String name = mime.equals("image/jpeg") ? "image.jpg" : mime.equals("image/png") ? "image.png" : "image.webp";
            byte[] header = movie ? new byte[0] : ("--" + boundary +
                    "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"" + name +
                    "\"\r\nContent-Type: " + mime + "\r\n\r\n").getBytes(StandardCharsets.US_ASCII);
            byte[] footer = movie ? new byte[0] : ("\r\n--" + boundary + "--\r\n").getBytes(StandardCharsets.US_ASCII);
            http.setDoOutput(true);
            http.setRequestProperty("Content-Type", movie ? mime : "multipart/form-data; boundary=" + boundary);
            http.setFixedLengthStreamingMode(source.length() + header.length + footer.length);
            try (InputStream input = new FileInputStream(source); OutputStream out = http.getOutputStream()) {
                out.write(header);
                copy(input, out, movie ? 52_428_800 : 5_242_880);
                out.write(footer);
            }
        }

        JSONObject attach(JSONObject draft, String token) throws Exception {
            if (!draft.getBoolean("own") || !draft.isNull("video") || draft.getJSONArray("images").length() != 0 ||
                    !"draft".equals(draft.getString("state")) || !"private".equals(draft.getString("audience")))
                throw new ClubApi.Changed();
            if (movie && !videosAllowed(token)) throw new ClubApi.Denied();
            String path = ClubApi.SOCIAL + "/posts/" + UUID.fromString(draft.getString("id"))
                    + (movie ? "/video/" + id : "/images/1") + "?version=" + draft.getInt("revision");
            byte[] data = ClubApi.transfer(path, movie ? "PUT" : "POST", null, token, false, false, this);
            JSONObject result = new JSONObject(new String(data, StandardCharsets.UTF_8));
            if (!result.getString("id").equals(draft.getString("id")) || !result.getBoolean("own")
                    || !result.getString("audience").equals("private")
                    || (movie ? !id.toString().equals(result.getJSONObject("video").getString("id"))
                              : result.getJSONArray("images").optInt(0) != 1)) throw new IOException();
            return result;
        }
    }

    static Upload select(Context context, Uri uri, boolean allowVideo) throws Exception {
        if (uri == null || !ContentResolver.SCHEME_CONTENT.equals(uri.getScheme())) throw new ClubApi.InputError();
        ContentResolver resolver = context.getContentResolver();
        String mime = resolver.getType(uri);
        if (mime == null) throw new ClubApi.InputError();
        boolean movie = switch (mime) {
            case "image/jpeg", "image/png", "image/webp" -> false;
            case "video/mp4", "video/webm", "video/quicktime" -> true;
            default -> throw new ClubApi.InputError();
        };
        if (movie && !allowVideo) throw new ClubApi.Denied();
        File file = File.createTempFile("fv-", ".upload", context.getCacheDir());
        try {
            try (InputStream in = resolver.openInputStream(uri); OutputStream out = new FileOutputStream(file)) {
                if (in == null) throw new IOException();
                copy(in, out, movie ? 52_428_800 : 5_242_880);
            }
            if (movie) {
                MediaMetadataRetriever metadata = new MediaMetadataRetriever();
                try {
                    metadata.setDataSource(file.getAbsolutePath());
                    long duration = Long.parseLong(metadata.extractMetadata(MediaMetadataRetriever.METADATA_KEY_DURATION));
                    if (duration <= 0 || duration > 60_000) throw new ClubApi.InputError();
                } finally { metadata.release(); }
            }
            return new Upload(file, mime, movie);
        } catch (Exception error) { file.delete(); throw error; }
    }

    private static void copy(InputStream in, OutputStream out, int maximum) throws Exception {
        byte[] buffer = new byte[32_768];
        int total = 0;
        for (int n; (n = in.read(buffer)) != -1; ) {
            if ((total += n) > maximum) throw new ClubApi.InputError();
            out.write(buffer, 0, n);
        }
        if (total == 0) throw new ClubApi.InputError();
    }

    static File playback(Context context, String path, String token) throws Exception {
        if (!path.matches(ClubApi.SOCIAL + "/posts/[a-fA-F0-9-]{36}/video/[a-fA-F0-9-]{36}/content"))
            throw new ClubApi.Denied();
        byte[] data = ClubApi.transfer(path, "GET", null, token, false, true, null);
        if (data.length < 12 || !new String(data, 4, 4, StandardCharsets.US_ASCII).equals("ftyp"))
            throw new IOException();
        File file = File.createTempFile("fv-", ".mp4", context.getCacheDir());
        try (FileOutputStream stream = new FileOutputStream(file)) { stream.write(data); }
        catch (Exception error) { file.delete(); throw error; }
        return file;
    }
}
