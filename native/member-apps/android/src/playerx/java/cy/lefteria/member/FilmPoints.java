package cy.lefteria.member;

/** Session-only bookmarks in milliseconds. There is no saved clip or bookmark history. */
final class FilmPoints {
    static final long MAX_BYTES = 100L*1024*1024;
    final int duration;
    private final int[] stops;

    FilmPoints(int duration) {
        if (duration < 4 || duration > 180000) throw new IllegalArgumentException();
        this.duration = duration;
        stops = new int[]{duration/4,duration/2,duration*3/4};
    }
    int at(int slot) { return stops[slot]; }
    boolean mark(int slot,int time) {
        if (time<0 || time>duration || slot<0 || slot>2 ||
                (slot>0 && time<=stops[slot-1]) || (slot<2 && time>=stops[slot+1])) return false;
        stops[slot]=time;
        return true;
    }
    static boolean mp4(long bytes,byte[] lead) {
        return bytes>=12 && bytes<=MAX_BYTES && lead.length>=12 &&
                lead[4]=='f' && lead[5]=='t' && lead[6]=='y' && lead[7]=='p';
    }
}
