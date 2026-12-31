package cy.lefteria.footvers;

import java.io.IOException;
import java.text.Normalizer;
import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Objects;
import java.util.concurrent.Callable;
import java.util.UUID;
import java.util.regex.Pattern;

/** Shared, platform-independent checks at the boundaries of private social views. */
final class DiscoveryPolicy {
    private static final Pattern TAG = Pattern.compile("[a-zA-Z0-9_Α-ΡΣ-Ωα-ωΆΈΉΊΌΎΏΪΫάέήίόύώϊϋΐΰ]{1,64}");
    private DiscoveryPolicy() {}

    static String tag(String input) {
        if (input == null || input.length() > 128) return null;
        String cleaned = Normalizer.normalize(input.trim(), Normalizer.Form.NFC);
        if (cleaned.startsWith("#")) cleaned = cleaned.substring(1);
        return TAG.matcher(cleaned).matches() ? fold(cleaned) : null;
    }

    static String fold(String input) {
        return Normalizer.normalize(input, Normalizer.Form.NFC).toLowerCase(Locale.ROOT).replace('ς', 'σ');
    }

    // Local matching only. Always open the original, fully validated hashtag.
    static boolean matchesTopic(String topic, String query) {
        if (query == null || query.trim().isEmpty() || query.trim().equals("#")) return true;
        String key = tag(query);
        return key != null && displayKey(topic).contains(displayKey(key));
    }

    private static String displayKey(String value) {
        return Normalizer.normalize(value, Normalizer.Form.NFD).replaceAll("\\p{M}+", "");
    }

    static List<String> tags(Object[] values, int limit) throws IOException {
        if (values.length > limit) throw new IOException();
        List<String> result = new ArrayList<>();
        for (Object value : values) {
            if (!(value instanceof String text) || !text.equals(tag(text)) || result.contains(text))
                throw new IOException();
            result.add(text);
        }
        return Collections.unmodifiableList(result);
    }

    static final class Interests {
        final int revision;
        final List<String> followed, muted;

        Interests(Object version, Object[] followed, Object[] muted) throws IOException {
            if (!(version instanceof Integer n) || n < 0 || n == 0 && (followed.length > 0 || muted.length > 0))
                throw new IOException();
            revision = n;
            this.followed = tags(followed, 50);
            this.muted = tags(muted, 50);
            if (!Collections.disjoint(this.followed, this.muted)) throw new IOException();
        }

        List<String> suggestions(List<String> trending) {
            if (trending == null) return null;
            List<String> visible = new ArrayList<>(trending);
            visible.removeAll(muted);
            return visible;
        }

        boolean allows(String topic, String action) {
            if (topic == null || !topic.equals(tag(topic)) || revision == Integer.MAX_VALUE) return false;
            return switch (action) {
                case "follow" -> !followed.contains(topic) && followed.size() < 50;
                case "mute" -> !muted.contains(topic) && muted.size() < 50;
                case "clear" -> followed.contains(topic) || muted.contains(topic);
                default -> false;
            };
        }

        boolean confirms(String topic, String action, Interests reply) {
            if (!allows(topic, action) || reply == null || reply.revision != revision + 1) return false;
            List<String> kept = new ArrayList<>(followed), hidden = new ArrayList<>(muted);
            kept.remove(topic);
            hidden.remove(topic);
            if (action.equals("follow")) kept.add(0, topic);
            if (action.equals("mute")) hidden.add(0, topic);
            return kept.equals(reply.followed) && hidden.equals(reply.muted);
        }
    }

    // A hidden card yields an authorized basic projection. The network and author feed make
    // separate decisions about profile visibility and each post's audience.
    static boolean peerProjection(String source, boolean dedicated, boolean visible, int revision, boolean paidUntil) {
        return "private".equals(source) && !paidUntil && revision >= 0
                && dedicated == visible && dedicated == (revision > 0);
    }

    static boolean author(FeedPolicy.Post row, UUID member) {
        return member != null && row != null && row.regular && !row.own && member.toString().equals(row.authorId);
    }

    static boolean clip(FeedPolicy.Post row, String path, int images, boolean unavailable) {
        if (row == null || !row.regular || images != 0 || unavailable || path == null) return false;
        String prefix = "/api/mobile/fan-community/social/posts/" + row.id + "/video/";
        if (!path.startsWith(prefix) || !path.endsWith("/content") || path.length() != prefix.length() + 44)
            return false;
        try {
            String media = path.substring(prefix.length(), prefix.length() + 36);
            if (!row.id.equals(UUID.fromString(row.id).toString()) || new UUID(0, 0).toString().equals(row.id))
                return false;
            UUID id = UUID.fromString(media);
            return media.equals(id.toString()) && !id.equals(new UUID(0, 0));
        } catch (IllegalArgumentException malformed) { return false; }
    }

    static boolean rememberClip(boolean foreground, boolean finishing, boolean hasSelection, int position, int count) {
        return foreground && !finishing && !hasSelection && position >= 0 && position < count;
    }

    static boolean selected(FeedPolicy.Post row, String videoPath, String post, int revision, String expectedPath,
                            String author) {
        return row != null && row.regular && row.id.equals(post) && row.revision == revision
                && videoPath != null && videoPath.equals(expectedPath) && java.util.Objects.equals(row.authorId, author);
    }

    // MediaPlayer reports milliseconds. Keep a short margin before the loop
    // boundary and do the addition for a skip in long arithmetic.
    static int clipSeek(long requested, int duration) {
        if (duration <= 0) return -1;
        return (int) Math.max(0L, Math.min(requested, duration - 100L));
    }

    static String clipTime(int millis) {
        if (millis < 0) return "--:--";
        int seconds = millis / 1_000;
        return seconds / 60 + (seconds % 60 < 10 ? ":0" : ":") + seconds % 60;
    }

    static boolean portraitRail(int width, int height) {
        // Leave the bottom transport and the source picker clear of five full-size controls.
        return width >= 280 && height >= 520 && height > width;
    }

    static boolean scanAgain(int pages, boolean hasNewClip, int next) {
        return pages > 0 && pages < 3 && !hasNewClip && next > 0;
    }

    static boolean sent(long latest, long number, boolean outgoing, boolean attachment, String body, String expected) {
        return latest >= 0 && number > latest && outgoing && !attachment && expected != null
                && !expected.trim().isEmpty() && expected.equals(body);
    }

    /** Only an applied query and page number survive a trip into a conversation. */
    static final class ContactQuery {
        final String text;
        final int offset;
        ContactQuery(String text, int offset) {
            if (text == null || text.length() > 60 || offset < 0 || offset > 10_000 || offset % 20 != 0)
                throw new IllegalArgumentException();
            this.text = text.trim();
            this.offset = offset;
        }

        boolean matches(String edit) { return edit.length() <= 60 && text.equals(edit.trim()); }
        int number() { return 1 + offset / 20; }
        ContactQuery previous() { return offset == 0 ? null : new ContactQuery(text, offset - 20); }
        ContactQuery next() { return offset == 10_000 ? null : new ContactQuery(text, offset + 20); }

        boolean accepts(List<UUID> members, Object next) {
            if (members.size() > 20) return false;
            HashSet<UUID> distinct = new HashSet<>();
            for (UUID member : members)
                if (member == null || member.equals(new UUID(0, 0)) || !distinct.add(member)) return false;
            return next == null || members.size() == 20 && offset < 10_000
                    && (next instanceof Integer || next instanceof Long)
                    && ((Number) next).longValue() == offset + 20;
        }
    }

    enum RecipientCheck { VERIFIED, CHECK_SELECTION, DENIED }

    // Only a validated, partial handle search can justify one other read. A changed
    // identity, a direct profile link or the same query never triggers a fallback.
    static RecipientCheck recipientCheck(Map<UUID, String> handles, boolean more, UUID member,
                                         String handle, ContactQuery selection) {
        if (handle.equals(handles.get(member))) return RecipientCheck.VERIFIED;
        if (!more || handles.size() != 20 || selection == null || handles.containsKey(member)
                || handles.containsValue(handle) || selection.offset == 0 && handle.equalsIgnoreCase(selection.text))
            return RecipientCheck.DENIED;
        return RecipientCheck.CHECK_SELECTION;
    }

    enum Exit { LEAVE, DISCARD, UNCERTAIN }
    static Exit exit(String draft, boolean attempted) {
        return attempted ? Exit.UNCERTAIN : draft.isEmpty() ? Exit.LEAVE : Exit.DISCARD;
    }
    static boolean canNavigate(int origin, int current, boolean active, boolean busy, boolean external) {
        return origin == current && active && !busy && !external;
    }

    // Java String.length and Swift utf16.count measure the same message budget.
    static final int MESSAGE_LIMIT = 1000;

    static boolean messageReady(String draft, boolean optional) {
        return draft.length() <= MESSAGE_LIMIT && (optional || draft.codePoints().anyMatch(c ->
                !Character.isWhitespace(c) && !Character.isSpaceChar(c)));
    }

    private static String messageFold(String text) {
        return Normalizer.normalize(fold(text), Normalizer.Form.NFD).replaceAll("\\p{M}", "");
    }

    static boolean messageMatches(String text, String query) {
        String body = messageFold(text);
        for (String word : messageFold(query).trim().split("\\s+"))
            if (!body.contains(word)) return false;
        return true;
    }

    /** Reuse one client id and original watermark after timeouts, including across an explicit refresh. */
    static final class Attempt {
        final UUID member, id;
        final String body;
        private final String source;
        final long watermark;

        private Attempt(UUID member, String body, long watermark, String source) {
            this.member = member;
            this.source = source;
            this.body = body;
            this.watermark = watermark;
            id = UUID.randomUUID();
        }

        static Attempt begin(Attempt previous, UUID member, String body, long watermark) {
            return begin(previous, member, body, watermark, null);
        }

        private static Attempt begin(Attempt previous, UUID member, String body, long watermark, String source) {
            if (previous != null && previous.member.equals(member) && previous.body.equals(body)
                    && Objects.equals(previous.source, source)) return previous;
            return new Attempt(member, body, watermark, source);
        }
    }

    /** Preparation is local. Only the worker dispatching a POST publishes uncertainty to the UI. */
    static final class Delivery {
        private volatile Attempt pending;

        Attempt prepare(UUID member, String body, long watermark) {
            return Attempt.begin(pending, member, body, watermark);
        }

        Attempt reference(UUID member, String body, String path, int revision) {
            return Attempt.begin(pending, member, body, 0, path + "|" + revision);
        }

        <T> T dispatch(Attempt sent, Callable<T> post) throws Exception {
            pending = sent;
            return post.call();
        }

        boolean uncertain() { return pending != null; }
        boolean owns(Attempt sent) { return pending == sent; }
        void clear() { pending = null; }
    }

    static long sequence(Object number, long previous, long before) throws IOException {
        if (!(number instanceof Integer || number instanceof Long)) throw new IOException();
        long value = ((Number) number).longValue();
        if (value <= previous || before != 0 && value >= before) throw new IOException();
        return value;
    }
}
