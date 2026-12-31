package cy.lefteria.member;

/** The selected scope travels with the action, never in shared session state. */
enum ClassroomOwner {
    ACADEMY("lefteria_fc_academy", "Ακαδημία"),
    FIRST_TEAM("lefteria_fc", "Πρώτη ομάδα");

    final String id, label, query;
    ClassroomOwner(String id, String label) {
        this.id = id;
        this.label = label;
        this.query = "?organization_id=" + id;
    }
    boolean allowsClassroom(boolean playerX, String role) {
        return playerX && "player".equals(role);
    }
    boolean allowsLesson(boolean playerX, String role) {
        if (allowsClassroom(playerX,role)) return true;
        return this == ACADEMY && (playerX ? "fan".equals(role) : "parent".equals(role));
    }
    void verify(String organization) {
        if (!id.equals(organization)) throw new SecurityException();
    }
}
