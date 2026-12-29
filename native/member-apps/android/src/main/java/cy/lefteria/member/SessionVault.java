package cy.lefteria.member;

import android.content.Context;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.AtomicFile;
import android.util.Base64;

import java.io.File;
import java.io.FileOutputStream;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;

import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** Only encrypted, authenticated blobs in the no-backup directory. No browser cookies or shared OS session. */
final class SessionVault {
    private static final String NAME = BuildConfig.APPLICATION_ID + ".member";
    private static final String SCOPE = NAME + "|" + BuildConfig.CLUB + "|" + BuildConfig.SCHOOL;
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
            return new AtomicFile(new File(directory, "member-v1-" + id + ".sealed"));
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
    void clear() { item("session").delete(); }
    void store(String token) throws Exception { save("session", token); }
    String restore() throws Exception { return load("session"); }
}
