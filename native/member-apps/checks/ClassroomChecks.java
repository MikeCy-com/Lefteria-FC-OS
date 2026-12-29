package cy.lefteria.member;

final class ClassroomChecks {
    private static void expect(boolean permitted) {
        if (!permitted) throw new AssertionError("Unexpected school scope");
    }

    private static void denied(ClassroomOwner selected, String responseOwner) {
        try { selected.verify(responseOwner); }
        catch (SecurityException expected) { return; }
        throw new AssertionError("Accepted a response for another school");
    }

    public static void main(String[] args) {
        ClassroomOwner academy = ClassroomOwner.ACADEMY, first = ClassroomOwner.FIRST_TEAM;
        expect(first.query.equals("?organization_id=lefteria_fc"));
        expect(academy.query.equals("?organization_id=lefteria_fc_academy"));
        for (ClassroomOwner owner : ClassroomOwner.values()) {
            owner.verify(owner.id);
            expect(owner.allowsClassroom(true,"player") && owner.allowsLesson(true,"player"));
            expect(!owner.allowsClassroom(false,"player") && !owner.allowsLesson(false,"player"));
            for (String role : new String[]{"fan","parent","coach","management",""}) {
                expect(!owner.allowsClassroom(true,role) && !owner.allowsClassroom(false,role));
                expect(owner.allowsLesson(true,role) == (owner == academy && role.equals("fan")));
                expect(owner.allowsLesson(false,role) == (owner == academy && role.equals("parent")));
            }
            denied(owner,null);
            denied(owner,"");
            denied(owner,"lefteria_fc&organization_id=lefteria_fc_academy");
        }
        denied(first,academy.id);
        denied(academy,first.id);
        System.out.println("PlayerX classroom owner, scope and stale-response checks passed");
    }
}
