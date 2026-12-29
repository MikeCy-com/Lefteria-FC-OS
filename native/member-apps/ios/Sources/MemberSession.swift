import Foundation
import Combine
import UIKit

@MainActor
final class MemberSession: ObservableObject {
    enum Screen: Equatable {
        case signIn, register, sms, identities, consent, home, checking, blocked
        case calendar, announcements, subscription, lesson, classroom, weekly, enrollment, unit, questions, score
        #if PLAYER_X
        case reading(ReadingPage)
        #endif
    }
    static let clubRoles = ["player":"Παίκτης", "parent":"Γονέας", "coach":"Προπονητής", "management":"Διοίκηση"]
    private let transport = MemberAPI()
    #if PLAYER_X
    let film = ReadingFilm()
    #endif
    private var token: String?
    private var handoff: Handoff?
    private var consent: Consent?
    private var queued: URL?
    private var revision = 0
    private var launched = false
    private var revisit = false
    private(set) var role = ""
    private(set) var name = ""
    private(set) var available: [String] = []
    private(set) var organization: Record?
    private var identity = ""
    private(set) var schoolCode = ""
    private(set) var result = Record([:])
    private(set) var monthOffset = 0
    @Published private(set) var screen: Screen = .checking
    @Published private(set) var busy = false
    @Published var warning = ""
    @Published var phone = ""
    @Published var code = ""
    @Published var first = ""
    @Published var last = ""
    @Published var birthday = ""
    @Published var answers: [String:Int] = [:]
    var signedIn: Bool { token != nil }
    var external: Bool { Client.school && role == "fan" }
    #if !PLAYER_X
    var clubAppActions: Bool {
        !Client.school && !busy && queued == nil && consent == nil && (screen == .signIn || screen == .home)
    }
    #endif

    private func show(_ view: Screen, _ page: Record = Record([:])) {
        #if PLAYER_X
        if case .reading(.video) = screen { film.close() }
        #endif
        result = page
        warning = ""
        answers = [:]
        screen = view
    }
    func start() {
        guard !launched else { return }
        launched = true
        token = Vault.read()
        if token == nil { show(.signIn) } else { refresh() }
    }
    func suspend() {
        guard token != nil else { return }
        #if PLAYER_X
        // The system picker temporarily owns the screen. No clip is open yet.
        // Its return path makes a fresh, session-scoped guidance request.
        if case .reading(.video) = screen, film.picking { return }
        #endif
        revisit = true
        show(.checking)
    }
    func resume() {
        if revisit && !busy { revisit = false; refresh() }
    }
    private func send(_ path: String, _ method: String = "GET", _ body: Payload? = nil,
                      then: @escaping (Record) throws -> Void) {
        guard !busy else { return }
        busy = true
        revision += 1
        let sent = revision
        warning = ""
        Task {
            defer {
                if !busy && revisit && UIApplication.shared.applicationState == .active { resume() }
                if !busy, let url = queued { queued = nil; route(url) }
            }
            do {
                let received = try await transport.send(path,method,body,token)
                guard revision == sent else { return }
                busy = false
                try then(received)
            } catch {
                guard sent == revision else { return }
                busy = false
                let reason = error as? ApiError ?? .transport
                if reason == .expired { clear() }
                else if signedIn && (reason == .denied || reason == .changed || screen == .checking) { show(.blocked) }
                warning = reason.explanation
            }
        }
    }
    func form(_ register: Bool = false) {
        code = ""; first = ""; last = ""; birthday = ""; handoff = nil
        show(register ? .register : .signIn)
    }
    func sms() {
        let registration = screen == .register
        var body: Payload = ["phone":phone]
        if registration { body["first_name"] = first; body["last_name"] = last; body["birthday"] = birthday }
        handoff = nil
        send(MemberAPI.mobile + (registration ? "register-fan" : "request-otp"),"POST",body) { [self] r in
            guard !r["phone"].isEmpty else { throw ApiError.invalid }
            first = ""; last = ""; birthday = ""; phone = r["phone"]; code = ""
            show(.sms)
        }
    }
    func verify(_ selected: String? = nil) {
        guard code.range(of: "^[0-9]{6}$", options: .regularExpression) != nil else {
            warning = "Συμπλήρωσε τον εξαψήφιο κωδικό."; return
        }
        var body: Payload = ["phone":phone,"code":code]
        if let selected { body["role"] = selected }
        let path = (Client.school ? MemberAPI.playerx + "auth/" : MemberAPI.mobile) + "verify-otp"
        send(path,"POST",body) { [self] r in
            if !Client.school && r.flag("multi_role") { show(.identities,r) }
            else { try accept(r,expected: Client.school ? "fan" : selected) }
        }
    }
    private func accept(_ response: Record, expected: String?) throws {
        let credential = response["token"], current = response["role"]
        guard !credential.isEmpty, expected == nil || expected == current,
              Client.school ? credential.hasPrefix("px1.") : Self.clubRoles[current] != nil
        else { throw ApiError.denied }
        try Vault.store(credential)
        code = ""; phone = ""; token = credential
        refresh()
    }
    func refresh() {
        guard token != nil else { form(); return }
        show(.checking)
        send(Client.school ? MemberAPI.playerx + "auth/me" : MemberAPI.mobile + "me") { [self] r in
            let current = r["role"]
            guard Client.school ? ["fan","player"].contains(current) :
                    Self.clubRoles[current] != nil && r.flag("current_role_available") else {
                clear(); warning = "Ο λογαριασμός δεν είναι διαθέσιμος."; return
            }
            role = current; name = r["name"]
            identity = r[Client.school ? "identity_id" : "id"]
            guard !identity.isEmpty else { throw ApiError.denied }
            let displayCode = r["school_code"]
            schoolCode = Client.school && displayCode.range(of: #"^PX-[0-9A-F]{12}$"#,
                options: .regularExpression) != nil ? displayCode : ""
            available = r.options("available_roles").filter { Self.clubRoles[$0] != nil && $0 != current }
            organization = nil
            if !Client.school && role == "management" {
                consent = nil
                send("/api/mobile/management/workspace") { [self] data in organization = data; home() }
                return
            }
            if consent != nil && current == "player" { show(.consent) }
            else if consent != nil {
                home(); warning = "Η σύνδεση στο PlayerX απαιτεί ενεργό λογαριασμό παίκτη."
            } else { home() }
        }
    }
    func clear() {
        revision += 1
        token = nil; Vault.clear()
        queued = nil; consent = nil; revisit = false; handoff = nil
        role = ""; name = ""; phone = ""; busy = false
        identity = ""; organization = nil; available = []
        schoolCode = ""
        form()
    }
    func logout() {
        show(.checking)
        send(Client.school ? MemberAPI.playerx+"auth/logout" : MemberAPI.mobile+"training-session/logout","POST") { [self] _ in clear() }
    }
    private func open(_ raw: String) {
        guard Client.configured, let url = URL(string: raw) else { warning = ApiError.transport.explanation; return }
        UIApplication.shared.open(url,options: [.universalLinksOnly:true]) { [weak self] opened in
            if !opened { self?.warning = "Η άλλη εφαρμογή δεν είναι διαθέσιμη σε αυτή τη συσκευή." }
        }
    }
    func launchSchool() { open(Client.start) }
    func begin() {
        do { let next = try Handoff(); handoff = next; open(next.request) }
        catch { warning = ApiError.transport.explanation }
    }
    func route(_ url: URL) {
        start()
        guard Client.configured else { return }
        if busy { queued = url; return }
        do {
            if !Client.school {
                if url.absoluteString == Client.club + "/app/open" {
                    consent = nil
                    if token == nil { form() } else { refresh() }
                    return
                }
                consent = try Consent(url)
                if token == nil { form() } else { refresh() }
            } else if url.absoluteString == Client.start {
                if token == nil { form(); begin() } else { refresh() }
            } else {
                guard token == nil, let proof = handoff else { throw ApiError.denied }
                let body = try proof.exchange(url)
                handoff = nil
                send(MemberAPI.playerx+"auth/exchange","POST",body) { [self] r in try accept(r,expected:"player") }
            }
        } catch { warning = "Μη έγκυρη αίτηση. Ξεκίνησε ξανά από το PlayerX." }
    }
    func approve() {
        guard !Client.school, role == "player", let request = consent,
              let data = try? request.approve() else { home(); warning = "Η αίτηση έληξε."; return }
        consent = nil
        send(MemberAPI.mobile+"playerx/authorize","POST",data) { [self] r in
            let url = try request.destination(r)
            home(); open(url)
        }
    }
    func home() {
        consent = nil
        if external {
            show(.checking)
            send(MemberAPI.playerx+"subscription") { [self] r in show(.subscription,r) }
        } else { show(.home) }
    }
    func selectRole(_ choice: String) {
        guard !Client.school, available.contains(choice) else { return }
        consent = nil
        send(MemberAPI.mobile+"switch-role","POST",["role":choice]) { [self] r in
            if r.flag("noop") { refresh() } else { try accept(r,expected:choice) }
        }
    }
    func selectOrganization(_ id: String) {
        guard role == "management", !id.isEmpty else { return }
        send("/api/mobile/management/organization","POST",["organization_id":id]) { [self] r in
            guard r["organization_id"] == id else { throw ApiError.denied }
            organization = r
            home()
        }
    }
    func announcements(_ offset: Int = 0) {
        send("/api/mobile/app/announcements?offset=\(offset)") { [self] r in
            for item in r.rows("announcements") {
                let audience = item["audience"]
                guard ["players","parents","both"].contains(audience),
                      role != "parent" || audience != "players",
                      role != "player" || audience != "parents",
                      role != "management" || organization?["organization_id"] == item["organization_id"]
                else { throw ApiError.denied }
            }
            show(.announcements,r)
        }
    }
    func calendar(_ month: String = "", _ child: String = "", _ offset: Int = 0) {
        var path = "/api/mobile/calendar?offset=\(offset)"
        if !month.isEmpty && month.range(of: "^[0-9]{4}-[0-9]{2}$", options: .regularExpression) != nil { path += "&month="+month }
        if role == "parent", !child.isEmpty, let escaped = child.addingPercentEncoding(withAllowedCharacters:.alphanumerics) {
            path += "&player_id="+escaped
        }
        send(path) { [self] r in
            let selected = r["selected_player_id"]
            guard r["role"] == role, r["identity_id"] == identity,
                  role != "management" || organization?["organization_id"] == r["organization_id"],
                  r["organization_id"].isEmpty || r.rows("items").allSatisfy({ $0["organization_id"] == r["organization_id"] }),
                  child.isEmpty || child == selected,
                  !["player","parent"].contains(role) || r.rows("items").isEmpty ||
                    r.rows("players").contains(where: { $0["id"] == selected }) else { throw ApiError.denied }
            monthOffset = offset
            show(.calendar,r)
        }
    }
    func changeMonth(_ delta: Int) {
        let formatter = DateFormatter()
        formatter.calendar = Calendar(identifier:.gregorian)
        formatter.locale = Locale(identifier:"en_US_POSIX")
        formatter.timeZone = TimeZone(identifier:"Asia/Nicosia")
        formatter.dateFormat = "yyyy-MM"
        guard let date = formatter.date(from:result["month"]),
              let newDate = formatter.calendar.date(byAdding:.month,value:delta,to:date) else { return }
        calendar(formatter.string(from:newDate),result["selected_player_id"])
    }
    func reply(_ item: Record, _ status: String) {
        let selected = result["selected_player_id"]
        guard !item.flag("is_cancelled"), !selected.isEmpty, ["parent","player"].contains(role) else { return }
        let data = ["player_id":selected,"event_id":item["id"],"event_type":item["kind"],"status":status]
        send("/api/mobile/availability","POST",data) { [self] r in
            guard data.allSatisfy({ r[$0.key] == $0.value }) else { throw ApiError.changed }
            calendar(result["month"],selected,monthOffset)
        }
    }
    #if PLAYER_X
    private var readingAllowed: Bool {
        guard signedIn, !busy, !revisit, Client.school else { return false }
        switch screen {
        case .home: return role == "player"
        case .subscription: return external && result["status"] == "active"
        case .reading: return role == "player" || external
        default: return false
        }
    }

    func readingList(_ position: String? = nil) {
        guard readingAllowed else { return }
        show(.reading(.waiting))
        send(MemberAPI.playerx+"reading/guided") { [self] data in
            guard readingAllowed, screen == .reading(.waiting) else { return }
            let guide = try ReadingGuide(data.values)
            if let track = guide.tracks.first(where: { $0.position == position }) {
                show(.reading(.track(track)))
            } else { show(.reading(.list(guide))) }
        }
    }

    func pickedFilm(_ result: Result<URL,Error>) {
        guard readingAllowed, case .reading(.video(let step)) = screen else { return }
        guard case .success(let local) = result, local.isFileURL else {
            readingList(step.position)
            return
        }
        send(MemberAPI.playerx+"reading/guided") { [self] data in
            guard readingAllowed, screen == .reading(.video(step)) else { return }
            guard try ReadingGuide(data.values).contains(step) else { throw ApiError.changed }
            film.open(local)
        }
    }

    func readingStep(_ next: ReadingPage) {
        guard readingAllowed, case .reading(let current) = screen else { return }
        switch (current,next) {
        case let (.list(guide),.track(track)) where guide.tracks.contains(track): break
        case let (.track(track),.tutor(item)) where track.steps.contains(item): break
        case let (.tutor(item),.video(source)) where item == source: break
        case let (.tutor(item),.scan(source,0)) where item == source: break
        case let (.scan(item,_),.tutor(source)) where item == source: break
        case let (.decide(item),.tutor(source)) where item == source: break
        case let (.scan(item,step),.scan(lesson,index))
            where item == lesson && abs(step-index) == 1 && item.lesson.scan.indices.contains(index): break
        case let (.scan(item,2),.decide(lesson)) where item == lesson: break
        case let (.decide(item),.scan(lesson,0)) where item == lesson: break
        default: return
        }
        show(.reading(next))
    }

    func submitReading(_ choice: ReadingLesson.Choice) {
        guard readingAllowed, case .reading(.decide(let step)) = screen,
              let data = try? step.lesson.submission(choice) else { return }
        // A timeout leaves only a read action. Never resend a choice implicitly.
        show(.reading(.waiting))
        send(MemberAPI.playerx+"reading/answer","POST",data) { [self] response in
            guard readingAllowed, screen == .reading(.waiting) else { return }
            let result = try step.lesson.feedback(response.values)
            show(.reading(.feedback(step,choice,result)))
        }
    }
    #endif

    // A validated response holds the owner of the current view. Going home
    // drops both the response and all answers. There is no global team selector.
    var classroomOwner: ClassroomOwner? { ClassroomOwner(rawValue:result["organization_id"]) }
    func article(_ owner: ClassroomOwner) {
        guard owner.allowsLesson(role),
              screen == .home || screen == .subscription ||
                  ((screen == .lesson || screen == .classroom) && classroomOwner == owner)
        else { return }
        let actor = role
        let audience = external ? "player" : role
        let path = external ? MemberAPI.playerx+"lessons/next" : MemberAPI.hub+"learning/next"+owner.query
        send(path) { [self] r in
            guard actor == role, r["audience"] == audience, r["organization_id"] == owner.rawValue else { throw ApiError.denied }
            if let item = r.nested("next") {
                guard item["audience"] == audience, item["organization_id"] == owner.rawValue,
                      !item["id"].isEmpty, !item["revision_id"].isEmpty else { throw ApiError.denied }
            }
            show(.lesson,r)
        }
    }
    func complete(_ item: Record) {
        let audience = external ? "player" : role
        guard screen == .lesson, let owner = classroomOwner, owner.allowsLesson(role),
              item["organization_id"] == owner.rawValue, item["audience"] == audience,
              let current = result.nested("next"), current["id"] == item["id"],
              current["revision_id"] == item["revision_id"] else { return }
        let path = external ? MemberAPI.playerx+"lessons/complete" : MemberAPI.hub+"learning/complete"+owner.query
        send(path,"POST",["content_id":item["id"],"revision_id":item["revision_id"]]) { [self] r in
            guard classroomOwner == owner, r["organization_id"] == owner.rawValue, r["audience"] == audience,
                  r["completed_id"] == item["id"], r["completed_revision_id"] == item["revision_id"]
            else { throw ApiError.changed }
            article(owner)
        }
    }
    func classroom(_ owner: ClassroomOwner) {
        guard screen == .home, owner.allowsClassroom(role) else { return }
        send(MemberAPI.hub+"player-classrooms"+owner.query) { [self] r in
            guard owner.allowsClassroom(role), r["organization_id"] == owner.rawValue,
                  r["audience"] == "player" else { throw ApiError.denied }
            show(.classroom,r)
        }
    }
    func weekly(_ owner: ClassroomOwner, start: Bool = false) {
        guard owner.allowsClassroom(role),
              screen == .home || ((screen == .classroom || screen == .weekly) && classroomOwner == owner),
              !start || (screen == .weekly && !result.flag("started")) else { return }
        send(MemberAPI.hub+"player-quizzes/"+(start ? "start":"next")+owner.query,start ? "POST":"GET") { [self] r in
            guard owner.allowsClassroom(role), r["organization_id"] == owner.rawValue else { throw ApiError.denied }
            if start { weekly(owner) } else { show(.weekly,r) }
        }
    }
    func journey(_ enroll: Bool = false) {
        send(MemberAPI.hub+"training-enrollment"+(enroll ? "/start" : ""),enroll ? "POST":"GET") { [self] r in
            if enroll { journey() }
            else if r["status"] == "enrolled" { delivery("read") }
            else { show(.enrollment,r) }
        }
    }
    func delivery(_ operation: String, locale: String? = nil, replies: [Payload]? = nil) {
        var data: Payload = ["operation":operation]
        if let locale { data["locale"] = locale }
        if let replies { data["answers"] = replies }
        let current = result
        if ["complete","advance","assessment","submit"].contains(operation) {
            data["assignment_id"] = current["assignment_id"]
            data["unit_version_id"] = current["unit_version_id"]
        }
        send(MemberAPI.hub+"training-delivery","POST",data) { [self] r in
            let status = r["status"]
            if ["ready","assessed"].contains(status) || (operation == "complete" && status == "released") {
                guard !current["assignment_id"].isEmpty, r["assignment_id"] == current["assignment_id"],
                      r["unit_version_id"] == current["unit_version_id"] else { throw ApiError.changed }
            }
            show(status == "ready" ? .questions : status == "assessed" ? .score : .unit,r)
        }
    }
    func submit(_ quiz: Record, owner: ClassroomOwner?) {
        let questions = quiz.rows("questions")
        guard !questions.isEmpty, questions.count == answers.count,
              questions.allSatisfy({ answers[$0["id"]] != nil }) else {
            warning = "Απάντησε σε όλες τις ερωτήσεις."; return
        }
        let replies: [Payload] = questions.map { ["question_id":$0["id"], "selected_index":answers[$0["id"]] ?? -1] }
        if screen == .questions && owner == nil { delivery("submit",replies:replies) }
        else if screen == .weekly {
            guard let owner, owner == classroomOwner, owner.allowsClassroom(role), !quiz["id"].isEmpty,
                  result.nested("quiz")?["id"] == quiz["id"] else { return }
            send(MemberAPI.hub+"player-quizzes/submit"+owner.query,"POST",["quiz_id":quiz["id"],"answers":replies]) { [self] r in
                guard classroomOwner == owner, owner.allowsClassroom(role),
                      r["organization_id"] == owner.rawValue, r["quiz_id"] == quiz["id"], r.flag("submitted")
                else { throw ApiError.changed }
                show(.score,r)
            }
        }
    }
}
