package cy.lefteria.footvers;

import java.io.IOException;
import java.util.Arrays;
import java.util.Objects;

/** Pure rules shared by feed decoding, controls and server receipt checks. */
final class FeedPolicy {
    static final int FOR_YOU = 1, FOLLOWING = 2, SAVED = 3, REPOSTS = 4, TOPICS = 5, TAG = 6;
    private static final int PAGE_SIZE = 20, LAST_OFFSET = 10_000;

    static String view(int tab) throws IOException {
        return switch (tab) {
            case FOR_YOU -> "for-you";
            case FOLLOWING -> "following";
            case SAVED -> "saved";
            case REPOSTS -> "reposts";
            case TOPICS -> "topics";
            case TAG -> "tag";
            default -> throw new IOException();
        };
    }

    enum Mark {
        SAVE("save", SAVED), REPOST("repost", REPOSTS);
        final String path;
        final int collection;
        Mark(String path, int collection) { this.path = path; this.collection = collection; }
    }

    static final class Post {
        final String id, audience, authorId;
        final int revision;
        final boolean regular, own;
        final Boolean saved, reposted;
        final boolean canRepost;

        Post(String id, int revision, boolean regular, boolean own, String audience, String authorId,
             Object saved, Object reposted, Object canRepost) {
            this.id = id;
            this.revision = revision;
            this.regular = regular && revision > 0 && ("public".equals(audience)
                    || "friends".equals(audience) || "followers".equals(audience));
            this.own = own;
            this.audience = audience;
            this.authorId = authorId;
            this.saved = saved instanceof Boolean ? (Boolean) saved : null;
            this.reposted = reposted instanceof Boolean ? (Boolean) reposted : null;
            this.canRepost = Boolean.TRUE.equals(canRepost);
        }

        boolean belongs(int tab) {
            if (tab == TOPICS || tab == TAG) return regular;
            if (tab == SAVED) return regular && Boolean.TRUE.equals(saved);
            if (tab == REPOSTS) return regular && !own && "public".equals(audience) && Boolean.TRUE.equals(reposted);
            return tab == FOR_YOU || tab == FOLLOWING;
        }

        boolean allows(Mark mark, boolean enable, boolean posts) {
            if (!regular) return false;
            if (mark == Mark.SAVE) return Boolean.valueOf(!enable).equals(saved);
            // Removal is independent of permission to create a new public repost.
            return !own && "public".equals(audience) && Boolean.valueOf(!enable).equals(reposted)
                    && (!enable || (posts && canRepost));
        }

        boolean sameRevision(Post reply) {
            return reply != null && regular == reply.regular && id.equals(reply.id)
                    && revision == reply.revision && own == reply.own && audience.equals(reply.audience)
                    && Objects.equals(authorId, reply.authorId);
        }

        boolean confirms(Post reply, Mark mark, boolean enable) {
            return regular && sameRevision(reply)
                    && Boolean.valueOf(enable).equals(mark == Mark.SAVE ? reply.saved : reply.reposted);
        }
    }

    /** Local navigation state is absent from both mark receipts and single-post refreshes. */
    static class MediaPosition {
        int sourceOffset, photo;
        int[] slots = new int[0];

        final void retainPosition(MediaPosition previous) {
            sourceOffset = previous.sourceOffset;
            photo = Arrays.equals(slots, previous.slots) ? previous.photo : 0;
        }
    }

    // Image numbers need not be consecutive. Never infer a slot from an ordinal.
    static int[] slots(Object[] supplied) throws IOException {
        if (supplied.length > 4) throw new IOException();
        int[] slots = new int[supplied.length];
        int used = 0;
        for (int i = 0; i < slots.length; i++) {
            if (!(supplied[i] instanceof Integer n) || n < 1 || n > 4 || (used & (1 << n)) != 0)
                throw new IOException();
            slots[i] = n;
            used |= 1 << n;
        }
        return slots;
    }

    static int[] gallery(Object[] supplied, boolean regular, boolean video) {
        if (video || supplied == null) return new int[0];
        try {
            int[] valid = slots(supplied);
            // Older posts without explicit story metadata retain their first cover only.
            return regular || valid.length == 0 ? valid : new int[]{valid[0]};
        } catch (IOException malformed) {
            return new int[0];
        }
    }

    static int next(int offset, int rows, Object value) throws IOException {
        if (offset < 0 || offset > LAST_OFFSET || offset % PAGE_SIZE != 0 || rows < 0 || rows > PAGE_SIZE)
            throw new IOException();
        if (value == null) return -1;
        if (!(value instanceof Integer n) || n != offset + PAGE_SIZE || n > LAST_OFFSET || rows != PAGE_SIZE)
            throw new IOException();
        return n;
    }

    /** At most one automatic request per offset. A failed or duplicate page offers manual recovery. */
    static final class Paging {
        int next = -1;
        private int attempted = -1;

        void received(int offset, boolean advanced) {
            next = offset;
            attempted = advanced ? -1 : offset;
        }

        boolean nearEnd(int lastVisible, int size) {
            return size > 0 && lastVisible >= size - 3 && next > 0 && attempted != next;
        }

        void request() { attempted = next; }
    }

    static boolean sameView(Object expected, Object active, int channel, int current, String session, String token) {
        return expected != null && expected == active && channel == current && Objects.equals(session, token);
    }

    private FeedPolicy() {}
}
