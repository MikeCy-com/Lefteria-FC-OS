import Foundation

@main
struct ClubPollChecks {
    static func main() throws {
        let owner = "lefteria_fc_academy"
        let id = UUID(uuidString:"01ae4000-0611-4100-a000-000000000001")!
        let a = UUID(uuidString:"01ae4000-0611-4100-a000-000000000002")!
        let b = UUID(uuidString:"01ae4000-0611-4100-a000-000000000003")!
        let first: Payload = ["id":a.uuidString,"label":"Α","votes":1,"percent":100]
        let second: Payload = ["id":b.uuidString,"label":"Β","votes":0,"percent":0]
        let now = ISO8601DateFormatter().date(from:"2028-01-03T10:00:00Z")!
        let row: Payload = ["id":id.uuidString,"organization_id":owner,"audience":"academy",
                            "question":"Πότε;","allowed_roles":[String](),"is_active":true,
                            "multi_choice":false,"options":[first,second],"total_votes":1,
                            "user_vote":NSNull(),"expires_at":"2028-01-04T10:00:00Z"]
        func reject<T>(_ action: () throws -> T) {
            do { _ = try action() } catch { return }
            fatalError("Invalid ballot accepted")
        }
        func change(_ key: String,_ value: Any) throws -> ClubPolls.Poll {
            var data = row
            data[key] = value
            return try ClubPolls.read(data,owner:owner,role:"parent")
        }
        for role in ["parent","player","coach","management"] {
            var data = row
            data["allowed_roles"] = [role]
            let page = try ClubPolls.page(Record(["polls":[data]]),owner:owner,role:role,now:now)
            precondition(page.count == 1 && page[0].previous.isEmpty)
            reject { try ClubPolls.read(data,owner:"lefteria_fc",role:role) }
            reject { try ClubPolls.read(data,owner:owner,role:role == "parent" ? "player" : "parent") }
            reject { try ClubPolls.page(Record(["polls":[data,data]]),owner:owner,role:role,now:now) }
            let closed = try ClubPolls.page(Record(["polls":[data]]),owner:owner,role:role,now:page[0].expires!)
            precondition(closed.isEmpty)
        }
        precondition(ClubPolls.listPath(owner) == "/api/mobile/polls?organization_id="+owner)
        precondition(ClubPolls.listPath("all") == nil)
        let poll = try ClubPolls.read(row,owner:owner,role:"parent")
        precondition(poll.votePath == "/api/mobile/polls/"+id.uuidString.lowercased()+"/vote?organization_id="+owner)
        precondition(poll.canSubmit(poll,[a],at:now))
        precondition(!poll.canSubmit(poll,[a],at:poll.expires!))
        precondition(poll.command([],at:now) == nil && poll.command([id],at:now) == nil)
        precondition(poll.command([a,b],at:now) == nil)
        let changed = try change("question","Πού;")
        let reordered = try change("options",[second,first])
        let results = try change("total_votes",2)
        precondition(!poll.canSubmit(changed,[a],at:now))
        precondition(!poll.canSubmit(reordered,[a],at:now))
        precondition(poll.canSubmit(results,[a],at:now))
        let voted = try change("user_vote",[b.uuidString])
        precondition(!poll.canSubmit(voted,[a],at:now) && voted.command([b],at:now) == nil)
        precondition(voted.command([a],at:now) == [a.uuidString.lowercased()])
        let multi = try change("multi_choice",true)
        precondition(multi.command([b,a],at:now) == [a.uuidString.lowercased(),b.uuidString.lowercased()])
        let unlimited = try change("expires_at",NSNull())
        precondition(unlimited.open(poll.expires!))
        reject { try change("expires_at","later") }
        reject { try change("is_active",false) }
        reject { try change("options",[first,first]) }
        reject { try change("user_vote",[id.uuidString]) }
        reject { try change("user_vote",[a.uuidString,b.uuidString]) }
        reject { try change("audience","first_team") }
        print("Club poll checks passed")
    }
}
