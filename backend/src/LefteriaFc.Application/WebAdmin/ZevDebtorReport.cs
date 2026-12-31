namespace LefteriaFc.Application.WebAdmin;

public sealed record ZevDebtorRow(Guid FeeId,string PlayerId,string PlayerName,DateOnly DueDate,long AmountCents,string Status);
public sealed record ZevDebtorReport(DateOnly Month,string Currency,int Offset,DateTimeOffset ObservedAt,int Total,
    int OpenCount,int ReviewCount,long OpenCents,long ReviewCents,int? NextOffset,IReadOnlyList<ZevDebtorRow> Rows);

public static class ZevDebtorPolicy
{
    public const int PageSize=100;
    public const int MaxOffset=100000;
    public static bool ValidFilter(DateOnly month,int offset)=>
        month.Day==1&&month.Year is >=2020 and <=2100&&offset is >=0 and <=MaxOffset;

    public static bool Valid(ZevDebtorReport r,DateOnly month,int offset)
    {
        if(!ValidFilter(month,offset)||r.Month!=month||r.Currency!="EUR"||r.Offset!=offset||
           r.Total<0||r.OpenCount<0||r.ReviewCount<0||
           (long)r.OpenCount+r.ReviewCount!=r.Total||
           r.OpenCents is <0 or >ZevMonitorPolicy.MaxRevision||
           r.ReviewCents is <0 or >ZevMonitorPolicy.MaxRevision||
           r.Rows is null||r.Rows.Count!=Math.Min(PageSize,Math.Max(0,r.Total-offset))||
           r.Rows.Select(x=>x.FeeId).Distinct().Count()!=r.Rows.Count||
           r.Rows.Select(x=>x.PlayerId).Distinct(StringComparer.Ordinal).Count()!=r.Rows.Count)
            return false;
        int? next=offset+PageSize<r.Total&&offset+PageSize<=MaxOffset?offset+PageSize:null;
        if(r.NextOffset!=next)return false;
        foreach(var row in r.Rows)
            if(row.FeeId==Guid.Empty||string.IsNullOrWhiteSpace(row.PlayerId)||row.PlayerId.Length>128||
               row.PlayerId.Any(char.IsControl)||string.IsNullOrWhiteSpace(row.PlayerName)||row.PlayerName.Length>500||
               row.PlayerName.Any(char.IsControl)||row.DueDate.Year!=month.Year||row.DueDate.Month!=month.Month||
               row.AmountCents is <1 or >100000000||row.Status is not ("issued" or "review_required"))
                return false;
        var open=r.Rows.Where(x=>x.Status=="issued").ToArray();
        var review=r.Rows.Where(x=>x.Status=="review_required").ToArray();
        return open.Length<=r.OpenCount&&review.Length<=r.ReviewCount&&
            open.Sum(x=>x.AmountCents)<=r.OpenCents&&review.Sum(x=>x.AmountCents)<=r.ReviewCents&&
            (r.Rows.Count!=r.Total||open.Length==r.OpenCount&&review.Length==r.ReviewCount&&
                open.Sum(x=>x.AmountCents)==r.OpenCents&&review.Sum(x=>x.AmountCents)==r.ReviewCents);
    }
}
