using System.Security.Cryptography;
using System.Text;
using LefteriaFc.Application.WebAdmin;

namespace LefteriaFc.Api.Zev;

/// <summary>Encrypt exact bundle bytes to the separately trusted runner. The API has
/// only a public RSA key; no runner decryption key or signing authority.</summary>
public sealed class ZevEngineeringBuildEncryptor
{
    private readonly byte[]? publicKey;
    private readonly string? fingerprint;
    private static readonly UTF8Encoding Utf8=new(false,true);
    public ZevEngineeringBuildEncryptor(IConfiguration config)
    {
        if(!string.Equals(config["Zev:Engineering:BuildDispatchEnabled"],"true",StringComparison.OrdinalIgnoreCase))return;
        try
        {
            var encoded=config["Zev:Engineering:BuildDispatchPublicKey"];
            if(encoded is not {Length:>0 and <=1024})return;
            var bytes=Convert.FromBase64String(encoded);
            using var rsa=RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(bytes,out var read);
            if(read!=bytes.Length||rsa.KeySize!=3072||!rsa.ExportSubjectPublicKeyInfo().SequenceEqual(bytes))return;
            publicKey=bytes;fingerprint=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }
        catch(Exception){/* Invalid configuration remains unavailable. */}
    }
    public bool Available=>publicKey is not null&&fingerprint is not null;
    public ZevBuildEnvelope? Encrypt(Guid cycle,int revision,string bundle,bool followup=false)
    {
        if(publicKey is null||fingerprint is null||cycle==Guid.Empty||revision is not (2 or 5))return null;
        byte[]? plain=null,key=null;
        try
        {
            plain=Utf8.GetBytes(bundle);
            if(plain.Length is <1 or >32768)return null;
            var hash=Convert.ToHexString(SHA256.HashData(plain)).ToLowerInvariant();
            key=RandomNumberGenerator.GetBytes(32);
            var nonce=RandomNumberGenerator.GetBytes(12);var tag=new byte[16];var cipher=new byte[plain.Length];
            using var aes=new AesGcm(key,16);
            aes.Encrypt(nonce,plain,cipher,tag,Utf8.GetBytes(ZevEngineeringBuildDispatchPolicy.AssociatedData(cycle,revision,hash,fingerprint,followup)));
            using var rsa=RSA.Create();rsa.ImportSubjectPublicKeyInfo(publicKey,out _);
            return new(1,cycle,revision,hash,fingerprint,Convert.ToBase64String(rsa.Encrypt(key,RSAEncryptionPadding.OaepSHA256)),
                Convert.ToBase64String(nonce),Convert.ToBase64String(tag),Convert.ToBase64String(cipher));
        }
        catch(Exception){return null;}
        finally
        {
            if(plain is not null)CryptographicOperations.ZeroMemory(plain);
            if(key is not null)CryptographicOperations.ZeroMemory(key);
        }
    }
}
