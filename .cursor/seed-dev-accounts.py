#!/usr/bin/env python3
"""Create the synthetic founding owner and deferred management role.

Reads local runtime secrets. Writes /var/lib/lefteria-dev/dev-login.json.
Does not print passwords, setup codes, or session tokens.
"""
from __future__ import annotations

import json
import os
import secrets
import stat
import subprocess
import sys
import urllib.error
import urllib.request
from pathlib import Path

RUNTIME = Path(os.environ["LEFTERIA_RUNTIME_DIR_OVERRIDE"])
REPO = Path(os.environ["LEFTERIA_REPO_OVERRIDE"])
ORIGIN = os.environ["LEFTERIA_PUBLIC_ORIGIN_OVERRIDE"]
API = "http://127.0.0.1:8001"
LOGIN_PATH = RUNTIME / "dev-login.json"
STATE_PATH = RUNTIME / "state" / "demo-state.json"


def load_env(path: Path) -> dict[str, str]:
    values: dict[str, str] = {}
    for line in path.read_text().splitlines():
        if not line or line.lstrip().startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        values[key] = value
    return values


def save_login(document: dict) -> None:
    temporary = LOGIN_PATH.with_suffix(".json.tmp")
    temporary.write_text(json.dumps(document, indent=2) + "\n")
    temporary.chmod(stat.S_IRUSR | stat.S_IWUSR)
    temporary.replace(LOGIN_PATH)


def request(method: str, path: str, body: dict | None = None) -> tuple[int, dict]:
    data = None if body is None else json.dumps(body).encode()
    headers = {"Accept": "application/json", "Origin": ORIGIN, "X-Lefteria-Admin": "1"}
    if body is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(API + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as response:
            raw = response.read()
            return response.status, json.loads(raw) if raw else {}
    except urllib.error.HTTPError as error:
        raw = error.read()
        try:
            payload = json.loads(raw) if raw else {}
        except json.JSONDecodeError:
            payload = {}
        return error.code, payload


def main() -> int:
    env = load_env(RUNTIME / "workspace.env")
    state = json.loads(STATE_PATH.read_text())
    login = json.loads(LOGIN_PATH.read_text()) if LOGIN_PATH.exists() else {}
    if not login.get("adminPassword"):
        login["adminPassword"] = secrets.token_urlsafe(18)
    login.update({
        "publicOrigin": ORIGIN,
        "appLoginUrl": ORIGIN + "/app/login",
        "adminLoginUrl": ORIGIN + "/admin/login",
        "adminUsername": "dev-owner",
        "adminName": "Synthetic Owner",
        "otpCode": "123456",
        "playerPhone": state["PlayerPhone"],
        "parentPhone": state["ParentPhone"],
        "staffPhone": state["StaffPhone"],
        "note": "Synthetic local accounts only. The OTP code is the MobilePreview fixture code and is never sent by SMS.",
    })
    save_login(login)

    status, payload = request("GET", "/api/admin/auth/setup")
    if status != 200:
        print(f"owner setup status check failed: HTTP {status}", file=sys.stderr)
        return 1
    if payload.get("available") is True:
        created, _ = request("POST", "/api/admin/auth/setup", {
            "username": login["adminUsername"],
            "name": login["adminName"],
            "password": login["adminPassword"],
            "setup_code": env["WEB_ADMIN_FOUNDING_SETUP_CODE"],
        })
        if created != 204:
            print(f"owner setup failed: HTTP {created}", file=sys.stderr)
            return 1
        login["ownerCreated"] = True
        save_login(login)
        print("created synthetic founding owner")
    else:
        login["ownerCreated"] = True
        save_login(login)
        print("founding owner already exists")

    seed = subprocess.run(["bash", str(REPO / "scripts/workspace/seed-demo-management.sh")], check=False)
    if seed.returncode != 0:
        print("management seed failed", file=sys.stderr)
        return seed.returncode
    refreshed = json.loads(STATE_PATH.read_text())
    login["managementSeeded"] = bool(refreshed.get("ManagementSeeded"))
    save_login(login)
    if not login["managementSeeded"]:
        print("management role was not recorded", file=sys.stderr)
        return 1
    print("synthetic player, parent, coach and management phones are recorded")
    return 0


if __name__ == "__main__":
    sys.exit(main())
