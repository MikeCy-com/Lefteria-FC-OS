"""Offline maintenance console for Lefteria FC OS administrators. No remote listener."""
import os
import re
import sys
from contextlib import closing
from pathlib import Path

from agent.brain import acquire, ask, solve, summarize
from agent.evolve import propose
from agent.memory import Memory
from tools.registry import OPERATOR_ONLY, due


def confirm(message):
    return input(message + " Type YES to confirm: ") == "YES"


def dispatch(command, root, memory, approval=confirm):
    mode, _, goal = command.strip().partition(" ")
    goal = goal.strip()
    if mode not in OPERATOR_ONLY | {"chat", "task"} or len(goal) > 500 or (goal and not goal.isprintable()):
        raise ValueError("Unknown command or invalid input.")
    if mode in {"review", "revoke"}:
        number = int(goal)
        row = memory.db.execute("SELECT * FROM runs WHERE id=? AND success=1", (number,)).fetchone()
        if row is None:
            raise ValueError("No successful run.")
        if mode == "review" and not approval(f"Approve local reuse and dataset export of {ascii(row['prompt'])}, "
                                             f"{ascii(row['answer'])}, {ascii(row['rationale'])}?"):
            return "Cancelled."
        memory.review(number, mode == "review")
        return "Local memory and dataset refreshed."
    if mode == "export":
        memory.export()
        return "Exported approved examples to memory/dataset.jsonl."
    if mode == "due":
        return str(due(root, memory))
    if mode == "evolve":
        if not goal:
            row = memory.db.execute("SELECT prompt FROM runs WHERE mode='task' AND success=0 "
                                    "ORDER BY id DESC LIMIT 1").fetchone()
            if not row:
                return "Supply a proposed line-processing improvement."
            goal = row["prompt"]
        if not approval(f"Create a local proposal worktree for {ascii(goal)} and run isolated tests?"):
            return "Cancelled."
        try:
            result = propose(root, goal, ask)
        except Exception:
            memory.record(goal, mode, ["evolve"], "No confirmed proposal.", "Check proposal files.", False)
            raise
        number = memory.record(goal, mode, ["evolve"], result["summary"], "Review the example and test outcome.",
                               result["passed"])
        return f"Run {number} • {result['branch']} • {result['summary']}"
    if not goal:
        raise ValueError("Enter a question or task.")
    if mode == "research":
        if not approval(f"Send only {ascii(goal)} to public search engines? Remove private details."):
            return "Cancelled."
        try:
            pages = acquire(goal)
            answer = summarize(goal, pages, "el-GR" if re.search("[Α-ω]", goal) else "en-US")
        except Exception:
            memory.record(goal, mode, ["research"], "No supported result.", "Check sources and local services.", False)
            raise
        text = answer["answer"] + "\n" + "\n".join(answer["sources"])
        number = memory.record(goal, mode, ["research"], text, "Check the dated source material before reuse.",
                               True, pages)
        return f"Run {number} • verify before approval\n{text}"
    number, review = solve(memory, root, goal, mode, approval)
    status = "pending review" if review["supported"] else "not confirmed"
    return f"Run {number} • {status}\n{review['answer']}\n{review['rationale']}"


def main():
    os.umask(0o077)
    root = Path(__file__).resolve().parent
    memory = Memory(root)
    with closing(memory.db):
        args = " ".join(sys.argv[1:])
        interactive = args in ("", "chat")
        while True:
            try:
                line = input("ZEV > ") if interactive else args
                if line in ("quit", "exit"):
                    break
                if args == "chat" and line.partition(" ")[0] not in OPERATOR_ONLY | {"task", "chat"}:
                    line = "chat " + line
                output = dispatch(line, root, memory)
                print("".join(c for c in output if c.isprintable() or c == "\n"))
            except (EOFError, KeyboardInterrupt):
                break
            except Exception as error:
                print(f"Unconfirmed ({type(error).__name__}). Check the local services and task history before retrying.",
                      file=sys.stderr)
                if not interactive:
                    return 1
            if not interactive:
                break
    return 0


if __name__ == "__main__":
    sys.exit(main())
