"""
Appends the Ballbylon Rise DLC's characters, buildings and levels to game_data.json from a
[DLCDUMP] MelonLoader log.

Usage:
    py -3.12 -I gen_dlc_from_dump.py "path\\to\\MelonLoader\\Latest.log"

Run the mod's Debug build once (DebugDlcDump.cs emits [DLCDUMP] lines as soon as InfoDB exists -
no Archipelago connection needed). Either an owner's or a non-owner's log works: DLCVersion is
baked into the game data and reads 1 for DLC content either way (confirmed by diffing both,
2026-12-30). Balls are NOT handled here - see gen_balls_from_dump.py, which needs a non-owner log.

What it does, per section (characters, buildings, levels):
  - Reads the dump's lines in order. Their position in InfoDB's array IS the enum ordinal, which is
    what every game_data.json id is derived from - and that's verified, not assumed: before writing
    anything, the formula is checked against EVERY existing entry's id, and the script refuses to
    run if a single one disagrees.
  - Appends each dlcVersion=1 entry that isn't already present, tagged "dlc": true, with the id its
    ordinal dictates. Existing entries are never modified, renumbered or reordered (the registry is
    append-only - see game_data.json's _comment). Re-running is a no-op.

Display names are a deliberate exception to "never hand-edit": they become Archipelago item and
location names, which are frozen once a release ships, so they're chosen here in DISPLAY_NAMES
rather than taken verbatim from the game (which prefixes "The " to characters and uses all-caps
"THE FLOODED{[x]}SEWERS"-style level names).
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
TARGETS = [
    os.path.join(REPO, "shared", "game_data.json"),
    os.path.join(REPO, "apworld", "ballxpit", "game_data.json"),
]

# id = base + ordinal + offset. Characters skip kDefault (the always-owned starter, ordinal 0), so
# kRecaller (ordinal 1) is 900000.
ID_RULES = {
    "characters": (900000, -1),
    "buildings": (900100, 0),
    "levels": (900300, 0),
}

DISPLAY_NAMES = {
    # Levels: the game's own names minus "The", matching the existing "Vast Void" /
    # "Smoldering Depths" style.
    "kSewers": "Flooded Sewers",
    "kAlleys": "Shadowed Alleys",
    "kCastle": "Castle Ramparts",
    "kSpire": "Outstretched Spire",
}


def parse(log_path):
    """Lines of the LAST static dump in the log, per section, in array order."""
    sections = {"CHAR": [], "BUILDING": [], "LEVEL": []}
    for raw in open(log_path, encoding="utf-8", errors="replace"):
        if "[DLCDUMP]" not in raw:
            continue
        body = raw.split("[DLCDUMP]", 1)[1].strip()
        if body.startswith("=== begin static"):
            sections = {k: [] for k in sections}
            continue
        kind = body.split("|", 1)[0]
        if kind in sections:
            sections[kind].append(dict(p.split("=", 1) for p in body.split("|")[1:] if "=" in p))
    return sections


def display_for(kind, f):
    enum = f["type"]
    if enum in DISPLAY_NAMES:
        return DISPLAY_NAMES[enum]
    name = f["name"]
    if kind == "characters" and name.startswith("The "):
        name = name[len("The "):]
    return name


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)

    dump = parse(sys.argv[1])
    lines_for = {"characters": dump["CHAR"], "buildings": dump["BUILDING"], "levels": dump["LEVEL"]}
    if not all(lines_for.values()):
        sys.exit(f"missing [DLCDUMP] sections in {sys.argv[1]}: " +
                 ", ".join(k for k, v in lines_for.items() if not v))

    data = json.load(open(TARGETS[0], encoding="utf-8"))

    # Verify position == ordinal against every existing entry before touching anything.
    for section, (base, offset) in ID_RULES.items():
        ordinal = {f["type"]: i for i, f in enumerate(lines_for[section])}
        for entry in data[section]:
            expected = base + ordinal[entry["enum"]] + offset
            if entry["id"] != expected:
                sys.exit(f"{section}: {entry['enum']} has id {entry['id']} but its dump position "
                         f"implies {expected} - position is not the enum ordinal, refusing to run")
        print(f"{section}: all {len(data[section])} existing ids match their dump position")

    added = 0
    for section, (base, offset) in ID_RULES.items():
        existing = {e["enum"] for e in data[section]}
        for i, f in enumerate(lines_for[section]):
            is_dlc = f.get("dlcVersion") == "1" if section != "levels" else f.get("isDLC") == "True"
            if not is_dlc or f["type"] in existing:
                continue
            data[section].append({
                "enum": f["type"],
                "display": display_for(section, f),
                "id": base + i + offset,
                "dlc": True,
            })
            added += 1
            print(f"  + {section}: {f['type']} -> {data[section][-1]['display']} ({base + i + offset})")

    print(f"added {added} DLC entries")
    for path in TARGETS:
        with open(path, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(data, fh, indent=2, ensure_ascii=False)
            fh.write("\n")
        print(f"  wrote {path}")


if __name__ == "__main__":
    main()
