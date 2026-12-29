import Foundation

@main
struct SchoolNoticeChecks {
    static func main() {
        let code = "PX-A1B2C3D4E5F6"
        func row(_ id: Any, seen: Any = false, kind: String = "active", date: String = "2026-12-25T22:30:01.123456Z") -> [String:Any] {
            ["id":id, "kind":kind, "seen":seen, "occurred_at":date]
        }
        func parse(_ rows: [[String:Any]], owner: String? = nil, through: Int64 = 0) -> SchoolNotices? {
            SchoolNotices(["notices":rows, "school_code":owner ?? code],code:code,through:through)
        }
        precondition(parse([])?.unread == 0)
        let page = parse([row(12),row(10,seen:true,kind:"welcome",date:"2026-12-25T20:00:00+00:00")],through:10)
        precondition(page?.unread == 1 && page?.items.first?.date == "26/12/2026 00:30")
        precondition(page?.items.first?.matches("ΣΥΝΔΡΟΜΗ 26/12") == true)
        precondition(page?.items.first?.matches("πληρωμή") == false)
        precondition(page?.unread == 1 && page?.items.first?.id == 12)
        let review = page!.review(actor:"actor",code:code,topic:.all,query:"")!
        precondition(review.count == 1 && review.through == 12)
        precondition(review.matches(page!,actor:"actor",code:code,topic:.all,query:""))
        precondition(!review.matches(page!,actor:"other",code:code,topic:.all,query:""))
        precondition(!review.matches(page!,actor:"actor",code:"PX-000000000000",topic:.all,query:""))
        precondition(!review.matches(page!,actor:"actor",code:code,topic:.all,query:"search"))
        precondition(page?.review(actor:"actor",code:code,topic:.membership,query:"") == nil)
        precondition(page?.review(actor:"",code:code,topic:.all,query:"") == nil)
        let after = parse([row(13),row(12,seen:true)],through:review.through)!
        precondition(after.unread == 1 && !review.matches(after,actor:"actor",code:code,topic:.all,query:""))
        let kinds = ["welcome","age_review","available","submitted","reviewing","declined","closed","withdrawn",
                     "pending","active","expires_soon","inactive"]
        let grouped = parse(kinds.enumerated().map { row(12-$0.offset,seen:$0.offset==3,kind:$0.element) })!
        precondition(grouped.filtered(.account,unreadOnly:false).map(\.id) == [12,11,10])
        precondition(grouped.filtered(.request,unreadOnly:true).map(\.id) == [8,7,6,5])
        precondition(grouped.filtered(.membership,unreadOnly:true).map(\.id) == [4,3,2,1])
        precondition(grouped.filtered(.membership,unreadOnly:false,query:"ληγει").map(\.id) == [2])
        precondition(grouped.readThrough(.all,query:"") == 12 && grouped.unread == 11)
        precondition(grouped.readThrough(.membership,query:"") == nil && grouped.readThrough(.all,query:" ") == nil)
        precondition(parse([row(10)],through:10) == nil)
        precondition(parse([row(10)],owner:"PX-111111111111") == nil)
        precondition(parse([row(10),row(10)]) == nil && parse([row(2),row(3)]) == nil)
        precondition(parse([row("1")]) == nil && parse([row(true)]) == nil && parse([row(0)]) == nil)
        precondition(parse([row(1,kind:"unexpected")]) == nil && parse([row(1,seen:"true")]) == nil)
        precondition(parse([row(1,date:"invalid")]) == nil)
        precondition(parse((1...31).reversed().map { row($0) }) == nil)
        print("PlayerX notice checks passed on Swift")
    }
}
