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
        var quiz = MemberForm.Quiz(ids,sizes:[2,2,3])!
        precondition(quiz.position == 0 && !quiz.move(4) && !quiz.choose(0,-1) && !quiz.choose(0,2))
        precondition(quiz.choose(0,0) && quiz.move(2) && !quiz.choose(0,1) && quiz.choose(2,2))
        precondition(quiz.move(3) && quiz.reviewing && quiz.missing == [2] && quiz.take() == nil)
        precondition(quiz.move(1) && quiz.choose(1,1) && quiz.take() == nil)
        precondition(quiz.move(2) && quiz.choose(2,0) && quiz.move(3))
        precondition(quiz.take() == [0,1,0] && quiz.take() == nil && !quiz.move(0))
        precondition(MemberForm.Quiz(ids,sizes:[2,0,1]) == nil && MemberForm.Quiz(ids,sizes:[2]) == nil)
        var full = MemberForm.Quiz((0..<50).map(String.init),sizes:Array(repeating:2,count:50))!
        precondition(full.move(49) && full.choose(49,0) && full.move(50) && full.missing.count == 49)
        print("Member forms, quiz steps, corrections, order and single submission passed on Swift")
    }
}
