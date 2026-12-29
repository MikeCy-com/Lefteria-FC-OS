package cy.lefteria.footvers;

import java.io.File;
import java.util.concurrent.Callable;

/** A private file becomes playable only if its page still authorizes the same revision. */
final class ReelDownload {
    private ReelDownload() {}

    interface Check { void validate() throws Exception; }

    static File verified(Callable<File> download, Check recheck) throws Exception {
        File file = download.call();
        boolean released = false;
        try {
            recheck.validate();
            released = true;
            return file;
        } finally {
            if (!released) file.delete();
        }
    }
}
