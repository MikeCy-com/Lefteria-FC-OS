using LefteriaFc.Application.WebAdmin;
using static LefteriaFc.Application.WebAdmin.ZevPrivateVoicePolicy;

namespace LefteriaFc.PolicyChecks;

internal static class ZevPrivateVoiceChecks
{
    internal static void Run()
    {
        static void Require(bool ok)
        {
            if(!ok)throw new InvalidOperationException("ZEV private speech boundary failed.");
        }
        var pcm=new ZevPrivateVoiceRequest("el-GR",Audio:Convert.ToBase64String(new byte[640_000]));
        Require(Valid("transcribe",pcm));
        Require(!Valid("transcribe",pcm with {Audio=Convert.ToBase64String(new byte[640_002])}));
        Require(!Valid("transcribe",pcm with {Audio="YQ=="}));
        Require(!Valid("transcribe",pcm with {Audio="bad!"}));
        Require(!Valid("transcribe",pcm with {Text="hidden"}));
        Require(!Valid("transcribe",pcm with {Language="el"}));
        Require(!Valid("answer",pcm));
        Require(!Valid("execute",pcm));
        Require(Valid("answer",new("en-US",new string('a',2_000))));
        Require(!Valid("answer",new("en-US",new string('a',2_001))));
        Require(Valid("answer",new("el-GR",string.Concat(Enumerable.Repeat("😀",1_000)))));
        Require(!Valid("answer",new("el-GR",string.Concat(Enumerable.Repeat("😀",1_001)))));
        Require(Valid("answer",new("en-US","Explain this code:\n\tvalue = 2 ** 3\r\n")));
        Require(!Valid("answer",new("en-US","control\u007f")));
        Require(ValidReply("transcribe",new(new string('α',2_000))));
        Require(!ValidReply("transcribe",new(new string('α',2_001))));
        Require(ValidReply("transcribe",new(string.Concat(Enumerable.Repeat("😀",1_000)))));
        Require(!ValidReply("transcribe",new(string.Concat(Enumerable.Repeat("😀",1_001)))));
        Require(Valid("speak",new("el-GR",new string('α',800))));
        Require(!Valid("speak",new("el-GR",new string('α',801))));
        Require(!Valid("answer",new("el-GR","   ")));
        Require(ValidReply("transcribe",new("")));
        Require(!ValidReply("transcribe",new()));
        Require(!ValidReply("answer",new("")));
        Require(!ValidReply("answer",new("reply","AAAA")));
        Require(!ValidReply("speak",new(Audio:pcm.Audio)));
        Require(ValidReply("answer",new("Μπορώ να βοηθήσω.")));
    }
}
