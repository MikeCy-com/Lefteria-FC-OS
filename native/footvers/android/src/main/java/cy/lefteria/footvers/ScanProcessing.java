package cy.lefteria.footvers;

import java.nio.charset.StandardCharsets;
import java.util.UUID;

/** Optional private processing. Unknown status never blocks withdrawal of the parent scan. */
final class ScanProcessing {
    static boolean offered(boolean maySubmit, Object flag) {
        return maySubmit && Boolean.TRUE.equals(flag);
    }

    static String label(Object phase, Object count) {
        if (phase == null && count == null) return "";
        String unavailable = "Η κατάσταση της ανακατασκευής δεν είναι διαθέσιμη.";
        if ("ready".equals(phase)) {
            if (!(count instanceof Integer points) || points < 32 || points > 4096) return unavailable;
            return "Έτοιμο · " + points + " σημεία σε σχετική κλίμακα. Το αποτέλεσμα παραμένει ιδιωτικό.";
        }
        if (!(phase instanceof String value) || count != null) return unavailable;
        return switch (value) {
            case "queued" -> "Σε αναμονή επεξεργασίας";
            case "processing" -> "Σε επεξεργασία";
            case "insufficient" -> "Ανεπαρκείς λήψεις · δεν προέκυψαν αρκετά αξιόπιστα κοινά σημεία.";
            case "failed" -> "Η επεξεργασία απέτυχε.";
            default -> unavailable;
        };
    }

    /** Keep a retry after an uncertain network reply bound to the exact same consent. */
    static final class Choice {
        private final UUID id = UUID.randomUUID();
        private final boolean offered;
        private final ScanLocation location;
        private Boolean consent;

        Choice(boolean offered) { this(offered, null); }

        Choice(boolean offered, ScanLocation location) {
            this.offered = offered;
            this.location = location;
        }

        boolean confirm(boolean optedIn) {
            if (optedIn && !offered || !optedIn && location != null || consent != null && consent != optedIn)
                return false;
            consent = optedIn;
            return true;
        }

        boolean allowed(boolean maySubmit, boolean mayReconstruct) {
            return consent != null && maySubmit && (!consent || mayReconstruct);
        }

        byte[] prefix() { return prefix(0); }

        byte[] prefix(long now) {
            if (consent == null || location != null && !consent) throw new IllegalStateException();
            return ("{\"id\":\"" + id + "\",\"site\":\"limassol-tsirion\",\"consent\":true,"
                    + (consent ? "\"reconstruct\":true," : "")
                    + (location == null ? "" : location.fields(now))
                    + "\"frames\":[").getBytes(StandardCharsets.US_ASCII);
        }
    }
}
