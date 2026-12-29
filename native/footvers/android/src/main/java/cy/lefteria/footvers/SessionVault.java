package cy.lefteria.footvers;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;
import android.util.Base64;
import org.json.JSONObject;

import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.security.SecureRandom;
import java.util.Arrays;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** Only encrypted, authenticated blobs in the no-backup directory. No browser cookies or shared OS session. */
final class SessionVault {
    static final String CALLBACK = BuildConfig.ORIGIN + "/app/footvers/callback/android";
    private static final String NAME = "cy.lefteria.footvers";
    private static final String SCOPE = "footvers-v2|" + ClubApi.CLUB_ID + "|" + BuildConfig.ORIGIN + "|" + BuildConfig.ISSUER;
    private final File directory;

    SessionVault(Context context) { directory = context.getNoBackupFilesDir(); }

    private static synchronized SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.containsAlias(NAME)) return (SecretKey) store.getKey(NAME, null);
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(NAME, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256).build());
        return generator.generateKey();
    }
    private static byte[] context(String name) {
        return (SCOPE + "|" + name).getBytes(StandardCharsets.UTF_8);
    }
    // Keep filenames bounded even for long DNS names. Never open or clear legacy unscoped files.
    private AtomicFile item(String name) {
        try {
            String id = encoded(MessageDigest.getInstance("SHA-256").digest(context(name)));
            return new AtomicFile(new File(directory, "footvers-v2-" + id + ".sealed"));
        } catch (NoSuchAlgorithmException unavailable) {
            throw new IllegalStateException(unavailable);
        }
    }
    private void save(String name, String value) throws Exception {
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, key());
        cipher.updateAAD(context(name));
        byte[] iv = cipher.getIV();
        if (iv.length != 12) throw new SecurityException();
        byte[] bytes = cipher.doFinal(value.getBytes(StandardCharsets.UTF_8));
        AtomicFile target = item(name);
        FileOutputStream out = target.startWrite();
        try {
            out.write(iv);
            out.write(bytes);
            target.finishWrite(out);
        } catch (Exception error) {
            target.failWrite(out);
            throw error;
        }
    }
    private String load(String name) throws Exception {
        AtomicFile target = item(name);
        if (!target.getBaseFile().exists()) return null;
        byte[] sealed = target.readFully();
        if (sealed.length < 28) throw new SecurityException();
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(128, Arrays.copyOf(sealed, 12)));
        cipher.updateAAD(context(name));
        return new String(cipher.doFinal(sealed, 12, sealed.length - 12), StandardCharsets.UTF_8);
    }

    private static String encoded(byte[] bytes) {
        return Base64.encodeToString(bytes, Base64.NO_PADDING | Base64.NO_WRAP | Base64.URL_SAFE);
    }
    private static String random() {
        byte[] bytes = new byte[32];
        new SecureRandom().nextBytes(bytes);
        return encoded(bytes);
    }

    String begin(String club) throws Exception {
        if (!ClubApi.CLUB_ID.equals(club)) throw new SecurityException();
        String verifier = random(), state = random();
        String challenge = encoded(MessageDigest.getInstance("SHA-256").digest(verifier.getBytes(StandardCharsets.US_ASCII)));
        save("pending", new JSONObject().put("club_id", club).put("state", state)
                .put("code_verifier", verifier).put("time", System.currentTimeMillis()).toString());
        return BuildConfig.ISSUER + "/app/footvers/authorize?client_id=android&club_id=" + club
                + "&state=" + state + "&code_challenge=" + challenge;
    }

    JSONObject consume(String url) throws Exception {
        String[] parts = url.split("#", -1);
        if (parts.length != 2 || !CALLBACK.equals(parts[0])) throw new SecurityException();
        JSONObject pending = new JSONObject(load("pending"));
        if (!ClubApi.CLUB_ID.equals(pending.opt("club_id"))) throw new SecurityException();
        long age = System.currentTimeMillis() - pending.getLong("time");
        String[] fields = parts[1].split("&", -1);
        if (age < 0 || age > 300_000 || fields.length != 2) throw new SecurityException();
        String state = "state=" + pending.getString("state");
        String code = fields[0].equals(state) ? fields[1] : fields[1].equals(state) ? fields[0] : "";
        if (!code.matches("code=[A-Za-z0-9_-]{43}")) throw new SecurityException();
        cancel();
        pending.remove("time");
        return pending.put("code", code.substring(5)).put("client_id", "android");
    }
    void cancel() { item("pending").delete(); }
    void clear() { cancel(); item("session").delete(); }
    void store(String token) throws Exception {
        if (token.isEmpty()) throw new SecurityException();
        cancel();
        save("session", token);
    }
    String restore() throws Exception { return load("session"); }
}
