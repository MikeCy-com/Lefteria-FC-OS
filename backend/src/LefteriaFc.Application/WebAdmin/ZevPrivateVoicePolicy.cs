using System.Buffers.Text;
using System.Text.Json.Serialization;

namespace LefteriaFc.Application.WebAdmin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevPrivateVoiceRequest(string Language,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Text=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Audio=null)
{
    public override string ToString()=>"ZEV voice request (redacted)";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ZevPrivateVoiceReply(
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Text=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Audio=null)
{
    public override string ToString()=>"ZEV voice reply (redacted)";
}

public static class ZevPrivateVoicePolicy
{
    private static bool Text(string? text,int max)=>!string.IsNullOrWhiteSpace(text)&&text.Length<=max&&
        !text.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t'));

    private static bool Encoded(string? audio,int limit)=>audio is {Length:>0}&&audio.Length<=4*((limit+2)/3)&&
        !audio.Any(char.IsWhiteSpace)&&Base64.IsValid(audio,out var bytes)&&bytes>0&&bytes<=limit&&bytes%2==0;

    public static bool Valid(string operation,ZevPrivateVoiceRequest input)=>
        input.Language is "el-GR" or "en-US" && operation switch
        {
            "transcribe"=>input.Text is null&&Encoded(input.Audio,16_000*2*20),
            "answer"=>input.Audio is null&&Text(input.Text,2_000),
            "speak"=>input.Audio is null&&Text(input.Text,800),
            _=>false
        };

    public static bool ValidReply(string operation,ZevPrivateVoiceReply reply)
    {
        if(operation=="transcribe")return reply.Audio is null&&(reply.Text==""||Text(reply.Text,2_000));
        if(operation=="answer")return reply.Audio is null&&Text(reply.Text,800);
        if(operation!="speak"||reply.Text is not null||!Encoded(reply.Audio,4_000_000))return false;
        Span<byte> header=stackalloc byte[12];
        return reply.Audio!.Length>=60&&Convert.TryFromBase64Chars(reply.Audio.AsSpan(0,16),header,out var n)
            &&n==12&&header[..4].SequenceEqual("RIFF"u8)&&header[8..].SequenceEqual("WAVE"u8);
    }
}
