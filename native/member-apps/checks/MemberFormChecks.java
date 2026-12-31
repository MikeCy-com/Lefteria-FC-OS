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
        System.out.println("Member form checks passed on Java");
    }
}
