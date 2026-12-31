package cy.lefteria.member;

import java.nio.charset.StandardCharsets;
import java.security.*;
import java.util.Base64;
import java.util.regex.*;

/** Strict, one-use native handoff. No URL contains a session or verifier. */
final class Handoff {
    static final String START = BuildConfig.SCHOOL + "/auth/start";
    static final String CALLBACK = BuildConfig.SCHOOL + "/auth/callback";
    private static final String APPROVE = BuildConfig.CLUB + "/app/playerx/authorize";
    private static final String FIELD = "([A-Za-z0-9_-]{43})";
    private static final Pattern REQUEST = Pattern.compile(Pattern.quote(APPROVE) +
            "\\?client=android&state=" + FIELD + "&challenge=" + FIELD);
    private static final Pattern RESULT = Pattern.compile(Pattern.quote(CALLBACK) +
            "\\?code=" + FIELD + "&state=" + FIELD);
    private final String state = random(), verifier = random();
    private final long created;
    private boolean used;

    Handoff(long now) { created = now; }
    private static String encode(byte[] bytes) { return Base64.getUrlEncoder().withoutPadding().encodeToString(bytes); }
    private static String random() {
        byte[] bytes = new byte[32];
        new SecureRandom().nextBytes(bytes);
        return encode(bytes);
    }
    String start() {
        try {
            return APPROVE + "?client=android&state=" + state + "&challenge=" +
                    encode(MessageDigest.getInstance("SHA-256").digest(verifier.getBytes(StandardCharsets.US_ASCII)));
        } catch (NoSuchAlgorithmException e) { throw new SecurityException(); }
    }
    static String[] consent(String raw) {
        Matcher match = REQUEST.matcher(raw);
        if (!match.matches()) throw new SecurityException();
        return new String[]{ match.group(1), match.group(2) };
    }
    static String callback(String redirect, String code, String state, String sent) {
        if (!CALLBACK.equals(redirect) || !state.equals(sent) || !code.matches(FIELD) || !state.matches(FIELD))
            throw new SecurityException();
        return CALLBACK + "?code=" + code + "&state=" + state;
    }
    String[] consume(String raw, long now) {
        Matcher match = RESULT.matcher(raw);
        if (used || now < created || now - created > 300_000 || !match.matches() || !state.equals(match.group(2)))
            throw new SecurityException();
        used = true;
        return new String[]{ match.group(1), state, verifier };
    }
}
