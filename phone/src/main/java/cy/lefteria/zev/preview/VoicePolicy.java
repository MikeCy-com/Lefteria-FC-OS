package cy.lefteria.zev.preview;

import java.net.URI;
import java.util.regex.Pattern;

final class VoicePolicy {
    static final String ORIGIN = "https://srv1649602.hstgr.cloud:8443";
    static final String HOME = ORIGIN + "/admin";
    private static final Pattern ID = Pattern.compile("[a-f0-9]{8}-(?:[a-f0-9]{4}-){3}[a-f0-9]{12}");

    static boolean sameOrigin(String url) {
        if (url == null) return false;
        try {
            URI uri = URI.create(url);
            return "https".equals(uri.getScheme()) && "srv1649602.hstgr.cloud:8443".equals(uri.getRawAuthority());
        } catch (IllegalArgumentException ex) {
            return false;
        }
    }

    static boolean dashboard(String url) {
        if (!sameOrigin(url)) return false;
        String path = URI.create(url).getRawPath();
        return "/admin".equals(path) || "/admin/".equals(path)
            || "/admin/zev".equals(path) || "/admin/zev/".equals(path);
    }

    static boolean allows(boolean mainFrame, String source, String page) {
        return mainFrame && (ORIGIN.equals(source) || (ORIGIN + "/").equals(source)) && dashboard(page);
    }

    static boolean privateMic(boolean foreground, boolean consent, boolean permitted, String source,
                              String page, String[] resources) {
        return foreground && consent && permitted && allows(true, source, page)
            && resources != null && resources.length == 1
            && "android.webkit.resource.AUDIO_CAPTURE".equals(resources[0]);
    }

    static boolean validId(String id) { return id != null && ID.matcher(id).matches(); }
    static boolean speechStart(String id, String currentId, boolean speechTurn, boolean alreadyStarted) {
        return speechTurn && !alreadyStarted && validId(id) && id.equals(currentId);
    }
    static boolean canResume(String user, String savedUser, boolean foreground, boolean permitted, String page) {
        return validId(user) && user.equals(savedUser) && foreground && permitted && dashboard(page);
    }
    static boolean language(String tag) { return "el-GR".equals(tag) || "en-US".equals(tag); }
    static boolean text(String text, int limit) {
        return text != null && !text.trim().isEmpty() && text.length() <= limit
            && text.chars().noneMatch(Character::isISOControl);
    }
}
