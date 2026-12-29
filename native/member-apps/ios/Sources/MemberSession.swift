import Foundation
import Combine
import UIKit

@MainActor
final class MemberSession: ObservableObject {
    enum Screen {
        case signIn, register, sms, identities, consent, home, checking, blocked
        case calendar, announcements, subscription, lesson, classroom, weekly, enrollment, unit, questions, score
    }
    static let clubRoles = ["player":"Παίκτης", "parent":"Γονέας", "coach":"Προπονητής", "management":"Διοίκηση"]
    private let transport = MemberAPI()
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
    private(set) var organization: ClubWorkspace?
    @Published private(set) var organizationFilter: String?
    @Published private(set) var pendingOnly = false
    @Published private(set) var activeReplies: ClubAgenda.ResponseTarget?
    @Published private(set) var staffReplies: ClubAgenda.Replies?
    @Published private(set) var agendaRevision = 0
    @Published private(set) var archive: ClubAnnouncements?
    @Published private(set) var noticeQuery = ""
    @Published private(set) var fullNotice: (id:String, body:String)?
    private var noticeGeneration = 0
    var agendaReady: Bool {
        !Client.school && Self.clubRoles[role] != nil &&
            (role != "management" || organization?.requiresSelection == false)
    }
    var scheduleTitle: String { ClubAgenda.titles[role] ?? "Πρόγραμμα" }
    func filterOrganization(_ id: String?) {
        guard screen == .home, role == "management", let organization, organization.combined,
              id.map(organization.allows) ?? true else { return }
        organizationFilter = id
    }
    func visibleRows(_ key: String) -> [Record] {
        let rows = result.rows(key)
        guard let organizationFilter else { return rows }
        return rows.filter { $0["organization_id"] == organizationFilter }
    }
    private var identity = ""
    private(set) var result = Record([:])
    private(set) var pageOffset = 0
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
        if screen == .announcements {
            closeNotice()
            archive = nil
            if view != .announcements { noticeQuery = "" }
        }
        activeReplies = nil
        staffReplies = nil
        pendingOnly = false
        if view == .calendar || view == .announcements { agendaRevision += 1 }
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
                else if signedIn && path == "/api/mobile/management/workspace" {
                    organization = nil
                    organizationFilter = nil
                    home()
                }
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
            available = r.options("available_roles").filter { Self.clubRoles[$0] != nil && $0 != current }
            organization = nil
            organizationFilter = nil
            if !Client.school && role == "management" {
                consent = nil
                send("/api/mobile/management/workspace") { [self] data in
                    organization = ClubWorkspace(data)
                    home()
                }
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
        identity = ""; organization = nil; organizationFilter = nil; available = []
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
        guard role == "management", screen == .home, let current = organization,
              !current.combined, current.options.contains(id) else { return }
        send("/api/mobile/management/organization","POST",["organization_id":id]) { [self] r in
            guard let next = ClubWorkspace(r), next.owner == id else { throw ApiError.denied }
            organization = next
            organizationFilter = nil
            home()
        }
    }
    private func closeNotice() {
        fullNotice = nil
        noticeGeneration += 1
    }
    func searchNotices(_ value: String) {
        guard screen == .announcements else { return }
        closeNotice()
        noticeQuery = String(value.prefix(120))
    }
    var matchingNotices: [ClubAnnouncements.Notice] {
        archive?.visible.filter { $0.matches(noticeQuery) } ?? []
    }
    private func noticeRead(_ path: String, consume: @escaping (Record) throws -> Void) {
        guard agendaReady, signedIn, !identity.isEmpty, !revisit, !busy,
              screen == .home || screen == .announcements else { return }
        let viewer = role, actor = identity, filter = organizationFilter, scope = organization
        let origin = screen, page = agendaRevision
        send(path) { [self] response in
            guard screen == origin, agendaRevision == page, !revisit, signedIn, agendaReady,
                  role == viewer, identity == actor, organization == scope, organizationFilter == filter
            else { return }
            try consume(response)
        }
    }
    func announcements(_ offset: Int = 0) {
        guard ClubAnnouncements.validOffset(offset), !busy else { return }
        closeNotice()
        noticeRead("/api/mobile/app/announcements?offset=\(offset)") { [self] result in
            guard let page = ClubAnnouncements(result,offset:offset,role:role,
                                               scope:organization,filter:organizationFilter)
            else { throw ApiError.denied }
            show(.announcements)
            archive = page
        }
    }
    func toggleNotice(_ item: ClubAnnouncements.Notice) {
        guard screen == .announcements, !busy, item.expandable, matchingNotices.contains(item) else { return }
        let closing = fullNotice?.id == item.id
        closeNotice()
        if closing { return }
        let generation = noticeGeneration
        noticeRead(item.path) { [self] response in
            guard generation == noticeGeneration, matchingNotices.contains(item) else { return }
            guard let text = item.fullText(response) else { throw ApiError.denied }
            fullNotice = (item.id,text)
        }
    }
    func calendar(_ month: String = ClubAgenda.current(), _ child: String = "", _ offset: Int = 0,
                  keepFilter: Bool = false) {
        guard agendaReady, let path = ClubAgenda.path(role,month: month,child: child,offset: offset)
        else { return }
        let pending = keepFilter && pendingOnly
        send(path) { [self] r in
            guard !revisit else { return }
            guard ClubAgenda.accepts(r,role: role,identity: identity,workspace: organization,
                                    month: month,child: child) else { throw ApiError.denied }
            pageOffset = offset
            show(.calendar,r)
            pendingOnly = pending
        }
    }
    func changeMonth(_ delta: Int) {
        guard let month = ClubAgenda.month(result["month"],shift: delta) else { return }
        calendar(month,result["selected_player_id"],keepFilter:delta == 0)
    }
    func togglePending() {
        guard screen == .calendar, !busy, ["player","parent"].contains(role) else { return }
        pendingOnly.toggle()
        agendaRevision += 1
    }
    func responseTarget(_ item: Record, _ offset: Int = 0) -> ClubAgenda.ResponseTarget? {
        ClubAgenda.ResponseTarget(item,role:role,workspace:organization,filter:organizationFilter,offset:offset)
    }
    func responses(_ target: ClubAgenda.ResponseTarget) {
        guard screen == .calendar, !busy, !revisit, signedIn, agendaReady,
              result["role"] == role, result["identity_id"] == identity,
              visibleRows("items").contains(where: { responseTarget($0,target.offset) == target })
        else { return }
        let actor = identity, currentRole = role, scope = organization, filter = organizationFilter
        let month = result["month"], offset = pageOffset
        staffReplies = nil
        activeReplies = target
        agendaRevision += 1
        send(target.path) { [self] data in
            guard screen == .calendar, !revisit, signedIn, activeReplies == target,
                  actor == identity, currentRole == role, scope == organization, filter == organizationFilter,
                  result["month"] == month, pageOffset == offset else { return }
            guard let page = ClubAgenda.Replies(data,target:target) else { throw ApiError.denied }
            staffReplies = page
        }
    }
    func changeResponses(_ offset: Int) {
        guard let active = activeReplies,
              offset == active.offset - 200 || offset == staffReplies?.next,
              let item = visibleRows("items").first(where: { responseTarget($0,active.offset) == active }),
              let target = responseTarget(item,offset) else { return }
        responses(target)
    }
    func closeResponses() {
        guard !busy, activeReplies != nil else { return }
        staffReplies = nil
        activeReplies = nil
        agendaRevision += 1
        calendar(result["month"],"",pageOffset)
    }
    func reply(_ item: Record, _ status: String) {
        let selected = result["selected_player_id"]
        guard screen == .calendar, agendaReady, ["going","not_going","maybe"].contains(status),
              ClubAgenda.canReply(item,role: role,selected: selected),
              result.rows("items").contains(where: {
                  $0["id"] == item["id"] && $0["kind"] == item["kind"] &&
                  $0["organization_id"] == item["organization_id"] && ClubAgenda.canReply($0,role: role,selected: selected)
              }) else { return }
        let data = ["player_id":selected,"event_id":item["id"],"event_type":item["kind"],"status":status]
        send("/api/mobile/availability","POST",data) { [self] r in
            guard data.allSatisfy({ r[$0.key] == $0.value }) else { throw ApiError.changed }
            calendar(result["month"],selected,pageOffset,keepFilter:true)
        }
    }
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
