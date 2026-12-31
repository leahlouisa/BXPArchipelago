"""
Generates mod/BallXPitArchipelago/GameNames.Generated.cs (characters, buildings, levels) from
shared/game_data.json.

Usage:
    py -3.12 gen_game_names.py

Run after game_data.json's characters/buildings/levels change. The ball tables have their own
generator (gen_ball_names.py) and file, so regenerating one never churns the other.

Every entry is emitted, Ballbylon Rise DLC ones included: the mod needs DLC names to apply DLC
items and send DLC checks. Whether a seed actually uses them is decided at runtime from slot data
(DlcContent.InSeed) and the game's own DLCVersion tags, never from this table.
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
SRC = os.path.join(HERE, "game_data.json")
DEST = os.path.join(REPO, "mod", "BallXPitArchipelago", "GameNames.Generated.cs")

HEADER = '''// AUTO-GENERATED from shared/game_data.json by shared/gen_game_names.py. Do not hand-edit -
// regenerate instead.
// Explicit tables, not a formula: several real display names (e.g. "Laboratory" for
// kLab, "Sheriff's Office" for kSheriffOffice, "Smoldering Depths" for kHell) don't
// reverse-parse from their enum token, so a mechanical camelCase-split/join approach
// (which this used to be) silently produces wrong or unparseable names. Buildings not
// confirmed against the wiki were dropped entirely rather than guessed at - see
// shared/game_data.json's _comment for why. Ballbylon Rise DLC entries are included; whether a
// seed uses them is decided at runtime (see DlcContent.cs).
using Il2Cpp;

namespace BallXPitArchipelago;

internal static partial class GameNames
{
'''


def table(out, enum_type, prop, entries):
    out.append(
        f"    internal static readonly System.Collections.Generic.Dictionary<{enum_type}, string> {prop} = new()\n    {{\n"
    )
    for e in entries:
        out.append(f'        {{ {enum_type}.{e["enum"]}, "{e["display"]}" }},\n')
    out.append("    };\n")


def main() -> None:
    with open(SRC, encoding="utf-8") as fh:
        data = json.load(fh)

    out = [HEADER]
    table(out, "CharType", "CharacterNames", data["characters"])
    out.append("\n")
    table(out, "BuildingType", "BuildingNames", data["buildings"])
    out.append("\n")
    table(out, "LevelType", "LevelNames", data["levels"])
    out.append("}\n")

    with open(DEST, "w", encoding="utf-8", newline="\r\n") as fh:
        fh.write("".join(out))

    counts = {k: len(data[k]) for k in ("characters", "buildings", "levels")}
    print(f"Wrote {DEST}")
    print("  " + ", ".join(f"{v} {k}" for k, v in counts.items()))


if __name__ == "__main__":
    main()
