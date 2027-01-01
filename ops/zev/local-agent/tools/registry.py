"""Separate operator tools, installation research and model-selectable task tools."""
import time

OPERATOR_ONLY = frozenset({"research", "evolve", "review", "revoke", "due", "export"})
# Only the enabled installation cycle can verify and activate shipped reading and writing methods.
# No planner, article or API body can dispatch these jobs.
PUBLIC_CYCLE = ("code", "improvement", "lesson", "quiz", "game", "session", "drill")
DRAFT_FORMATS = frozenset(PUBLIC_CYCLE[1:]) | {"custom"}
TASK_TOOLS = {
    "metrics": "Local system metrics. No arguments.",
    "read": "Read one scratch filename in name.",
    "write": "Write text to a scratch filename in name, after approval.",
    "diagnose": "Run a trusted diagnostic. name is python or sqlite.",
    "schedule": "Schedule one metrics snapshot, name is minutes from now (1 to 1440).",
}


def execute(step, root, memory, confirm):
    """Validate tool names and inputs again, independently of model output."""
    from tools import system

    if not isinstance(step, dict) or set(step) != {"tool", "name", "text"}:
        raise ValueError("Invalid tool request.")
    tool, name, text = step["tool"], step["name"], step["text"]
    if (not all(isinstance(v, str) for v in (tool, name, text)) or tool not in TASK_TOOLS
            or len(name) > 100 or len(text) > 4096 or (text and tool != "write")):
        raise ValueError("Unsupported tool or arguments.")
    if tool == "metrics" and not name:
        return system.metrics(root)
    if tool == "read":
        return system.read_file(root, name)
    if tool == "write":
        return system.write_file(root, name, text, confirm=confirm)
    if tool == "diagnose":
        return system.run_script(root, name)
    if tool == "schedule" and name.isascii() and name.isdigit() and 1 <= int(name) <= 1440:
        if not confirm(f"Schedule one metrics snapshot in {name} minutes?"):
            raise PermissionError("Schedule cancelled.")
        with memory.db:
            if memory.db.execute("SELECT count(*) FROM jobs WHERE result IS NULL").fetchone()[0] >= 16:
                raise ValueError("Pending job limit reached.")
            job = memory.db.execute("INSERT INTO jobs(due, action) VALUES(?, 'metrics')",
                                    (int(time.time()) + 60 * int(name),))
        return f"Queued metrics job {job.lastrowid}. Run due to collect it."
    raise ValueError("Unsupported arguments.")


def due(root, memory):
    """Execute only previously confirmed, due metric snapshots without invoking a model."""
    from tools.system import metrics

    results = []
    with memory.db:
        memory.db.execute("BEGIN IMMEDIATE")
        for job in memory.db.execute("""SELECT id FROM jobs WHERE result IS NULL
                AND due<=? AND action='metrics' ORDER BY id LIMIT 16""", (int(time.time()),)).fetchall():
            output = metrics(root)
            memory.db.execute("UPDATE jobs SET result=? WHERE id=?", (output, job["id"]))
            results.append((job["id"], output))
    return results
