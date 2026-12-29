package cy.lefteria.footvers;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.concurrent.atomic.AtomicInteger;

public final class ReelDownloadChecks {
    public static void main(String[] args) throws Exception {
        Path dir = Files.createTempDirectory("fv-reel");
        File file = dir.resolve("synthetic.mp4").toFile();
        AtomicInteger revision = new AtomicInteger(1);
        try {
            ReelDownload.Check attached = () -> {
                if (!file.isFile()) throw new AssertionError("Recheck must follow the download");
                if (revision.get() != 1) throw new IOException("detached");
            };
            try {
                ReelDownload.verified(() -> {
                    Files.createFile(file.toPath());
                    revision.incrementAndGet();
                    return file;
                }, attached);
                throw new AssertionError("A removed Reel must never reach the player");
            } catch (IOException expected) {
                if (!"detached".equals(expected.getMessage()) || file.exists()) throw new AssertionError(expected);
            }
            try {
                ReelDownload.verified(() -> Files.createFile(file.toPath()).toFile(),
                        () -> { throw new IOException("offline"); });
                throw new AssertionError("Recheck failure must close access");
            } catch (IOException expected) {
                if (!"offline".equals(expected.getMessage()) || file.exists()) throw new AssertionError(expected);
            }
            revision.set(1);
            File deliver = ReelDownload.verified(() -> Files.createFile(file.toPath()).toFile(), attached);
            if (!deliver.equals(file) || !deliver.isFile()) throw new AssertionError("Valid revision unavailable");
            System.out.println("Reel download, mid-transfer revocation and cleanup passed");
        } finally {
            Files.deleteIfExists(file.toPath());
            Files.deleteIfExists(dir);
        }
    }
}
