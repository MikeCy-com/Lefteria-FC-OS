import Foundation

@main
struct MemberFormChecks {
    static func main() {
        let ids = ["b","a","c"]
        precondition(MemberForm.unanswered(ids,answers:["b":0,"other":1]) == [2,3])
        precondition(MemberForm.unanswered(ids,answers:["b":1,"c":0]) == [2])
        precondition(MemberForm.unanswered(ids,answers:["b":1,"c":0,"a":0]) == [])
        precondition(MemberForm.unanswered(["a","a"],answers:[:]) == nil)
        precondition(MemberForm.unanswered([" "],answers:[:]) == nil)
        precondition(MemberForm.missing(phone:"example",registration:false,first:"",last:"",birthday:"") == nil)
        precondition(MemberForm.missing(phone:" ",registration:false,first:"",last:"",birthday:"") != nil)
        precondition(MemberForm.missing(phone:"example",registration:true,first:" ",last:"Δ",birthday:"2000-02-29") != nil)
        for day in ["2001-02-29","2999-01-01","01/01/2000",""] {
            precondition(MemberForm.missing(phone:"example",registration:true,first:"Α",last:"Δ",birthday:day) != nil)
        }
        precondition(MemberForm.missing(phone:"example",registration:true,first:"Α",last:"Δ",birthday:"2000-02-29") == nil)
        precondition(MemberForm.codeReady("012345"))
        for value in ["","1","1234ab","0123456","12 345","１２３４５６"] {
            precondition(!MemberForm.codeReady(value))
        }
        precondition(!MemberForm.codeHint("012345").contains("012345"))
        print("Member form checks passed on Swift")
    }
}
