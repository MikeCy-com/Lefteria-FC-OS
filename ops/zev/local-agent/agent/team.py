"""Specialists in one private research cycle. Only the researcher receives a fetch capability."""
from functools import partial

from agent import learning, os_map, ranker


# Fixed journeys from the installed inventory. Nothing here is an HTTP target.
PROJECTS = {
    "Lefteria FC OS": (
        ("/", "GetPublicNews"), ("/news/[slug]", "GetPublicNewsArticle"), ("/admin/news", "GetAdminWebsiteNews")),
    "PlayerX": (
        ("/playerx", "PlayerXNextLesson"), ("/admin/playerx", "ReadAdminPlayerXAgents"),
        ("/admin/playerx", "ReadAdminPlayerXProgress")),
    "FootVers": (
        ("/footvers-admin", "ReadFootVersOfficialPages"), ("/footvers-admin", "ReadFootVersControls"),
        ("/footvers-admin", "ListFootVersReports")),
}
SURFACES = {
    "public": ("Website SEO", "Test titles and canonical links for public articles. Keep previews, private "
               "records and youth profiles out of search indexes."),
    "admin": ("Admin marketing", "Improve content review or marketing approval. Measure completion steps "
              "in a staff fixture. Retain role checks and human signoff."),
    "mobile_web": ("Mobile web speed", "Compare request count and loading time on the same simulated phone "
                   "before and after one change. Never share a private cache."),
    "native": ("Native app speed", "Compare time to first usable screen on a fixed test device with the "
               "same identity and network. Keep login and consent gates."),
}


def project_checks():
    """Look for page → GET → handler links. Missing static evidence needs inspection, not an outage alert."""
    data = os_map._load()
    drift = {target for code, target, _ in data["findings"] if code == "client_drift"}
    checks = {}
    for project, journeys in PROJECTS.items():
        gaps = []
        for page, operation in journeys:
            if page not in data["pages"]:
                gaps.append(f"Check route {page}")
            elif operation not in data["pages"][page]:
                gaps.append(f"Trace {operation} from {page}")
            elif (operation in drift or operation not in data["operations"]
                  or data["operations"][operation][0] != "GET"):
                gaps.append(f"Compare client and contract for {operation}")
            elif not data["handlers"].get(operation):
                gaps.append(f"Locate the handler for {operation}")
        checks[project] = {"mapped": len(journeys) - len(gaps), "total": len(journeys), "gaps": gaps}
    return checks


def annotate(body, checks):
    """Keep local checks separate from the model's evidence. Respect the 1,000 UTF-16 unit board limit."""
    counts = [f"{project} {row['mapped']}/{row['total']}" for project, row in checks.items()]
    result = body.strip() + "\nStatic page/API links · " + " · ".join(counts) + " · Live status unknown"
    for project, row in checks.items():
        if row["gaps"]:
            detail = f"\n{project} · {row['gaps'][0]}"
            if len((result + detail).encode("utf-16-le")) <= 2000:
                result += detail
    return result


def record(state, stage, failure, elapsed_ms):
    # A bounded, content-free window. A timeout is a symptom, never proof of a code defect.
    recent = state.setdefault("observed", [])
    recent.append([stage, failure, min(2_147_483_647, max(0, int(elapsed_ms)))])
    del recent[:-32]


def diagnostics(state):
    recent = state.get("observed", [])
    issue, stage = "none", "code"
    for kind, failure, duration in reversed(recent):
        if failure or duration >= 30_000:
            issue, stage = failure or "slow", kind
            break
    return {"attempts": len(recent), "verified": sum(not row[1] for row in recent),
            "average_ms": sum(row[2] for row in recent) // max(1, len(recent)),
            "slow": sum(row[2] >= 30_000 for row in recent), "issue": issue, "issue_stage": stage}


def report(state):
    scores = ranker.summary(state)
    if state.get("profile") != "focused":
        scores["active"] = False
    return {**os_map.summary(), **diagnostics(state), **scores,
            "focus": state.get("focus", "zev")}


class Architect:
    """Rotate through the structural inventory. Keep local evidence off the search network."""

    @staticmethod
    def plan(state, index):
        module = os_map.context(index)
        state["focus"] = module["module"]
        return {"workflow": module, "observed": diagnostics(state), "static_links": project_checks(),
                "target_project": tuple(PROJECTS)[index % len(PROJECTS)],
                "target_surface": os_map.surface_context(index)}


class Researcher:
    def __init__(self, fetch):
        self.fetch = fetch

    def gather(self, public_query):
        pages = self.fetch(public_query, compose=True)
        if not pages:
            raise learning.ResearchGap("research")
        return pages

    @staticmethod
    def select(state, topic, pages, profile, limit):
        if profile == "focused":
            return ranker.select(state, topic, pages, limit)
        return learning.select(pages, topic, "opening", limit)


class Developer:
    @staticmethod
    def reference(plan, topic):
        """Keep a public study topic separate from the product-surface rotation."""
        return (
            "Study this official reference topic using only the supplied excerpts. "
            "Propose one small, reversible application improvement or Greek response-writing guideline, "
            "with an observable test. Preserve names, numbers, negation and code identifiers. "
            "The local workflow is context, not proof that the reference applies. "
            "Respect source versions and require an installed-version compatibility check for rolling manuals. "
            "Admit missing evidence. Never claim training, a code change, deployment or a measured gain.",
            {"reference_topic": topic, "architecture": {"workflow": plan["workflow"],
                                                        "observed": plan["observed"]}})

    @staticmethod
    def brief(plan, function):
        instruction = (
            "You are the developer. Treat the local architect's inventory and timings as observations. "
            "Choose a concrete improvement for the assigned target. Distinguish a hypothesis from a "
            "confirmed issue. Specify the affected workflow, a regression check, a measurable expected "
            "result and a reversible change. Never claim a change ran or expose private source.")
        if function:
            instruction += " The assigned target is the installed ZEV function."
            payload = {"installed_function": function,
                       "architecture": {key: plan[key] for key in ("workflow", "observed")}}
        else:
            surface = plan["target_surface"]["surface"]
            payload = {"architecture": plan}
            instruction += (
                " Propose one test for the target project and surface. The static inventory is a starting point. "
                "The example route or file may belong to a different project. Check for gaps before assuming a "
                "workflow exists. Timings refer to the research worker only. "
                "Do not infer site availability, speed, rankings, traffic or conversions. " + SURFACES[surface][1])
        return instruction, payload


class Coach:
    @staticmethod
    def article(project):
        # Editorial content never needs the internal map, diagnostics or code.
        return ("Write an original short football article for the named audience. Supply a headline and one "
                "complete paragraph with a concrete example and a practical next step. Do not write an outline, "
                "invent club news, quote a person, name players, advertise an offer or claim product features. "
                "Give the editor a separate fact or suitability check before publication.",
                {"audience": project})

    @staticmethod
    def brief(kind):
        return ("You are the football coach. Give one observable decision a player can practise. "
                "Tie feedback to the outcome. Keep instructions feasible and avoid medical advice. "
                "Use the requested format.", {"coaching_format": kind})


class Tester:
    """A fresh reviewer gets only the final artifact and evidence, never the writer's chat or memory."""

    def __init__(self, review):
        self.review = review

    def check(self, topic, body, material, model):
        return self.review(topic, body, material, partial(model, compose=True))


def verify_selection(state, topic, pages, material, ranked, verified, profile, revision):
    """Attribute a verified miss to the learned ranker before withdrawing the packaged fallback."""
    if state.get("gap") and profile == "focused" and learning.regression(material, ranked, verified):
        ranker.withdraw(state)
        shipped = learning.select(pages, topic, "focused", 1100)
        if learning.regression(material, shipped, verified):
            state["blocked"] = revision
            learning.activate(state, "opening", revision)
    ranker.learn(state, topic, pages, verified)
