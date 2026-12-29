package cy.lefteria.member;

/** Presentation only. Store return alone can never prove that the app is installed. */
enum FootVersEntry {
    INSTALLED("Νέα, παρέες και ομάδες", "Άνοιγμα"),
    CONFIRMED("Η εφαρμογή είναι έτοιμη.", "Άνοιγμα"),
    STORE("Η κοινότητα του ποδοσφαίρου", "Εγκατάσταση από το Google Play"),
    RETRY_STORE("Δεν επιβεβαιώθηκε ακόμη η εγκατάσταση.", "Επιστροφή στο Google Play"),
    PRELAUNCH("Δεν υπάρχει ακόμη σύνδεσμος στο Google Play.", "Έλεγχος εγκατάστασης"),
    UNVERIFIED("Δεν βρέθηκε επαληθευμένη εγκατάσταση.", "Νέος έλεγχος εγκατάστασης");

    final String detail, action;

    FootVersEntry(String detail, String action) {
        this.detail = detail;
        this.action = action;
    }

    static FootVersEntry resolve(boolean verified, boolean published, boolean checked) {
        if (verified) return checked ? CONFIRMED : INSTALLED;
        if (published) return checked ? RETRY_STORE : STORE;
        return checked ? UNVERIFIED : PRELAUNCH;
    }
}
