import Foundation

@main
struct ClubDirectoryChecks {
    static func main() throws {
        let academy = "lefteria_fc_academy", team = "lefteria_fc"
        let youth: Payload = ["organization_id":academy,"id":"u12","name":"Κ12","kind":"academy_group"]
        let first: Payload = ["organization_id":team,"id":"senior","name":"Πρώτη ομάδα","kind":"team"]
        let data = Record(["ready":true,"groups":[youth,first]])
        let all = try ClubChat.rooms(data) { _ in true }
        let narrowed = try ClubChat.rooms(data) { $0 == academy }
        precondition(all.count == 2 && narrowed.map(\.id) == [academy+"/u12"])
        for bad in [Record(["ready":false,"groups":[youth]]),Record(["ready":true,"groups":[youth,youth]]),
                    Record(["ready":true,"groups":[youth.merging(["id":"../senior"]) { _,v in v }]])] {
            precondition((try? ClubChat.rooms(bad) { _ in true }) == nil)
        }
        let room = all[0]
        precondition(room.path(role:"parent",teamOnly:false) == "/api/mobile/chat/groups/"+academy+"/u12/messages?channel=shared")
        for role in ["coach","player","management"] {
            precondition(room.path(role:role,teamOnly:true)?.hasSuffix("channel=players") == true)
        }
        precondition(room.path(role:"parent",teamOnly:true) == nil && room.path(role:"fan",teamOnly:false) == nil)
        var item: Payload = ["organization_id":academy,"group_id":"u12","channel":"shared",
                             "id":"01ae4000-0611-4100-a000-000000000001","is_deleted":false,
                             "sender_name":"Νίκος","content":"Στις έξι","created_at":"2027-01-04T16:00:00.000Z"]
        let feed = Record(["channel":"shared","messages":[item],"next_offset":1])
        let batch = try ClubChat.Page(feed,room:room,teamOnly:false,offset:0)
        precondition(batch.next == 1 && batch.messages.first?.body == "Στις έξι")
        precondition((try? ClubChat.Page(feed,room:all[1],teamOnly:false,offset:0)) == nil)
        precondition((try? ClubChat.Page(feed,room:room,teamOnly:true,offset:0)) == nil)
        precondition((try? ClubChat.Page(feed,room:room,teamOnly:false,offset:1)) == nil)
        item["is_deleted"] = true
        precondition((try? ClubChat.Message(item,room:room,teamOnly:false)) == nil)
        item["content"] = ""
        let removed = try ClubChat.Message(item,room:room,teamOnly:false)
        precondition(removed.deleted && removed.body.isEmpty)
        precondition(ClubChat.validBody("Καλημέρα!") && !ClubChat.validBody(" ") && !ClubChat.validBody("a\nb"))
        precondition(!ClubChat.validBody(String(repeating:"a",count:10001)))
        print("Club OS group access, channels and pages passed")
    }
}
