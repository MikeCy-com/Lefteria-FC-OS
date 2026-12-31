package cy.lefteria.member;

final class MemberFormChecks {
    private static void require(boolean valid) { if (!valid) throw new AssertionError(); }
    public static void main(String[] args) {
        require(MemberForm.missing("example",false,"","","").isEmpty());
        require(!MemberForm.missing(" ",false,"","","").isEmpty());
        require(!MemberForm.missing("example",true," ","Δ","2000-02-29").isEmpty());
        require(!MemberForm.missing("example",true,"Α","Δ","2001-02-29").isEmpty());
        require(!MemberForm.missing("example",true,"Α","Δ","2999-01-01").isEmpty());
        require(MemberForm.missing("example",true,"Α","Δ","2000-02-29").isEmpty());
        require(MemberForm.codeHint("012345").contains("Σύνδεση"));
        for (String value:new String[]{"","1","1234ab","0123456","12 345","１２３４５６"})
            require(!MemberForm.codeHint(value).contains("Σύνδεση"));
        require(!MemberForm.codeHint("012345").contains("012345"));
        var ids=java.util.List.of("b","a","c");
        var selected=new java.util.HashMap<String,Integer>();
        selected.put("b",0); selected.put("other",1);
        require(MemberForm.unanswered(ids,selected).equals(java.util.List.of(2,3)));
        selected.put("b",1); selected.put("c",0);
        require(MemberForm.unanswered(ids,selected).equals(java.util.List.of(2)));
        selected.put("a",0);
        require(MemberForm.unanswered(ids,selected).isEmpty());
        for (var invalid:java.util.List.of(java.util.List.of("a","a"),java.util.List.of(" "))) {
            try { MemberForm.unanswered(invalid,selected); throw new AssertionError(); }
            catch (SecurityException expected) { /* malformed quiz */ }
        }
        var quiz=new MemberForm.Quiz(ids,java.util.List.of(2,2,3));
        require(quiz.position()==0 && !quiz.move(4) && !quiz.choose(0,-1) && !quiz.choose(0,2));
        require(quiz.choose(0,0) && quiz.move(2) && !quiz.choose(0,1) && quiz.choose(2,2));
        require(quiz.move(3) && quiz.reviewing() && quiz.missing().equals(java.util.List.of(2)) && quiz.take()==null);
        require(quiz.move(1) && quiz.choose(1,1) && quiz.take()==null);
        require(quiz.move(2) && quiz.choose(2,0) && quiz.move(3));
        require(quiz.take().equals(java.util.List.of(0,1,0)) && quiz.take()==null && !quiz.move(0));
        for (var sizes:java.util.List.of(java.util.List.of(2,0,1),java.util.List.of(1))) {
            try { new MemberForm.Quiz(ids,sizes); throw new AssertionError(); }
            catch (SecurityException expected) { /* reject malformed options before showing step one */ }
        }
        var many=new java.util.ArrayList<String>();
        for (int i=0;i<50;i++) many.add("q"+i);
        var full=new MemberForm.Quiz(many,java.util.Collections.nCopies(50,2));
        require(full.move(49) && full.choose(49,0) && full.move(50) && full.missing().size()==49);
        System.out.println("Member forms, quiz steps, corrections, order and single submission passed on Java");
    }
}
