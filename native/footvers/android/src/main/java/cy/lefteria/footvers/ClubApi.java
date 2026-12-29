package cy.lefteria.footvers;

import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.Set;
import java.util.List;
import java.util.UUID;

import javax.net.ssl.HttpsURLConnection;

/** Audience and publishing decisions remain in the club OS. */
final class ClubApi {
    static final String CLUB_ID = "lefteria_fc";
    static final String AUTH = "/api/mobile/footvers";
    static final String SOCIAL = "/api/mobile/fan-community/social";
    static final String PROFILE = "/api/mobile/fan-community/profile";
    static final String NETWORK = "/api/mobile/fan-community/network";
    static JSONObject settings() throws Exception { return json(AUTH + "/settings", "GET", null, null); }
    static void require(String setting) throws Exception {
        if (!settings().getBoolean(setting)) throw new Denied();
    }
    static final class Changed extends IOException {}
    static final class InputError extends IOException {}
    static final class Limited extends IOException {}
    static final class SessionExpired extends IOException {}
    static final class Denied extends IOException {}
    enum ReportReason {
        CHILD_SAFETY("child_safety", "Κίνδυνος για παιδί"),
        VIOLENCE("violence", "Βία ή απειλές"),
        HARASSMENT("harassment", "Παρενόχληση ή εκφοβισμός"),
        HATE("hate", "Ρητορική μίσους"),
        SEXUAL("sexual", "Σεξουαλικό περιεχόμενο"),
        SPAM("spam", "Ανεπιθύμητο ή παραπλανητικό περιεχόμενο");

        final String code, label;
        ReportReason(String code, String label) { this.code = code; this.label = label; }
    }
    enum ReportResult { ACCEPTED, STALE, UNCONFIRMED }
    static final class Card extends FeedPolicy.MediaPosition {
        String id, headline, body, cover, authorId, videoPath;
        int revision;
        boolean shareable, photosUnavailable;
        FeedPolicy.Post post;

        String image() {
            return slots.length == 0 ? cover : SOCIAL + "/posts/" + id + "/images/" + slots[photo];
        }
        long likes;
        boolean liked;
        boolean member;
        boolean own, regularPost;
        String audience;

        // social() has already checked publication. Owners may join their own discussion.
        boolean discussion() {
            return member && regularPost && revision > 0 && ("public".equals(audience)
                    || "friends".equals(audience) || "followers".equals(audience));
        }
        boolean clip() { return DiscoveryPolicy.clip(post, videoPath, slots.length, photosUnavailable); }
        boolean reportable() { return !own && discussion(); }
    }
    static final class Page {
        final List<Card> items = new ArrayList<>();
        boolean partial;
        JSONObject settings;
        String clubName;
        int next = -1;
    }

    private static byte[] read(String path, String method, JSONObject input, String token, boolean image) throws Exception {
        return transfer(path, method, input, token, image, false, null);
    }

    static byte[] transfer(String path, String method, JSONObject input, String token,
                           boolean image, boolean movie, NativeMedia.Upload upload) throws Exception {
        return transfer(path, method, input, token, image, movie, upload, null, null);
    }

    static JSONObject world(String operation, JSONObject body, String token, WorldCatalog.Clock clock) throws Exception {
        byte[] response = transfer(WorldCatalog.PATH + operation, body == null ? "GET" : "POST", body,
                token, false, false, null, null, clock);
        return new JSONObject(new String(response, StandardCharsets.UTF_8));
    }

    static JSONObject profilePage(UUID member, JSONObject change, String token, WorldCatalog.Clock clock)
            throws Exception {
        if (member != null && change != null) throw new Denied();
        String path = AUTH + "/profile-page" + (member == null ? "" : "?member_id=" + member);
        byte[] response = transfer(path, change == null ? "GET" : "PUT", change, token,
                false, false, null, null, clock);
        return new JSONObject(new String(response, StandardCharsets.UTF_8));
    }

    static JSONObject subscriptionOrders(SubscriptionOrderPolicy.Change change, String token, WorldCatalog.Clock clock)
            throws Exception {
        if (token == null || token.isEmpty()) throw new Denied();
        JSONObject body = change == null ? null : new JSONObject()
                .put("action", change.action).put("order_id", change.id).put("status", change.status)
                .put("plan_id", change.terms.id).put("revision", change.terms.revision)
                .put("amount_cents", change.terms.cents).put("duration_days", change.terms.days).put("method", change.method);
        byte[] response = transfer(AUTH + "/subscription-orders", body == null ? "GET" : "PUT", body, token,
                false, false, null, null, clock);
        return new JSONObject(new String(response, StandardCharsets.UTF_8));
    }

    static JSONObject subscriptionPlans(SubscriptionPlanPolicy.Plan choice, String token) throws Exception {
        if (token == null || token.isEmpty()) throw new Denied();
        JSONObject body = choice == null ? null : new JSONObject()
                .put("plan_id", choice.id).put("revision", choice.revision).put("interested", !choice.interested);
        return json(AUTH + "/subscription-plans", body == null ? "GET" : "PUT", body, token);
    }

    /** A foreground share may end while its request is still connecting. */
    static final class LocationUpload {
        private volatile boolean closed;
        private volatile HttpsURLConnection sending;
        private java.util.function.BooleanSupplier valid;

        void cancel() {
            closed = true;
            HttpsURLConnection current = sending;
            if (current != null) new Thread(() -> {
                try { current.disconnect(); }
                catch (RuntimeException ignored) { /* The sender also checks cancellation before writing. */ }
            }, "FootVersDisconnect").start();
        }

        private void check() throws IOException {
            if (closed || valid == null || !valid.getAsBoolean()) throw new IOException();
        }

        void send(JSONObject sample, String token, java.util.function.BooleanSupplier stillValid) throws Exception {
            valid = stillValid;
            try {
                byte[] data = transfer(WorldCatalog.PATH + "/presence/update", "POST", sample, token,
                        false, false, null, this, null);
                if (!Boolean.TRUE.equals(new JSONObject(new String(data, StandardCharsets.UTF_8)).opt("updated")))
                    throw new Changed();
            } finally { valid = null; }
        }
    }

    private static byte[] transfer(String path, String method, JSONObject input, String token,
                                   boolean image, boolean movie, NativeMedia.Upload upload,
                                   LocationUpload fix, WorldCatalog.Clock clock) throws Exception {
        return transfer(path, method, input, token, image, movie, upload, fix, clock, null);
    }

    static void submitScan(WorldScans.Payload frames, String token) throws Exception {
        byte[] receipt = transfer(WorldCatalog.PATH + "/scans", "POST", null, token,
                false, false, null, null, null, frames);
        if (!Boolean.TRUE.equals(new JSONObject(new String(receipt, StandardCharsets.UTF_8)).opt("updated")))
            throw new Changed();
    }

    private static byte[] transfer(String path, String method, JSONObject input, String token,
                                   boolean image, boolean movie, NativeMedia.Upload upload,
                                   LocationUpload fix, WorldCatalog.Clock clock, WorldScans.Payload scan) throws Exception {
        if (BuildConfig.ORIGIN.equals(BuildConfig.ISSUER) || BuildConfig.ORIGIN.endsWith(".invalid")
                || BuildConfig.ISSUER.endsWith(".invalid")) throw new IOException();
        URI uri = URI.create(path.startsWith("/") ? BuildConfig.ORIGIN + path : path);
        if (!"https".equals(uri.getScheme()) || !(BuildConfig.ORIGIN.equals("https://" + uri.getRawAuthority()))
                || uri.getRawFragment() != null || uri.getHost() == null ||
                (token != null && !uri.getRawPath().startsWith("/api/mobile/"))) throw new IOException();
        HttpsURLConnection http = (HttpsURLConnection) uri.toURL().openConnection();
        try {
            if (fix != null) { fix.sending = http; fix.check(); }
            http.setInstanceFollowRedirects(false);
            http.setRequestMethod(method);
            http.setUseCaches(false);
            boolean plans = path.equals(AUTH + "/subscription-plans") || path.equals(AUTH + "/subscription-orders");
            if (plans) http.setRequestProperty("Cache-Control", "no-store, no-cache");
            // A data-only FCM wakeup must revalidate consent within its short execution window.
            boolean brief = plans || path.equals(AUTH + "/alerts") || path.equals(WorldCatalog.PATH + "/sponsored")
                    || path.equals(WorldCatalog.PATH + "/interaction");
            http.setConnectTimeout(brief ? 3_000 : fix == null ? 12_000 : 5_000);
            http.setReadTimeout(brief ? 4_000 : fix == null ? 15_000 : 7_000);
            http.setRequestProperty("Accept", image ? "image/jpeg, image/png, image/webp" : "application/json");
            if (token != null) http.setRequestProperty("Authorization", "Bearer " + token);
            if (movie) http.setRequestProperty("Accept", "video/mp4");
            if (upload != null) upload.write(http);
            if (scan != null) scan.write(http);
            if (input != null) {
                http.setRequestProperty("Content-Type", "application/json");
                http.setDoOutput(true);
                byte[] payload = input.toString().getBytes(StandardCharsets.UTF_8);
                http.setFixedLengthStreamingMode(payload.length);
                try (OutputStream output = http.getOutputStream()) {
                    if (fix != null) fix.check();
                    output.write(payload);
                }
            }
            int status = http.getResponseCode();
            if (clock != null) clock.receive(http.getDate());
            if (status == 401 && token != null) throw new SessionExpired();
            if (status == 403 || status == 404 && (path.startsWith(AUTH + "/profile-page")
                    || path.equals(AUTH + "/pages"))) throw new Denied();
            boolean comment = token != null && path.startsWith(SOCIAL + "/posts/") && path.contains("/comments");
            if (status == 404 && (comment || path.startsWith(SOCIAL + "/activity/thread")
                    || path.startsWith(NETWORK + "/members/") && path.contains("/messages")
                    || path.startsWith(SOCIAL + "/posts/") && "GET".equals(method))) throw new Denied();
            if (status == 409 || (status == 404 && path.startsWith(SOCIAL + "/posts/")
                    && (path.endsWith("/reports") || path.endsWith("/save") || path.endsWith("/repost"))))
                throw new Changed();
            if (status == 429) throw new Limited();
            if (status == 400 || status == 413 || status == 422) throw new InputError();
            // Only comment withdrawal has an empty success receipt. Other DELETEs still require JSON.
            if (comment && "DELETE".equals(method)) {
                if (status != 204) throw new IOException();
                return new byte[0];
            }
            if (status != 200 && !(status == 202 && upload != null && upload.movie) || http.getContentType() == null)
                throw new IOException();
            String mime = http.getContentType().split(";")[0].trim();
            boolean supported = movie ? mime.equals("video/mp4") : image ? mime.equals("image/jpeg") ||
                    (token == null && (mime.equals("image/png") || mime.equals("image/webp")))
                    : mime.equals("application/json");
            int max = plans ? 32_768 : path.equals(AUTH + "/alerts") ? 4_096 : movie ? 26_214_400 : image && token != null ? 1_048_576 : 5_242_880;
            if (!supported || http.getContentLengthLong() > max) throw new IOException();
            try (InputStream stream = http.getInputStream(); ByteArrayOutputStream body = new ByteArrayOutputStream()) {
                byte[] buffer = new byte[8192];
                for (int n; (n = stream.read(buffer)) != -1; ) {
                    if (body.size() + n > max) throw new IOException();
                    body.write(buffer, 0, n);
                }
                return body.toByteArray();
            }
        } finally {
            if (fix != null) fix.sending = null;
            if (scan != null) scan.sending = null;
            http.disconnect();
        }
    }

    static JSONObject json(String path, String method, JSONObject body, String token) throws Exception {
        return new JSONObject(new String(read(path, method, body, token, false), StandardCharsets.UTF_8));
    }
    static JSONObject login(String operation, JSONObject body) throws Exception {
        return json(AUTH + "/" + operation, "POST", body, null);
    }
    static String registration() throws Exception {
        client();
        return CLUB_ID;
    }

    private static final class Client {
        final String name;
        final Set<String> sources = new HashSet<>();

        Client(String name) { this.name = name; }
    }

    private static Client client() throws Exception {
        JSONObject info = json(AUTH + "/clients/android", "GET", null, null);
        if (!"android".equals(info.opt("client_id")) || !CLUB_ID.equals(info.opt("club_id"))
                || !SessionVault.CALLBACK.equals(info.opt("redirect_uri"))
                || !BuildConfig.ISSUER.equals(info.opt("issuer_origin"))
                || !(info.opt("club_name") instanceof String name)
                || name.codePoints().allMatch(c -> Character.isWhitespace(c) || Character.isSpaceChar(c)))
            throw new IOException();
        Client client = new Client(name);
        // These are editorial sources only. Academy cannot stand in for the registered club.
        JSONArray sources = info.getJSONArray("public_organizations");
        for (int i = 0; i < sources.length(); i++) {
            if (!(sources.opt(i) instanceof String source)
                    || !(CLUB_ID.equals(source) || "lefteria_fc_academy".equals(source))
                    || !client.sources.add(source)) throw new IOException();
        }
        if (!client.sources.contains(CLUB_ID)) throw new IOException();
        return client;
    }
    static void logout(String token) throws Exception {
        if (!json("/api/mobile/auth/training-session/logout", "POST", null, token).getBoolean("revoked"))
            throw new IOException();
    }
    static final class AlertChoices {
        final boolean available, messages, meetups;
        final String revision;

        private AlertChoices(JSONObject response) throws Exception {
            // A non-null key identifies the retired browser service.
            available = Boolean.TRUE.equals(response.get("available")) && response.isNull("public_key");
            messages = Boolean.TRUE.equals(response.get("messages"));
            meetups = Boolean.TRUE.equals(response.get("meetups"));
            revision = response.getString("revision");
            if (!(response.get("available") instanceof Boolean) || !(response.get("messages") instanceof Boolean)
                    || !(response.get("meetups") instanceof Boolean)
                    || !Boolean.valueOf(messages || meetups).equals(response.get("subscribed"))
                    || !UUID.fromString(revision).toString().equals(revision)
                    || revision.equals("00000000-0000-0000-0000-000000000000")) throw new IOException();
        }
    }

    static AlertChoices alerts(String session) throws Exception {
        return new AlertChoices(json(AUTH + "/alerts", "GET", null, session));
    }

    static AlertChoices enableAlerts(String session, String registration, String revision,
                                     boolean messages, boolean meetups) throws Exception {
        if (!(messages || meetups) || !registration.matches("[A-Za-z0-9_:-]{32,1800}")) throw new InputError();
        JSONObject input = new JSONObject().put("endpoint", "android:" + registration).put("revision", revision)
                .put("messages", messages).put("meetups", meetups);
        AlertChoices result = new AlertChoices(json(AUTH + "/alerts", "PUT", input, session));
        if (!result.available || result.messages != messages || result.meetups != meetups
                || revision.equals(result.revision)) throw new Changed();
        return result;
    }

    static AlertChoices disableAlerts(String session) throws Exception {
        AlertChoices result = new AlertChoices(json(AUTH + "/alerts", "DELETE", null, session));
        if (result.messages || result.meetups) throw new Changed();
        return result;
    }
    static boolean block(Card card, String token) throws Exception {
        return json("/api/mobile/fan-community/network/members/" + card.authorId + "/relationships",
                "POST", new JSONObject().put("action", "block"), token).getBoolean("updated");
    }
    static ReportResult report(Card card, int version, ReportReason reason, String token) throws Exception {
        if (token == null || token.isEmpty() || !card.reportable() || version != card.revision) throw new Denied();
        try {
            JSONObject receipt = json(SOCIAL + "/posts/" + card.id + "/reports", "POST",
                    new JSONObject().put("expected_version", version).put("reason", reason.code), token);
            return Boolean.TRUE.equals(receipt.opt("accepted")) ? ReportResult.ACCEPTED : ReportResult.UNCONFIRMED;
        } catch (Changed stale) {
            return ReportResult.STALE;
        } catch (SessionExpired | Denied | Limited error) {
            throw error;
        } catch (IOException | org.json.JSONException unconfirmed) {
            return ReportResult.UNCONFIRMED;
        }
    }
    static JSONObject like(Card card, String token) throws Exception {
        return json(SOCIAL + "/posts/" + card.id + "/like", "PUT",
                new JSONObject().put("liked", !card.liked), token);
    }

    // Validate the entire public response against the OS registration before
    // adding any card. A different, individually valid source set is still wrong.
    private static JSONObject editorialRules(JSONObject feed, Client registration) throws Exception {
        if (!CLUB_ID.equals(feed.opt("club_id")) || !BuildConfig.ISSUER.equals(feed.opt("issuer_origin"))
                || !BuildConfig.ORIGIN.equals(feed.opt("app_origin"))) throw new IOException();
        JSONArray sources = feed.getJSONArray("public_organizations");
        Set<String> remaining = new HashSet<>(registration.sources);
        for (int i = 0; i < sources.length(); i++) {
            if (!remaining.remove(sources.opt(i))) throw new IOException();
        }
        JSONObject scopes = feed.getJSONObject("mix").getJSONObject("scopes");
        if (!remaining.isEmpty() || scopes.length() != registration.sources.size()) throw new IOException();
        for (String owner : registration.sources) {
            JSONObject weights = scopes.getJSONObject(owner);
            for (String field : new String[]{"club_share", "stories", "photos", "events"}) {
                if (!(weights.opt(field) instanceof Integer value) || value < 0 || value > 10)
                    throw new IOException();
            }
        }
        return scopes;
    }

    static Page news() throws Exception {
        Client registration = client();
        JSONObject feed = json("/app/fan-feed.json", "GET", null, null);
        JSONObject scopes = editorialRules(feed, registration);
        Page page = new Page();
        page.clubName = registration.name;
        if (!(feed.opt("partial") instanceof Boolean partial)) throw new IOException();
        page.partial = partial;
        JSONArray items = feed.getJSONArray("items");
        for (int i = 0; i < items.length(); i++) {
            JSONObject item = items.getJSONObject(i);
            String owner = item.getString("owner"), kind = item.getString("kind");
            if (!registration.sources.contains(owner)) throw new IOException();
            String channel = switch (kind) {
                case "story", "announcement" -> "stories";
                case "photo" -> "photos";
                case "event" -> "events";
                default -> null;
            };
            JSONObject rules = scopes.getJSONObject(owner);
            if (channel == null || rules.getInt("club_share") <= 0 || rules.getInt(channel) <= 0)
                throw new IOException();
            Card card = new Card();
            card.id = owner + ":" + kind + ":" + item.getString("id");
            card.headline = item.getString("title");
            card.body = item.isNull("summary") ? "" : item.getString("summary");
            card.cover = item.isNull("image") ? null : item.getString("image");
            page.items.add(card);
        }
        return page;
    }

    static Page social(int tab, int offset, String token) throws Exception {
        return social(tab, offset, token, null, null);
    }

    static Page social(int tab, int offset, String token, String tag, UUID author) throws Exception {
        if (token == null || token.isEmpty() || (tab == FeedPolicy.TAG) != (tag != null)
                || tag != null && !tag.equals(DiscoveryPolicy.tag(tag))
                || author != null && tab != FeedPolicy.FOR_YOU) throw new Denied();
        String view = FeedPolicy.view(tab);
        FeedPolicy.next(offset, 0, null);
        String query = tag != null ? "&tag=" + android.net.Uri.encode(tag) : author == null ? "" : "&author=" + author;
        JSONObject feed = json(SOCIAL + "/feed?view=" + view + "&offset=" + offset + query, "GET", null, token);
        Page page = new Page();
        JSONArray items = feed.getJSONArray("items");
        page.next = FeedPolicy.next(offset, items.length(), feed.isNull("next_offset") ? null : feed.get("next_offset"));
        for (int i = 0; i < items.length(); i++) {
            Card card = socialCard(items.getJSONObject(i));
            if (!card.post.belongs(tab) || author != null && !DiscoveryPolicy.author(card.post, author))
                throw new Changed();
            card.sourceOffset = offset;
            page.items.add(card);
        }
        return page;
    }

    static Card current(String post, int revision, String token) throws Exception {
        if (token == null || token.isEmpty()) throw new Denied();
        Card reply = socialCard(json(SOCIAL + "/posts/" + PostComments.uuid(post), "GET", null, token));
        if (!reply.post.regular || !reply.id.equals(post) || reply.revision != revision) throw new Changed();
        return reply;
    }

    static Card currentClip(Card selected, String token) throws Exception {
        Card reply = current(selected.id, selected.revision, token);
        if (!reply.clip() || !selected.post.sameRevision(reply.post)
                || !reply.videoPath.equals(selected.videoPath)) throw new Changed();
        reply.retainPosition(selected);
        return reply;
    }

    static Card mark(FeedPolicy.Post post, FeedPolicy.Mark mark, boolean enable, boolean posts, String token)
            throws Exception {
        if (token == null || token.isEmpty() || !post.allows(mark, enable, posts)) throw new Denied();
        JSONObject body = new JSONObject().put("expected_revision", post.revision).put("enabled", enable);
        JSONObject result = json(SOCIAL + "/posts/" + post.id + "/" + mark.path, "PUT", body, token);
        final Card reply;
        try { reply = socialCard(result); }
        catch (Exception malformed) { throw new Changed(); }
        if (!post.confirms(reply.post, mark, enable)) throw new Changed();
        return reply;
    }

    static Card businessPost(JSONObject item, boolean owned) throws Exception {
        Card card = socialCard(item);
        if (!card.discussion() || card.photosUnavailable || !"public".equals(card.audience) || card.own != owned ||
                !PostComments.uuid(item.get("id")).toString().equals(card.id)) throw new Denied();
        return card;
    }

    private static Card socialCard(JSONObject item) throws Exception {
        if (!"published".equals(item.opt("state")) || (item.has("is_story") && !Boolean.FALSE.equals(item.opt("is_story")))
                || !(item.opt("revision") instanceof Integer version) || version < 1
                || !(item.opt("own") instanceof Boolean owner)) throw new IOException();
        Card card = new Card();
        card.member = true;
        card.id = PostComments.uuid(item.get("id")).toString();
        JSONObject author = item.getJSONObject("author");
        card.headline = author.getString("display_name");
        card.own = owner;
        // Older feeds can omit story metadata. Keep reading them but require
        // explicit booleans and an exact version before offering reporting.
        card.regularPost = Boolean.FALSE.equals(item.opt("is_story"));
        String member = author.isNull("member_id") ? null : PostComments.uuid(author.get("member_id")).toString();
        if (!card.own) card.authorId = member;
        card.body = item.getString("body");
        card.revision = version;
        JSONObject signals = item.optJSONObject("signals");
        card.audience = item.getString("audience");
        if (!"public".equals(card.audience) && !"friends".equals(card.audience)
                && !"followers".equals(card.audience)) throw new Denied();
        card.post = new FeedPolicy.Post(card.id, version, card.regularPost, owner, card.audience, member,
                signals == null ? null : signals.opt("saved"), signals == null ? null : signals.opt("reposted"),
                signals == null ? null : signals.opt("can_repost"));
        card.shareable = "public".equals(card.audience) && signals != null && Boolean.TRUE.equals(signals.opt("can_share"));
        card.likes = item.getLong("likes_count");
        card.liked = item.getBoolean("liked");
        String base = SOCIAL + "/posts/" + card.id;
        JSONArray images = item.optJSONArray("images");
        JSONObject video = item.optJSONObject("video");
        if (images == null || images.length() > 4) {
            card.photosUnavailable = true;
        } else if (images.length() > 0) {
            Object[] slots = new Object[images.length()];
            for (int i = 0; i < slots.length; i++) slots[i] = images.get(i);
            card.slots = FeedPolicy.gallery(slots, card.post.regular, !item.isNull("video"));
            if (card.slots.length > 0) card.cover = card.image();
            else card.photosUnavailable = true;
        } else if (video != null && "ready".equals(video.getString("state"))) {
            String movie = base + "/video/" + PostComments.uuid(video.get("id"));
            card.cover = movie + "/thumbnail";
            card.videoPath = movie + "/content";
        }
        return card;
    }

    static Bitmap cover(String path, String token) throws Exception {
        byte[] bytes = read(path, "GET", null, token, true);
        BitmapFactory.Options options = new BitmapFactory.Options();
        options.inJustDecodeBounds = true;
        BitmapFactory.decodeByteArray(bytes, 0, bytes.length, options);
        int size = Math.max(options.outHeight, options.outWidth);
        if (size <= 0 || size > 16_384) throw new IOException();
        options.inSampleSize = 1;
        while (size / options.inSampleSize > 1440) options.inSampleSize *= 2;
        options.inJustDecodeBounds = false;
        return BitmapFactory.decodeByteArray(bytes, 0, bytes.length, options);
    }
}
