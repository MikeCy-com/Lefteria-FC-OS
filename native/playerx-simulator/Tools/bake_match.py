"""Reduce selected SkillCorner broadcast poses. See ThirdParty/MatchMotion.md."""
import argparse
import csv
import hashlib
import json
import zipfile
from pathlib import Path

import numpy as np


PROJECT = Path(__file__).resolve().parents[1]
OUT = PROJECT / "Assets/PlayerX/Runtime/MatchMotion.Samples.cs"
NOTICE = PROJECT / "Assets/PlayerX/Resources/SkillCorner-LICENSE.txt"
HASHES = {
    "1925299.jsonl.zip": "0415665098d594fb5681815000f7a6312037788a3237910a9f41bb8de5c336a0",
    "1996435.jsonl.zip": "64bcab2be9776172d062521d9a97e0e6f391fc9cacb331f9e42a6fe88cf8434b",
    "1925299_dynamic_events.csv": "2557acbdcba6547d764b9f7c277c3d7e81a4d58692d6c20c2bfa28625ae0cce3",
    "1996435_dynamic_events.csv": "379e5bbd90df47d2358a2bfc5b741f7626b934db780ff33d3337a8b1d5efc87c",
    "1996435_match.json": "f54179645d3c3f308a7094086283277f2a7c99da5f3919302e622cbd82f9d065",
}
# Game, dynamic event, inclusive 25 Hz pose interval. Save outcomes have
# independent match-report confirmation. The event feed only labels shots.
WINDOWS = {
    "Carry": ("1925299", "8_313", 43196, 43210),
    "CutLeft": ("1925299", "8_72", 9479, 9495),
    "CutRight": ("1925299", "8_767", 106016, 106032),
    "Regain": ("1925299", "9_440", 74637, 74651),
    "Reflex": ("1996435", "8_257", 25150, 25162),
    "PushOff": ("1996435", "8_461", 56242, 56254),
    "CloseControl": ("1925299", "8_326", 44418, 44439),
    "ShortPass": ("1925299", "8_390", 56953, 56964),
    "Loft": ("1996435", "8_207", 21158, 21169),
    "Finish": ("1996435", "8_914", 126901, 126912),
    "ReceiveLeft": ("1996435", "8_305", 31398, 31410),
    "ReceiveRight": ("1996435", "8_648", 87401, 87413),
    "ReceiveLoft": ("1925299", "8_88", 11313, 11325),
    "PivotLeft": ("1996435", "8_245", 24105, 24133),
    "PivotRight": ("1925299", "8_957", 139566, 139594),
}
DELIVERIES = ("ShortPass", "Loft", "Finish")
RECEPTIONS = {"ReceiveLeft": ("8_304", "lBigToe"), "ReceiveRight": ("8_647", "rBigToe"),
              "ReceiveLoft": ("8_87", "lBigToe")}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify(path, expected):
    digest = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            digest.update(chunk)
    require(digest.hexdigest() == expected, "Source mismatch " + path.name)


def read_frames(folder, game):
    needed = {n for g, event, a, b in WINDOWS.values() if g == game for n in range(a, b+1)}
    last = max(needed)
    frames = {}
    with zipfile.ZipFile(folder / (game + ".jsonl.zip")) as archive:
        with archive.open(game + ".jsonl") as stream:
            for n, line in enumerate(stream):
                if n in needed:
                    row = json.loads(line)
                    require(row["frame"] == n, "Unexpected pose numbering")
                    frames[n] = row
                if n == last:
                    break
    require(needed == frames.keys(), "Missing pose frames")
    return frames


def actor(name, event, events, windows, roster):
    first, last = (int(event[k]) * 2.5 for k in ("frame_start", "frame_end"))
    a, b = windows[0]["frame"], windows[-1]["frame"]
    require(all(int(event["period"]) == r["period"] for r in windows), "Period mismatch")
    if name in ("Reflex", "PushOff"):
        require(event["end_type"] == "shot" and abs(a-last) <= 1, "Save cue not aligned")
        opposing = [p for p in roster if p["player_role"]["acronym"] == "GK"
                    and str(p["team_id"]) != event["team_id"]]
        require(len(opposing) == 1, "Ambiguous keeper")
        return opposing[0]["id"]
    if name in RECEPTIONS:
        sender = events[RECEPTIONS[name][0]]
        require(event["event_type"] == "player_possession" and event["start_type"] == "pass_reception"
                and event["is_previous_pass_matched"] == "True" and abs(a+6-first) <= 3
                and sender["end_type"] == "pass" and sender["pass_outcome"] == "successful"
                and sender["high_pass"] == str(name == "ReceiveLoft") and sender["period"] == event["period"]
                and sender["player_targeted_id"] == event["player_id"] and sender["team_id"] == event["team_id"]
                and sender["player_id"] != event["player_id"] and int(sender["frame_end"]) < int(event["frame_start"])
                and all(r["possession"]["player_id"] == int(event["player_id"]) for r in windows[6:]),
                "Unconfirmed change of possession between teammates")
    elif name in DELIVERIES:
        require(event["event_type"] == "player_possession" and abs(a+5-last) <= 3,
                "Unaligned release event")
        if name == "Finish":
            require(event["end_type"] == "shot", "Expected a shot")
        else:
            require(event["end_type"] == "pass" and event["pass_outcome"] == "successful"
                    and event["high_pass"] == str(name == "Loft"), "Wrong pass type")
    elif name == "Regain":
        lost, won = events["8_525"], events["8_526"]
        require(event["event_type"] == "on_ball_engagement" and event["end_type"] == "direct_regain"
                and event["player_in_possession_id"] == lost["player_id"] and lost["end_type"] == "possession_loss"
                and event["player_id"] == won["player_id"] and lost["team_id"] != won["team_id"]
                and won["start_type"] == "recovery" and lost["frame_end"] == event["frame_end"]
                and a <= last < int(won["frame_start"])*2.5 <= b, "Unconfirmed ball recovery")
    else:
        require(event["event_type"] == "player_possession" and event["carry"] == "True"
                and first <= a and b <= last and
                all(r["possession"]["player_id"] == int(event["player_id"]) for r in windows),
                "No uninterrupted carry")
    return int(event["player_id"])


def extract(name, rows, player):
    keeper = name in ("Reflex", "PushOff")
    delivery = name in DELIVERIES
    athletes = [next(a for a in r["player_data"] if a["player_id"] == player) for r in rows]
    require(all(a["is_detected"] and a["joints"] for a in athletes), "Occluded player")
    tracking = np.array([[a["x"], a["y"]] for a in athletes])
    errors = {}

    def joint(key):
        markers = [a["joints"][key] for a in athletes]
        errors[key] = [m["p90_mae_cm"] for m in markers]
        world = np.array([m["xyz"] for m in markers], dtype=float)
        require(np.isfinite(world).all(), "Missing joint coordinate")
        return world

    hips, neck = joint("midHip"), joint("neck")
    left, right = joint("lHip"), joint("rHip")
    require(np.max(np.linalg.norm(hips[:, :2]-tracking, axis=1)) <= .32, "Tracking and skeleton disagree")
    if name in RECEPTIONS:
        # Select a plausible control window, never infer an exact impact
        # from a projected toe. Use the game's own ball for foot placement.
        ball = np.array([[r["ball_data"]["x"], r["ball_data"]["y"]] for r in rows])
        toe = RECEPTIONS[name][1]
        marker = athletes[6]["joints"][toe]
        incoming = np.linalg.norm(ball[6]-ball[2])
        outgoing = np.linalg.norm(ball[10]-ball[6])
        high = name == "ReceiveLoft"
        require(all(r["ball_data"]["is_detected"] for r in rows)
                and 0 <= marker["p90_mae_cm"] <= 20
                and np.linalg.norm(np.array(marker["xyz"][:2])-ball[6]) < (.25 if high else .12)
                and incoming > .45 and outgoing < .8*incoming
                and rows[6]["ball_data"]["z"] < .25, "Unclear first touch")
        if high:
            require(rows[0]["ball_data"]["z"]-rows[6]["ball_data"]["z"] > .45, "No descending ball")
        else:
            require(max(r["ball_data"]["z"] for r in rows) < .3, "Expected a ground pass")
    if delivery:
        # A nearby toe on the event alone is insufficient. Verify separation
        # from the striking boot and outward travel in the following frames.
        markers = [a["joints"]["rBigToe"] for a in athletes]
        ball = np.array([[r["ball_data"]["x"], r["ball_data"]["y"]] for r in rows])
        gap = np.linalg.norm(np.array([m["xyz"][:2] for m in markers])-ball, axis=1)
        require(all(r["ball_data"]["is_detected"] for r in rows)
                and 0 <= markers[5]["p90_mae_cm"] <= 20 and gap[5] < .15 and gap[8] > .4
                and np.linalg.norm(ball[8]-ball[5]) > .8, "Unconfirmed right-foot release")
        if name == "Loft":
            require(rows[-1]["ball_data"]["z"] > 1, "Missing rising trajectory")
    if name == "CloseControl":
        speed = np.linalg.norm(tracking[-1]-tracking[0])*25/(len(rows)-1)
        require(1.3 < speed < 1.9, "Wrong slow carry speed")
    if name in ("CutLeft", "CutRight"):
        mid = len(rows)//2
        u, v = tracking[mid]-tracking[0], tracking[-1]-tracking[mid]
        angle = np.degrees(np.arctan2(u[0]*v[1]-u[1]*v[0], u@v))
        require(angle * (1 if name == "CutLeft" else -1) > 35, "Insufficient change of direction")
    if name in ("PivotLeft", "PivotRight"):
        # Track the bearing over 240 ms either side of the braking phase.
        # Near zero speed the direction of a single frame is unreliable.
        require(len(rows) == 29, "Incomplete braking turn")
        u, v = tracking[6]-tracking[0], tracking[-1]-tracking[-7]
        angle = np.degrees(np.arctan2(u[0]*v[1]-u[1]*v[0], u@v))
        entry, low, exit_speed = (np.linalg.norm(d)*25/6 for d in (u,tracking[17]-tracking[11],v))
        ball = np.array([[r["ball_data"]["x"], r["ball_data"]["y"]] for r in rows])
        require(angle * (1 if name == "PivotLeft" else -1) > 120 and
                entry > 1.6 and exit_speed > 1.4 and low < .65*min(entry,exit_speed) and
                all(r["ball_data"]["is_detected"] and 0 <= r["ball_data"]["z"] < .46 for r in rows) and
                np.max(np.linalg.norm(ball-tracking,axis=1)) < 1.9, "Unclear brake and reversal")
    if name in ("Carry", "Regain"):
        ball = np.array([[r["ball_data"]["x"], r["ball_data"]["y"]] for r in rows])
        # Only a coarse visual sanity check. Neither the toe nor the ball
        # coordinates are exported, and neither controls game collisions.
        n, toe, radius = (13, "rBigToe", .15) if name == "Carry" else (7, "lBigToe", .25)
        j = athletes[n]["joints"][toe]
        require(rows[n]["ball_data"]["is_detected"] and 0 <= j["p90_mae_cm"] <= 20
                and np.linalg.norm(np.array(j["xyz"][:2])-ball[n]) < radius, "Unconfirmed boot approach")

    # Work in each frame's pelvis basis. z is only meaningful relative to
    # another joint, never as the player's height over the playing surface.
    lateral = right[:, :2]-left[:, :2]
    width = np.linalg.norm(lateral, axis=1)
    require(np.all(width > .1), "Poor hip basis")
    lateral /= width[:, None]
    if keeper:
        # Validate which way the keeper moves in his own starting basis.
        shift = (hips[-1, :2]-hips[0, :2]) @ lateral[0]
        require((shift > .65 if name == "PushOff" else abs(shift) < .35), "Keeper action mismatch")
        ball = np.array([[r["ball_data"]["x"], r["ball_data"]["y"]] for r in rows])
        distance = np.linalg.norm(ball-tracking, axis=1)
        require(distance[0]-distance[-1] > 4, "Ball not approaching keeper")
    ahead = np.column_stack((-lateral[:, 1], lateral[:, 0]))

    def local(vector):
        return ((vector[:, :2]*lateral).sum(1), vector[:, 2], (vector[:, :2]*ahead).sum(1))

    def degrees(a, b):
        return np.degrees(np.arctan2(a, b))

    x, y, z = local(neck-hips)
    sx, _, sz = local(joint("rShoulder")-joint("lShoulder"))
    cols = [degrees(z, y), degrees(-sz, sx), degrees(-x, y)]
    if not keeper and not delivery:
        boots = [joint(s+"Ankle") for s in ("l", "r")]
        low = np.minimum(boots[0][:, 2], boots[1][:, 2])
    for index, (s, hip) in enumerate((("l", left), ("r", right))):
        x, y, z = local(joint(s+"Elbow")-joint(s+"Shoulder"))
        cols.extend((degrees(-z, np.hypot(x, y)), degrees(x, -y)))
        if delivery:
            # Keep the calibrated CMU leg trajectories and boot constraints.
            continue
        x, y, z = local(joint(s+"Knee")-hip)
        cols.extend((degrees(z, np.hypot(x, y)), degrees(x, -y)))
        if not keeper:
            x, y, z = local(boots[index]-hip)
            cols.extend((z*1000, (boots[index][:, 2]-low)*1000))
    # Keep the original tracking gates independent. Low-confidence wrists
    # cannot suppress a good body track or drive a fictional elbow.
    quality = np.array(list(errors.values()))
    require(np.all((0 <= quality) & (quality <= 20)) and quality.mean() < 12, "Uncertain pose channel")
    # Store angle times confidence, and confidence itself. Interpolate both
    # before normalising. Never interpolate invalid wrist coordinates.
    parts = [cols[:3]]
    stride = 2 if delivery else 4 if keeper else 6
    for i, side in enumerate(("l", "r")):
        limb = cols[3+i*stride:3+(i+1)*stride]
        fields = [a["joints"].get(side+"Wrist") for a in athletes]
        tip = np.array([p["xyz"] if p else [np.nan]*3 for p in fields],float)
        quality90 = np.array([p["p90_mae_cm"] if p else np.inf for p in fields])
        elbow = joint(side+"Elbow")
        upper, lower = elbow-joint(side+"Shoulder"), tip-elbow
        length = np.linalg.norm(lower, axis=1)
        valid = (quality90>=0)&(quality90<=20)&(length>.15)&(length<.45)&np.isfinite(tip).all(axis=1)
        confidence = np.where(valid,np.clip((20-quality90)/8,0,1),0)
        cos = (upper*lower).sum(1)/np.maximum(.001,length*np.linalg.norm(upper,axis=1))
        angle = np.where(valid,np.degrees(np.arccos(np.clip(cos,-1,1))),0)
        parts.append(limb+[np.zeros(len(rows))]*(6-stride)+[angle*confidence,100*confidence])
    data = np.column_stack(sum(parts,[]))
    require(np.isfinite(data).all(), "Invalid motion data")
    # Align the left ankle lead in each stride to the game's gait clock.
    loop = name in ("Carry", "CloseControl")
    if loop:
        data = np.roll(data[:-1], -int(np.argmax(data[:-1, 7])), axis=0)
    padded = np.pad(data, ((1, 1), (0, 0)), mode="wrap" if loop else "edge")
    data = (padded[:-2] + 2*padded[1:-1] + padded[2:]) * .25
    print(name, len(data), "samples, maximum joint p90", quality.max(), "cm, mean", round(quality.mean(), 2))
    return np.rint(data).astype(int)


def bake(folder):
    for filename, digest in HASHES.items():
        verify(folder/filename, digest)
    digest = hashlib.sha256(NOTICE.read_text(encoding="utf-8").encode()).hexdigest()
    require(digest == "3384cc66ffd008209759af5e6328677eabded72756fb1f56f4f82e68e9b3c6eb", "Check MIT notice")
    roster = json.loads((folder/"1996435_match.json").read_bytes())["players"]
    lines = ["// Generated by Tools/bake_match.py. SkillCorner broadcast estimates, 25 Hz.",
             "// See ThirdParty/MatchMotion.md and Resources/SkillCorner-LICENSE.txt.",
             "// Trunk lean, twist, roll. Each limb stores arm and optional thigh angles",
             "// in degrees, ankle mm, confidence-weighted elbow flexion and confidence percent.",
             "namespace PlayerX.Practice", "{", "    internal static partial class MatchMotion", "    {"]
    for game in sorted({v[0] for v in WINDOWS.values()}):
        frames = read_frames(folder, game)
        with (folder/(game+"_dynamic_events.csv")).open(encoding="utf-8-sig", newline="") as f:
            events = {event["event_id"]: event for event in csv.DictReader(f)}
        for name, (g, key, a, b) in WINDOWS.items():
            if game != g:
                continue
            rows = [frames[n] for n in range(a, b+1)]
            player = actor(name, events[key], events, rows, roster)
            lines.append(f"        private static readonly Sample[] {name} = {{")
            for row in extract(name, rows, player):
                half = (len(row)+3)//2
                body, left, right = (", ".join(map(str, part)) for part in (row[:3], row[3:half], row[half:]))
                lines.append(f"            new Sample({body}, new Limb({left}), new Limb({right})),")
            lines.append("        };")
    return "\n".join(lines + ["    }", "}", ""]).encode()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    result = bake(args.folder)
    if args.check:
        require(OUT.read_text(encoding="utf-8").encode() == result, "Match motion export differs")
    else:
        OUT.write_bytes(result)
