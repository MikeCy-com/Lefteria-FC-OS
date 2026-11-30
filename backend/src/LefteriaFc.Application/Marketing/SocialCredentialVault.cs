using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LefteriaFc.Application.Marketing;

/// <summary>Opaque authorization challenges and authenticated encryption of provider
/// credentials. Persist only state digests, with an exact owner/actor/session,
/// expiration and atomic single-use consumption in the authorization store.
/// The 256-bit encryption key belongs to a separately provisioned server secret,
/// never to source control or the application database.</summary>
public sealed class SocialCredentialVault : IDisposable
{
    private readonly byte[] key;
    private static readonly Regex OwnerId=new(@"\A(?:lefteria_fc|lefteria_fc_academy)\z",RegexOptions.CultureInvariant);
    private static readonly Regex ProviderId=new(@"\A(?:facebook|instagram|google_business|tiktok|youtube|linkedin|x)\z",RegexOptions.CultureInvariant);
    private static readonly Regex AccountId=new(@"\A[A-Za-z0-9_:.\-]{1,160}\z",RegexOptions.CultureInvariant);
    private static readonly Regex StateFormat=new(@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
    public SocialCredentialVault(byte[] key)
    {
        if(key.Length!=32)throw new ArgumentException("A separate 256-bit credential key is required.");
        this.key=(byte[])key.Clone();
    }
    public static string NewState()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    public static string StateDigest(string state)
    {
        if(!StateFormat.IsMatch(state))throw new ArgumentException("Invalid authorization state.");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(state)));
    }
    private static byte[] Scope(string owner,string provider,string accountId)
    {
        if(!OwnerId.IsMatch(owner)||!ProviderId.IsMatch(provider)||!AccountId.IsMatch(accountId))
            throw new ArgumentException("Invalid credential scope.");
        return Encoding.UTF8.GetBytes("lefteria-social:v1|"+owner+"|"+provider+"|"+accountId);
    }
    public string Seal(string owner,string provider,string accountId,string credential)
    {
        var scope=Scope(owner,provider,accountId);
        if(string.IsNullOrWhiteSpace(credential)||credential.Length>8192||credential.Any(c=>c<'!'||c>'~'))
            throw new ArgumentException("Invalid provider credential.");
        var plain=Encoding.ASCII.GetBytes(credential);
        try
        {
            var nonce=RandomNumberGenerator.GetBytes(12);
            var output=new byte[1+12+16+plain.Length];
            output[0]=1;nonce.CopyTo(output,1);
            using var aes=new AesGcm(key,16);
            aes.Encrypt(nonce,plain,output.AsSpan(29),output.AsSpan(13,16),scope);
            return Convert.ToBase64String(output);
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    public string Open(string owner,string provider,string accountId,string envelope)
    {
        var scope=Scope(owner,provider,accountId);
        if(envelope.Length>12000)throw new CryptographicException("Invalid credential envelope.");
        byte[] raw;
        try{raw=Convert.FromBase64String(envelope);}
        catch(FormatException){throw new CryptographicException("Invalid credential envelope.");}
        if(raw.Length<30||raw.Length>29+8192||raw[0]!=1)throw new CryptographicException("Invalid credential envelope.");
        var plain=new byte[raw.Length-29];
        try
        {
            using var aes=new AesGcm(key,16);
            aes.Decrypt(raw.AsSpan(1,12),raw.AsSpan(29),raw.AsSpan(13,16),plain,scope);
            if(plain.Any(c=>c<(byte)'!'||c>(byte)'~'))throw new CryptographicException("Invalid credential payload.");
            return Encoding.ASCII.GetString(plain);
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    public void Dispose()=>CryptographicOperations.ZeroMemory(key);
}
