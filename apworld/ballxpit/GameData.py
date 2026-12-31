"""
The one place game_data.json is loaded, split into the base game and the Ballbylon Rise DLC.

game_data.json lists both (DLC entries carry "dlc": true - see shared/gen_dlc_from_dump.py and
gen_balls_from_dump.py). Everything that builds base-game items, locations or logic must read
BASE, never the raw file, or DLC content would leak into every seed.

BASE also strips every recipe that uses a DLC ingredient from the base balls: since the DLC, some
base evolutions have an extra DLC recipe (Blizzard = Water + Freeze, Swamp = Water + Poison, and
4 more). Base logic must only ever count the base-game recipes, because DLC balls are never in
logic for a base goal - and with the DLC off, never obtainable at all.

DLC holds only the DLC entries themselves, with their recipes intact.
"""
import json
from importlib import resources
from typing import Any, Dict, List

# .apworld files are loaded as zip archives via zipimport, so a plain open() on a path built from
# __file__ doesn't work here - importlib.resources is zip-safe.
_raw: Dict[str, Any] = json.loads(
    (resources.files(__package__) / "game_data.json").read_text(encoding="utf-8-sig")
)

_SECTIONS = ("characters", "buildings", "levels", "balls")

DLC_BALL_ENUMS = frozenset(b["enum"] for b in _raw["balls"] if b.get("dlc"))


def _base_ball(ball: Dict[str, Any]) -> Dict[str, Any]:
    recipes = [r for r in ball["recipes"] if not any(i in DLC_BALL_ENUMS for i in r)]
    if ball["merged"] and not recipes:
        raise ValueError(f"base ball {ball['enum']} has no base-game recipe left")
    return dict(ball, recipes=recipes)


BASE: Dict[str, List[Dict[str, Any]]] = {
    section: [e for e in _raw[section] if not e.get("dlc")] for section in _SECTIONS
}
BASE["balls"] = [_base_ball(b) for b in BASE["balls"]]

DLC: Dict[str, List[Dict[str, Any]]] = {
    section: [e for e in _raw[section] if e.get("dlc")] for section in _SECTIONS
}
