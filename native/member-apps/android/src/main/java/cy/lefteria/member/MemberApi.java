package cy.lefteria.member;

import org.json.JSONArray;
import org.json.JSONObject;
import java.io.*;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import javax.net.ssl.HttpsURLConnection;

/** Both apps use the same OS API. The OS credential is never sent to the school. */
final class MemberApi {
    static final String AUTH = "/api/mobile/auth/", PX = "/api/playerx/", HUB = "/api/mobile/hub/";
    static final class ChannelSignIn extends IOException {}
    static final class Failure extends IOException {
        final int status;
        Failure(int status) { this.status = status; }
    }

    static JSONObject object(Object... fields) {
        JSONObject value = new JSONObject();
        try {
            for (int i = 0; i < fields.length; i += 2) value.put((String)fields[i], fields[i+1]);
        } catch (Exception e) { throw new IllegalArgumentException(); }
        return value;
    }

    static JSONArray array(JSONObject obj, String key) {
        JSONArray value = obj.optJSONArray(key);
        if (value == null) throw new IllegalStateException();
        return value;
    }

    static String value(JSONObject obj, String key) {
        return obj.isNull(key) ? "" : obj.optString(key, "");
    }

    static String require(JSONObject obj, String key) {
        String text = value(obj, key);
        if (text.trim().isEmpty()) throw new IllegalStateException();
        return text;
    }

    // Strict values for the portable club models. In particular a JSON boolean must
    // never be accepted as a number, nor a number as a player identifier.
    static java.util.Map<String,Object> fields(JSONObject row) {
        java.util.Map<String,Object> result = new java.util.LinkedHashMap<>();
        java.util.Iterator<String> keys = row.keys();
        while(keys.hasNext()) {
            String key=keys.next();
            result.put(key,plain(row.opt(key)));
        }
        return result;
    }
    private static Object plain(Object value) {
        if (value == JSONObject.NULL) return null;
        if (value instanceof JSONObject row) return fields(row);
        if (value instanceof JSONArray list) {
            java.util.List<Object> values=new java.util.ArrayList<>();
            for (int i=0;i<list.length();i++) values.add(plain(list.opt(i)));
            return values;
        }
        return value;
    }

    static JSONObject send(String method, String path, JSONObject body, String bearer) throws Exception {
        byte[] response=exchange(method,path,body,bearer,"application/json",false);
        String json = new String(response, StandardCharsets.UTF_8);
        // Only this collection has a top-level array. Other member endpoints must return an object.
        if ("GET".equals(method) && path.startsWith("/api/mobile/polls?organization_id="))
            return object("polls",new JSONArray(json));
        return new JSONObject(json);
    }

    /** A home glance must not consume lesson, assessment or day-six notices. */
    static JSONObject schoolPreview(String bearer) throws Exception {
        if (!BuildConfig.PLAYER_X || bearer==null) throw new SecurityException();
        byte[] response=exchange("POST",HUB+"training-delivery",object("operation","read"),bearer,"application/json",true);
        return new JSONObject(new String(response, StandardCharsets.UTF_8));
    }

    static byte[] receipt(ClubFinance.Fee paid,String bearer) throws Exception {
        if (BuildConfig.PLAYER_X || bearer==null) throw new SecurityException();
        byte[] pdf=exchange("GET",paid.receipt(),null,bearer,"application/pdf",false);
        if (!ClubFinance.pdf(pdf)) throw new IOException();
        return pdf;
    }

    /** The server can require fresh sign-in specifically for private chat and player channels. */
    private static boolean needsChannelLogin(HttpsURLConnection http) {
        try (InputStream input=http.getErrorStream(); ByteArrayOutputStream body=new ByteArrayOutputStream()) {
            if (input==null || http.getContentLengthLong()>8192) return false;
            byte[] chunk=new byte[1024];
            for (int n; (n=input.read(chunk))!=-1;) {
                if (body.size()+n>8192) return false;
                body.write(chunk,0,n);
            }
            JSONObject error=new JSONObject(new String(body.toByteArray(),StandardCharsets.UTF_8));
            return "communication_session_required".equals(error.opt("code"));
        } catch (Exception unknown) { return false; }
    }

    private static byte[] exchange(String method, String path, JSONObject body, String bearer,String media,boolean preview) throws Exception {
        if (!path.startsWith("/api/") || path.contains("..") || path.contains("#")) throw new SecurityException();
        URI uri = URI.create(BuildConfig.CLUB + path);
        if (!("https://" + uri.getRawAuthority()).equals(BuildConfig.CLUB) ||
                uri.getHost().endsWith(".invalid")) throw new SecurityException();
        HttpsURLConnection http = (HttpsURLConnection)uri.toURL().openConnection();
        try {
            http.setInstanceFollowRedirects(false);
            http.setUseCaches(false);
            http.setConnectTimeout(10_000);
            http.setReadTimeout(15_000);
            http.setRequestMethod(method);
            http.setRequestProperty("Accept", media);
            http.setRequestProperty("Cache-Control", "no-store");
            if (bearer != null) http.setRequestProperty("Authorization", "Bearer " + bearer);
            if (body != null) {
                if (!preview && path.equals(HUB + "training-delivery")) {
                    http.setRequestProperty("X-Lefteria-Lesson-Notice", "3");
                    if ("submit".equals(body.optString("operation")))
                        http.setRequestProperty("X-Lefteria-Assessment-Feedback", "1");
                }
                byte[] bytes = body.toString().getBytes(StandardCharsets.UTF_8);
                http.setRequestProperty("Content-Type", "application/json");
                http.setDoOutput(true);
                http.setFixedLengthStreamingMode(bytes.length);
                try (OutputStream out = http.getOutputStream()) { out.write(bytes); }
            } else if (method.equals("POST")) {
                http.setDoOutput(true);
                http.setFixedLengthStreamingMode(0);
                http.getOutputStream().close();
            }
            int status = http.getResponseCode();
            if (status==403 && (path.startsWith("/api/mobile/private/") ||
                    path.startsWith("/api/mobile/chat/groups/") && path.contains("/messages?channel=players"))
                    && needsChannelLogin(http))
                throw new ChannelSignIn();
            if (status != 200) throw new Failure(status);
            if (http.getContentType() == null ||
                !media.equalsIgnoreCase(http.getContentType().split(";")[0].trim()) || http.getContentLengthLong()>2_000_000) throw new IOException();
            try (InputStream in = http.getInputStream(); ByteArrayOutputStream data = new ByteArrayOutputStream()) {
                byte[] buffer = new byte[8192];
                for (int n; (n = in.read(buffer)) != -1;) {
                    if (data.size() + n > 2_000_000) throw new IOException();
                    data.write(buffer, 0, n);
                }
                return data.toByteArray();
            }
        } finally { http.disconnect(); }
    }
}
