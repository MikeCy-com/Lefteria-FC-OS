import Foundation

@main
struct ClubPrivateChecks {
    typealias Viewer = ClubPrivate.Viewer
    typealias Channel = ClubPrivate.Channel
    typealias Thread = ClubPrivate.Conversation
    static let actor = "c6000000-0000-4000-8000-000000000001"
    static let partner = "c6000000-0000-4000-8000-000000000002"
    static let outsider = "c6000000-0000-4000-8000-000000000003"
    static let threadID = "c6000000-0000-4000-8000-000000000004"
    static let academy = "lefteria_fc_academy", first = "lefteria_fc"
    static let parent = Viewer(actor,role:"parent")!
    static let player = Viewer(actor,role:"player")!
    static let coach = Viewer(actor,role:"coach")!
    static let management = Viewer(actor,role:"management")!

    static func rejects<T>(_ call: () throws -> T) {
        do { _ = try call(); preconditionFailure("Unexpectedly accepted a mismatched private response") }
        catch { }
    }

    static func conversation(_ changes: Payload = [:]) -> Payload {
        let base: Payload = ["id":threadID,"organization_id":academy,"group_id":"U12",
                             "partner_id":partner,"partner_role":"coach","partner_name":"Δοκιμή",
                             "status":"pending","is_initiator":false]
        return base.merging(changes) { _,right in right }
    }

    static func incoming(_ row: Payload,as viewer: Viewer) throws -> Thread {
        try ClubPrivate.inbox(Record(["conversations":[row]]),viewer:viewer) { _ in true }[0]
    }

    static func contacts(_ room: ClubChat.Room,_ other: ClubChat.Room) throws {
        precondition(Viewer(actor,role:"fan") == nil && Viewer(nil,role:"parent") == nil)
        precondition(Viewer("00000000-0000-0000-0000-000000000000",role:"management") == nil)
        precondition(!player.canInvite && player.contactsPath(room) == nil)
        precondition(parent.contactsPath(room) == "/api/mobile/private/contacts?organization="+academy+"&group=U12")
        let person: Payload = ["id":partner,"name":"Δοκιμή","role":"coach"]
        let page = Record(["contacts":[person]])
        let list = try ClubPrivate.ContactList(page,viewer:parent,room:room) { $0 == academy }
        let recipient = list.people[0]
        let payload = list.invitation(recipient,as:parent,in:room) { $0 == academy }
        precondition(payload?["recipient_id"] as? String == partner && payload?["group_id"] as? String == "U12")
        precondition(payload?["organization_id"] as? String == academy)
        precondition(list.invitation(recipient,as:parent,in:other,allowed:{_ in true}) == nil)
        precondition(list.invitation(recipient,as:coach,in:room,allowed:{_ in true}) == nil)
        precondition(list.invitation(recipient,as:parent,in:room,allowed:{_ in false}) == nil)
        rejects { try ClubPrivate.ContactList(page,viewer:player,room:room) { _ in true } }
        rejects { try ClubPrivate.ContactList(page,viewer:management,room:room) { _ in false } }
        for change: Payload in [["role":"parent"],["role":"player"],["role":"unknown"],["id":actor],["name":"\n"]] {
            let item = person.merging(change) { _,v in v }
            rejects { try ClubPrivate.ContactList(Record(["contacts":[item]]),viewer:parent,room:room) { _ in true } }
        }
        let duplicate = Record(["contacts":[person,person]])
        rejects { try ClubPrivate.ContactList(duplicate,viewer:parent,room:room) { _ in true } }
        let athlete = Record(["contacts":[["id":partner,"name":"Δοκιμή","role":"player"]]])
        for staff in [coach,management] {
            let valid = try ClubPrivate.ContactList(athlete,viewer:staff,room:room) { _ in true }
            precondition(valid.people.first?.role == "player")
        }
        try list.verify(Record(conversation(["is_initiator":true])),recipient:recipient)
        for changes: Payload in [["partner_id":outsider],["status":"accepted"],["group_id":"U10"],["organization_id":first],["is_initiator":false]] {
            let raw = conversation(["is_initiator":true].merging(changes) { _,v in v })
            rejects { try list.verify(Record(raw),recipient:recipient) }
        }
    }

    static func invitations() throws {
        let received = try incoming(conversation(),as:player)
        precondition(received.canRespond && received.path == ClubPrivate.conversations+"/"+threadID)
        precondition(Channel.direct(received).path(player,players:false) == nil)
        try received.verifyResponse(Record(conversation(["status":"accepted"])),accepted:true)
        try received.verifyResponse(Record(conversation(["status":"declined"])),accepted:false)
        for updates: Payload in [["group_id":"U10"],["partner_id":outsider],["organization_id":first],
                                 ["id":outsider],["status":"declined"],["is_initiator":true]] {
            let row = conversation(["status":"accepted"].merging(updates) { _,v in v })
            rejects { try received.verifyResponse(Record(row),accepted:true) }
        }
        let pending = try incoming(conversation(["is_initiator":true]),as:coach)
        precondition(!pending.canRespond)
        rejects { try pending.verifyResponse(Record(conversation(["status":"declined"])),accepted:false) }
        let family = try incoming(conversation(["partner_role":"parent","status":"accepted"]),as:parent)
        precondition(!family.canRespond && Channel.direct(family).path(parent,players:false) != nil)
        for update: Payload in [["partner_role":"parent"],["partner_role":"player"],["partner_id":actor],
                                ["partner_id":"invalid"],["organization_id":"other"],["group_id":"../u8"],
                                ["status":"declined"],["is_initiator":true],["is_initiator":1],["id":"bad"]] {
            rejects { try incoming(conversation(update),as:player) }
        }
        let data = Record(["conversations":[conversation(),conversation(["id":outsider,"organization_id":first])]])
        let both = try ClubPrivate.inbox(data,viewer:management) { _ in true }
        let narrow = try ClubPrivate.inbox(data,viewer:management) { $0 == first }
        precondition(both.count == 2 && narrow.map(\.owner) == [first])
        rejects { try ClubPrivate.inbox(Record(["conversations":[conversation(),conversation()]]),viewer:coach) { _ in true } }
    }

    static func history(_ room: ClubChat.Room) throws {
        let channel = Channel.direct(try incoming(conversation(["status":"accepted"]),as:player))
        let member = Viewer(outsider,role:"player")!
        precondition(channel.path(member,players:false) == nil && channel.path(parent,players:false) == nil)
        precondition(channel.path(player,players:true) == nil && channel.path(player,players:false,offset:-1) == nil)
        precondition(channel.path(player,players:false,offset:50) == ClubPrivate.conversations+"/"+threadID+"/messages?offset=50")
        let message: Payload = ["id":UUID().uuidString,"conversation_id":threadID,"sender_id":actor,
                                "sender_name":"Δοκιμή","content":"Καλημέρα","created_at":"2027-01-21T07:00:00.013Z",
                                "version":1,"is_deleted":false]
        func read(_ rows: [Payload],next: Any = NSNull()) throws -> ClubPrivate.Page {
            try ClubPrivate.Page(Record(["messages":rows,"next_offset":next]),channel:channel,viewer:player,players:false,offset:0)
        }
        let peer = message.merging(["sender_id":partner,"id":UUID().uuidString]) { _,v in v }
        let two = try read([message,peer])
        precondition(two.messages.map(\.mine) == [true,false] && two.next == nil)
        try channel.verifySend(Record(message),text:"Καλημέρα",viewer:player,players:false)
        rejects { try channel.verifySend(Record(peer),text:"Καλημέρα",viewer:player,players:false) }
        rejects { try channel.verifySend(Record(message),text:"Άλλο",viewer:player,players:false) }
        rejects { try read([message,message]) }
        rejects { try read([message],next:50) }
        for change: Payload in [["sender_id":outsider],["conversation_id":outsider],["version":true],
                                ["version":0],["content":"\n"],["is_deleted":true],["created_at":"invalid"]] {
            rejects { try read([message.merging(change) { _,v in v }]) }
        }
        let deleted = message.merging(["is_deleted":true,"content":""]) { _,v in v }
        let removed = try read([deleted])
        precondition(removed.messages[0].deleted && removed.messages[0].body.isEmpty)
        let full = (0..<50).map { _ in message.merging(["id":UUID().uuidString]) { _,v in v } }
        let more = try read(full,next:50)
        precondition(more.next == 50)
        rejects { try read(full,next:100) }
        let group = Channel.group(room)
        let players = Channel.group(room,players:true)
        precondition(!group.startsInPlayers && players.startsInPlayers && players.id != group.id)
        precondition(players.path(parent,players:players.startsInPlayers) == nil)
        precondition(group.path(parent,players:true) == nil && group.path(player,players:true) != nil)
        let reactions: [Payload] = [["emoji":"👍","count":3,"mine":true]]
        let metadata: Payload = ["channel":"shared","organization_id":academy,"group_id":"U12","reactions":reactions]
        let shared = message.merging(metadata) { _,v in v }
        let batch = Record(["channel":"shared","messages":[shared],"next_offset":NSNull()])
        let page = try ClubPrivate.Page(batch,channel:group,viewer:parent,players:false,offset:0)
        precondition(page.messages[0].mine && page.messages[0].reactions == "👍 3")
        let privatePage = try read([message.merging(["reactions":reactions]) { _,v in v }])
        precondition(privatePage.messages[0].reactions.isEmpty)
        try group.verifySend(Record(shared),text:"Καλημέρα",viewer:parent,players:false)
        rejects { try group.verifySend(Record(shared),text:"Καλημέρα",viewer:parent,players:true) }
    }

    static func main() throws {
        let youth = ["id":"U12","organization_id":academy,"kind":"academy_group","name":"Κ12"]
        let senior = ["id":"U12","organization_id":first,"kind":"team","name":"Πρώτη ομάδα"]
        let rooms = try ClubChat.rooms(Record(["ready":true,"groups":[youth,senior]])) { _ in true }
        try contacts(rooms[0],rooms[1])
        try invitations()
        try history(rooms[0])
        print("Club OS private chat roles, scoped contacts, consent, ownership, paging and send checks passed")
    }
}
