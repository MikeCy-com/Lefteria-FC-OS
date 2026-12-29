package cy.lefteria.play;

/** Run directly with PlayDecision.java on a JDK. No device, store or account. */
public final class PlayDecisionChecks {
    private static void expect(boolean condition) {
        if (!condition) throw new AssertionError();
    }

    public static void main(String[] args) {
        String app = "cy.lefteria.os";
        expect(PlayDecision.offered(app, app, 4, 5, true, false) == 5);
        expect(PlayDecision.offered(app, app, 4, 4, true, false) < 0);
        expect(PlayDecision.offered(app, app, 4, 3, true, false) < 0);
        expect(PlayDecision.offered(app, app, 4, 0, true, false) < 0);
        expect(PlayDecision.offered(app, app, 4, 0, false, true) == 0);
        expect(PlayDecision.offered(app, app, 4, 5, false, false) < 0);
        expect(PlayDecision.offered(app, "cy.lefteria.footvers", 4, 5, true, false) < 0);
        expect(!PlayDecision.product("cy.lefteria.playerx"));
        expect(!PlayDecision.product(app + "&next=other"));
        expect(!PlayDecision.show(5, 5, 10, 11));
        expect(PlayDecision.show(6, 5, 10, 11));
        expect(PlayDecision.show(5, 5, 10, 10 + PlayDecision.SNOOZE));
        expect(PlayDecision.due(-1, 0, false));
        expect(!PlayDecision.due(10, 11, false));
        expect(PlayDecision.due(10, 11, true));
        expect(PlayDecision.due(10, 10 + PlayDecision.RECHECK, false));
        System.out.println(app + " update decisions passed");
    }
}
