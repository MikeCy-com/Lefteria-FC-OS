package cy.lefteria.member;

/** Local launcher states with no device, signing material or store. */
public final class FootVersEntryChecks {
    private static void expect(FootVersEntry actual, FootVersEntry expected) {
        if (actual != expected) throw new AssertionError(actual + " instead of " + expected);
    }

    public static void main(String[] args) {
        for (boolean published : new boolean[]{true, false}) {
            expect(FootVersEntry.resolve(true, published, false), FootVersEntry.INSTALLED);
            expect(FootVersEntry.resolve(true, published, true), FootVersEntry.CONFIRMED);
        }
        expect(FootVersEntry.resolve(false, false, false), FootVersEntry.PRELAUNCH);
        expect(FootVersEntry.resolve(false, false, true), FootVersEntry.UNVERIFIED);
        expect(FootVersEntry.resolve(false, true, false), FootVersEntry.STORE);
        expect(FootVersEntry.resolve(false, true, true), FootVersEntry.RETRY_STORE);
        System.out.println("ClubOS FootVers launcher decisions passed");
    }
}
