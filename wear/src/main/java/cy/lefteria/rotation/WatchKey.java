package cy.lefteria.rotation;

import android.content.Context;
import android.content.SharedPreferences;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.security.KeyStore;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

final class WatchKey {
    private static final String ALIAS = "rotation-device";
    static SharedPreferences preferences(Context context) { return context.getSharedPreferences("rotation", Context.MODE_PRIVATE); }

    static byte[] load(Context context, boolean create) throws Exception {
        return load(context, create, false);
    }
    static SharedPreferences trainingPreferences(Context context) {
        return context.getSharedPreferences("training-clock", Context.MODE_PRIVATE);
    }
    static synchronized byte[] load(Context context, boolean create, boolean training) throws Exception {
        SharedPreferences prefs = training ? trainingPreferences(context) : preferences(context);
        String alias = training ? "training-clock-device" : ALIAS;
        String saved = prefs.getString("encrypted", null);
        if (saved == null && !create) return null;
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        SecretKey key = (SecretKey) store.getKey(alias,null);
        if (key == null) {
            if (saved != null) throw new IllegalStateException("Watch key unavailable");
            KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES,"AndroidKeyStore");
            generator.init(new KeyGenParameterSpec.Builder(alias,KeyProperties.PURPOSE_ENCRYPT|KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
            key = generator.generateKey();
        }
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        if (saved != null) {
            byte[] packed = Base64.decode(saved,Base64.NO_WRAP);
            cipher.init(Cipher.DECRYPT_MODE,key,new GCMParameterSpec(128,packed,0,12));
            return cipher.doFinal(packed,12,packed.length-12);
        }
        byte[] bytes = new byte[32];
        new SecureRandom().nextBytes(bytes);
        cipher.init(Cipher.ENCRYPT_MODE,key);
        byte[] encrypted = cipher.doFinal(bytes);
        byte[] packed = Arrays.copyOf(cipher.getIV(),12 + encrypted.length);
        System.arraycopy(encrypted,0,packed,12,encrypted.length);
        if (!prefs.edit().putString("encrypted",Base64.encodeToString(packed,Base64.NO_WRAP)).commit())
            throw new IllegalStateException("Could not save watch key");
        return bytes;
    }

    static String fingerprint(byte[] bytes) throws Exception {
        return hex(MessageDigest.getInstance("SHA-256").digest(bytes)).substring(0,24);
    }

    static String trainingFingerprint(byte[] bytes) throws Exception {
        MessageDigest digest = MessageDigest.getInstance("SHA-256");
        digest.update("training:".getBytes(StandardCharsets.UTF_8));
        return hex(digest.digest(bytes)).substring(0,24);
    }

    static String hex(byte[] bytes) {
        char[] digits = "0123456789abcdef".toCharArray();
        StringBuilder result = new StringBuilder(bytes.length*2);
        for(byte b:bytes) { result.append(digits[(b&255)>>>4]); result.append(digits[b&15]); }
        return result.toString();
    }

    static synchronized void clear(Context context) { preferences(context).edit().clear().commit(); }
}
