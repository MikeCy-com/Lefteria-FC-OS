package cy.lefteria.zev.preview;

public class VoicePolicyChecks {
    private static void require(boolean ok) {
        if (!ok) throw new AssertionError();
    }
    public static void main(String[] args) {
        String origin = VoicePolicy.ORIGIN;
        require(VoicePolicy.allows(true, origin, origin + "/admin?club=1#overview"));
        require(VoicePolicy.allows(true, origin + "/", origin + "/admin/"));
        require(!VoicePolicy.allows(false, origin, VoicePolicy.HOME));
        require(!VoicePolicy.allows(true, "https://other.invalid", VoicePolicy.HOME));
        for (String page : new String[]{null, "file:///admin", "https://srv1649602.hstgr.cloud/admin",
                origin + "@other.invalid/admin", origin.replace("https", "http") + "/admin",
                origin + "/admin/login", origin + "/admin/zev", origin + "/other/../admin",
                origin + "/%61dmin", origin + "/admin%2F", origin + "/app"}) {
            require(!VoicePolicy.allows(true, origin, page));
        }
        require(VoicePolicy.validId("08cf48d0-14c5-471c-8101-95747304d612"));
        require(!VoicePolicy.validId("bad"));
        require(VoicePolicy.language("el-GR") && VoicePolicy.language("en-US"));
        require(!VoicePolicy.language("el") && !VoicePolicy.language(null));
        require(VoicePolicy.text("Γεια σου", 500));
        require(!VoicePolicy.text(" ", 500) && !VoicePolicy.text("x\ny", 500));
        require(!VoicePolicy.text("x".repeat(501), 500));
        require(!VoicePolicy.text("x".repeat(801), 800));
    }
}
