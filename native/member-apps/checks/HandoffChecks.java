package cy.lefteria.member;

import java.util.Base64;
import java.security.MessageDigest;
import java.nio.charset.StandardCharsets;

final class HandoffChecks {
    static void deny(Runnable behavior) {
        try { behavior.run(); } catch (SecurityException rejected) { return; }
        throw new AssertionError("Unexpected acceptance");
    }
    public static void main(String[] args) throws Exception {
        Handoff pending = new Handoff(1_000);
        String url = pending.start();
        String[] parts = Handoff.consent(url);
        String state = parts[0];
        String code = "c".repeat(43);
        String result = Handoff.callback(Handoff.CALLBACK,code,state,state);
        deny(() -> Handoff.consent(url + "&state=" + state));
        deny(() -> Handoff.consent(url.replace("android","ios")));
        deny(() -> Handoff.consent(url.replace("https:", "http:")));
        deny(() -> Handoff.callback(Handoff.CALLBACK + "/other",code,state,state));
        deny(() -> Handoff.callback(Handoff.CALLBACK,code,state,"d".repeat(43)));
        deny(() -> pending.consume(result,500));
        deny(() -> pending.consume(result,301_001));
        deny(() -> pending.consume(result+"#fragment",1_500));
        deny(() -> pending.consume(result.replace("https:", "http:"),1_500));
        deny(() -> pending.consume(result + "&code=" + code,1_500));
        deny(() -> new Handoff(1_000).consume(result,1_500));
        String[] exchange = pending.consume(result,1_500);
        String expected = Base64.getUrlEncoder().withoutPadding().encodeToString(
                MessageDigest.getInstance("SHA-256").digest(exchange[2].getBytes(StandardCharsets.US_ASCII)));
        if (!expected.equals(parts[1]) || !state.equals(exchange[1]) || !code.equals(exchange[0]) ||
            result.contains(exchange[2]) || url.contains(exchange[2])) throw new AssertionError("Incorrect handoff");
        deny(() -> pending.consume(result,1_500));
        System.out.println("Native PlayerX handoff checks passed");
    }
}
